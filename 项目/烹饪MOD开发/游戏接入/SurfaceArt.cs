#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

// Marks live on the cookware and on the finished plate. No gameplay state,
// snapshots of servings, dynamic text or per-item sprite keys are created here.
internal static class SurfaceArt
{
    internal enum Mark
    {
        None, Film, Water, ClearOil, OnionOil, Toast, Splash, Bloom,
        Powder, OnionLow, OnionHigh, Crust, WetGlaze, Roast, Grill,
        RimClosed, RimDry, RimCool, RimHot, Wake, HalfWake, Trace, RimFocus, LidFocus, EarFocus
    }
    private static readonly Sprite?[,] sprites=new Sprite?[2,(int)Mark.EarFocus+1];

    internal static Mark Oil(IReadOnlyDictionary<string,decimal> flavor,long oil)
    {
        if(oil<=0)return Mark.None;
        if(flavor.GetValueOrDefault("泼辣香")>0)return Mark.Splash;
        if(flavor.GetValueOrDefault("炝椒香")>0)return Mark.Bloom;
        if(flavor.GetValueOrDefault("焙椒香")>0)return Mark.Toast;
        return flavor.GetValueOrDefault("葱香")>0?Mark.OnionOil:Mark.ClearOil;
    }
    private static bool PlainChili(IReadOnlyDictionary<string,decimal> flavor) =>
        flavor.GetValueOrDefault("泼辣香")<=0 && flavor.GetValueOrDefault("炝椒香")<=0 &&
        flavor.GetValueOrDefault("焙椒香")<=0;

    internal static Mark Rim(long water,double temperature,bool closed)=>
        closed?Mark.RimClosed:water<=0?Mark.RimDry:temperature>=90?Mark.RimHot:Mark.RimCool;

    // Indices 0–4 match the stacking order of the fixed, non-interactive images.
    internal static void Pot(Pan pan,Mark[] layers)
    {
        bool film=pan.WaterMicroliters < pan.LayerWaterMilliliters*500;
        layers[0]=pan.WaterMicroliters<=0?Mark.None:film?Mark.Film:Mark.Water;
        layers[1]=Oil(pan.Tastes,pan.OilMicroliters);
        layers[2]=layers[3]=layers[4]=Mark.None;
        var positions=pan.Positions;
        for(int i=0;i<positions.Count;i++)
        {
            if(positions[i] is not { } part)continue;
            if(part.Name=="管葱")layers[2]=i==0?Mark.OnionLow:Mark.OnionHigh;
            if(part.Methods.Order.Contains("贴底煎"))layers[3]=Mark.Crust;
        }
        if(!PlainChili(pan.Tastes))return;
        foreach(var spice in pan.Seasonings)
            if(spice.Name=="辣谷粉" && spice.Doses>0){layers[4]=Mark.Powder;break;}
    }

    internal static (Mark Oil,Mark Heat,Mark Finish) Plate(FinishedPortion serving)
    {
        var oil=Oil(serving.Tastes,serving.OilMicroliters);
        bool powdered=PlainChili(serving.Tastes) &&
            (serving.Contents.Material.SourceAmounts.GetValueOrDefault("辣谷粉")>0 ||
             serving.IngredientAmountsById.GetValueOrDefault("cooking_hot_grain_powder")>0);
        bool seared=false,grilled=false,wet=false,roasted=false;
        foreach(var piece in serving.Preparation)
        {
            seared|=piece.Methods?.Order.Contains("贴底煎")==true || piece.Dough is {Seared:>=3};
            roasted|=piece.Charring>=3 && piece.Methods?.Order.Contains("烘烤")==true;
            if(piece.Faces?.A is not {} top)continue;
            wet|=top.Wet>0;
            grilled|=serving.FromSkewer && top.Char>=3;
            roasted|=top.Glazed && top.Wet<=0;
        }
        return (oil,grilled?Mark.Grill:seared?Mark.Crust:roasted?Mark.Roast:Mark.None,
            powdered?Mark.Powder:wet?Mark.WetGlaze:Mark.None);
    }

    internal static Sprite Layer(Mark mark,bool plate=false)
    {
        ref var sprite=ref sprites[plate?1:0,(int)mark];
        if(sprite!=null)return sprite;
        int size=plate?32:128;
        var tex=new Texture2D(size,size,TextureFormat.RGBA32,false)
        {name="Kitchen finish "+mark,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
        tex.SetPixels32(Draw(mark,plate));
        tex.Apply(false,true);
        return sprite=Sprite.Create(tex,new Rect(0,0,size,size),new Vector2(.5f,.5f),plate?16:100,0,SpriteMeshType.FullRect);
    }

    // Do not resolve Unity's native texture accessor when disabling a kitchen
    // before any generated artwork has been displayed.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal static void ReleaseGenerated(Sprite icon)
    {
        var texture=icon.texture;
        UnityEngine.Object.Destroy(icon);
        if(texture!=null)UnityEngine.Object.Destroy(texture);
    }

    internal static void Clear()
    {
        OvenShelf.Clear();
        BasketTop.Clear();
        foreach(var sprite in sprites)
            if(sprite!=null)ReleaseGenerated(sprite);
        Array.Clear(sprites,0,sprites.Length);
    }

    // Pixel art in the same top-down coordinate space as the original 128 px
    // burner tops and 32 px plate. No run-time texture sampling or recolouring.
    internal static Color32[] Draw(Mark mark,bool plate)
    {
        int size=plate?32:128;
        var pixels=new Color32[size*size];
        void Box(int x,int y,int w,int h,int rgb,byte a=255)
        {
            var color=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,a);
            for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++)
                pixels[(size-1-j)*size+i]=color;
        }
        void Arc(int radius,int centerY,int from,int to,int height,int color,byte alpha=255)
        {
            for(int x=from;x<=to;x++)
            {
                double dx=x-size*.5+.5;
                int y=centerY+(int)Math.Round(Math.Sqrt(radius*radius-dx*dx));
                Box(x,y,1,height,color,alpha);
            }
        }
        void Fleck(int x,int y,int c,int highlight)
        {
            int s=plate?1:2;
            Box(x,y,s*2,s*2,0x572a2b);
            Box(x,y,s*2,s,c);
            Box(x,y,s,s,highlight);
        }
        const int light=0xffe8a4;
        switch(mark)
        {
            case Mark.LidFocus:case Mark.EarFocus:
                // Brackets frame the metal only while the cursor is over
                // the actual lift target. The centre stays transparent.
                int dx=mark==Mark.LidFocus?4:8,dy=mark==Mark.LidFocus?14:5;
                int w=mark==Mark.LidFocus?3:6,h=mark==Mark.LidFocus?6:4;
                foreach(int x in new[]{dx,128-dx-w})
                foreach(int y in new[]{dy,128-dy-h})
                {
                    Box(x,y>64?y-14:y,w,h+14,0xedd997);
                    Box(x>64?x-18:x,y,18+w,h,0xedd997);
                }
                break;
            case Mark.RimFocus:
                Arc(40,63,43,84,3,0xadd4bf,208);Arc(40,63,48,58,1,0xf5e0ac);
                Arc(40,63,72,76,1,0xf5e0ac);
                break;
            case Mark.RimClosed:case Mark.RimDry:case Mark.RimCool:case Mark.RimHot:
                // The basket sits above the iron. Only the exposed arc below
                // it is painted. Its bright band lies inside the refill hit area.
                Arc(40,62,40,87,5,0x281c29,225);
                Arc(44,62,45,82,2,0x564454);
                Arc(44,62,48,58,1,0xb7946e);
                if(mark==Mark.RimClosed)break;
                int water=mark==Mark.RimDry?0xa44d32:mark==Mark.RimHot?0x7fc5c4:0x4b8598;
                Arc(40,63,43,84,3,water);
                Arc(40,63,48,58,1,mark==Mark.RimDry?0xee9c46:0xc1e4d0);
                if(mark==Mark.RimHot){Box(67,102,2,2,0xe0ebd4);Box(71,103,3,1,0xe0ebd4);}
                break;
            case Mark.Film:case Mark.Water:
                bool thin=mark==Mark.Film;
                Arc(33,63,37,54,thin?1:3,0x4c8088,218);
                Arc(33,63,41,47,1,0xa8c9ba);
                Arc(33,63,67,86,thin?1:2,0x759798,226);
                Arc(33,63,76,81,1,0xb0c5b1);
                if(!thin)
                {
                    Arc(31,61,41,48,1,0x96b8ae);
                    Arc(31,61,73,81,1,0xa5c2af);
                    Box(34,62,3,2,0x829f99);Box(35,62,1,1,0xb0c5b1);
                }
                break;
            case Mark.OnionLow:case Mark.OnionHigh:
                bool low=mark==Mark.OnionLow;
                int ox=low?41:52,oy=low?80:40;
                void Scallion(int x,int y)
                {
                    Box(x,y+1,7,4,0x42393a);Box(x+1,y,5,6,0x556037);
                    Box(x+1,y,5,4,low?0x8a8344:0x9aaf63);Box(x+2,y,3,1,low?0xc2b669:0xcfce88);
                    Box(x+2,y+1,3,2,0x495638);
                }
                Scallion(ox,oy);Scallion(ox+8,oy-3);Scallion(ox+24,oy+2);
                break;
            case Mark.Powder:
                if(plate)
                {
                    Fleck(11,12,0xbf4537,0xe89956);Fleck(17,14,0xba4439,0xe0a75d);
                    Fleck(13,17,0xbc4133,0xe68d52);Fleck(20,15,0xa43836,0xd58d54);
                    Box(15,11,1,1,0xd6a26b);Box(18,18,1,1,0xd6a26b);
                }
                else
                {
                    for(int i=0;i<10;i++)
                    {
                        int x=42+(19*i)%41,y=43+(11*i)%40;
                        Box(x,y,3,3,0x763436);Box(x,y,2,2,0xc2563e);
                        Box(x+1,y,1,1,0xe09356);
                        if((i&1)==0)Box(x+4,y+2,1,1,0xd5a264);
                    }
                }
                break;
            case Mark.Crust:
                if(plate)
                {
                    // The folded pie has a cut-out near the right edge. The
                    // seared crescent belongs on its skin, above the rim.
                    Box(9,15,2,2,0x7a3f34);Box(11,16,3,2,0x6f3633);
                    Box(14,17,4,2,0x743b35);Box(18,16,2,1,0x7c4134);Box(18,17,1,1,0x7c4134);
                    Box(20,15,2,1,0x8e4a38);Box(9,15,2,1,0xb06b43);
                    Box(11,16,3,1,0xcf8b51);Box(14,17,3,1,0xb97744);
                    Box(19,16,1,1,0xc48249);
                }
                else
                {
                    Arc(24,62,46,77,3,0x633130,220);
                    Arc(24,62,48,62,2,0xb1663f);Arc(24,62,54,57,1,0xd5a662);
                    Arc(24,62,68,74,1,0xc38c54);
                    Fleck(79,76,0x793330,0xaf6445);
                }
                break;
            case Mark.WetGlaze:case Mark.Roast:
                if(plate)
                {
                    // A short stroke wraps the centre piece. Only a fresh glaze
                    // gets the pale reflection and the drop at its lower edge.
                    Box(12,15,4,2,0x874133);Box(14,14,5,2,0x9e5037);
                    Box(19,11,2,2,0x8d4136);Box(20,13,2,1,0x7a3937);
                    if(mark==Mark.WetGlaze)
                    {
                        Box(13,15,3,1,0xe4c38f);Box(16,14,2,1,0xd48d57);
                        Box(19,11,1,1,0xe4c38f);Box(14,16,2,3,0x823530);
                        Box(14,16,1,2,0xc96544);
                    }
                    else
                    {
                        Box(12,16,3,1,0x653635);Box(16,15,3,1,0x622f30);
                        Box(14,14,2,1,0xb3734c);Box(19,11,2,1,0xc07644);
                    }
                    break;
                }
                Box(9,14,7,3,0x87301d);Box(15,13,6,3,0xa04622);Box(19,15,2,3,0x9a371e);
                if(mark==Mark.WetGlaze)
                {
                    Box(11,14,4,1,0xffefa3);Box(16,13,2,1,light);Box(20,15,1,2,0xffca63);
                    Box(13,16,2,4,0x902614);Box(13,17,1,2,0xff9e35);
                }
                else
                {
                    Box(10,16,4,1,0x542121);Box(17,15,3,1,0x512123);
                    Box(10,14,2,1,0xc3763b);Box(16,13,3,1,0xd98140);
                }
                break;
            case Mark.Grill:
                if(plate)
                {
                    // Keep each grill line inside one of the three skewered
                    // pieces. The ceramic between them stays clean.
                    void Char(int x,int y)
                    {
                        Box(x,y,2,1,0xb76e45);Box(x,y+1,2,1,0x552c30);
                        Box(x+2,y+2,2,1,0x4c2931);Box(x+2,y+1,1,1,0x783833);
                    }
                    Char(9,19);Char(14,14);Char(20,9);
                    break;
                }
                for(int stripe=0;stripe<3;stripe++)
                for(int j=0;j<5;j++)
                {
                    int x=9+stripe*4+j,y=16+stripe*2-j;
                    Box(x,y-1,1,1,0xd78135);Box(x,y,1,2,0x321c24);
                }
                break;
            case Mark.Wake:case Mark.HalfWake:case Mark.Trace:
                int width=mark==Mark.Wake?5:mark==Mark.HalfWake?3:1;
                for(int i=0;i<48;i++)
                {
                    int y=69-(int)Math.Round((i-19)*(i-19)/52.0);
                    Box(41+i,y,1,width,0x352939,(byte)(width==1?96:166));
                    if(i%11<7)Box(41+i,y+width,1,1,0xc9b983,198);
                }
                break;
            case Mark.ClearOil:case Mark.Toast:case Mark.Splash:case Mark.Bloom:case Mark.OnionOil:
                if(plate)
                {
                    // Narrow, broken pools on the ceramic. The five oils
                    // remain distinct without a bright solid ribbon.
                    var (deep,glint)=mark switch
                    {
                        Mark.Toast=>(0x80402e,0xb86b42),Mark.Splash=>(0xa94738,0xdb8053),
                        Mark.Bloom=>(0x932e3d,0xc44a42),Mark.OnionOil=>(0x70703b,0xa6aa5a),
                        _=>(0x956338,0xc79b56)
                    };
                    Arc(8,15,9,17,2,deep);Arc(8,15,10,16,1,glint);
                    Arc(8,15,19,22,1,deep);Box(18,23,2,1,glint);
                    Box(10,21,2,1,0xd8bb7b);Box(21,13,2,1,glint);
                    if(mark==Mark.Splash){Box(15,11,2,5,deep);Box(15,11,1,4,glint);Box(18,15,2,2,glint);}
                    if(mark==Mark.Bloom){Box(11,13,3,1,glint);Box(14,15,3,1,deep);}
                    if(mark==Mark.OnionOil){Box(12,12,3,1,glint);Box(17,15,2,1,glint);}
                }
                else
                {
                    var (deep,glint)=mark switch
                    {
                        Mark.Toast=>(0x854332,0xb96b42),Mark.Splash=>(0xa74b34,0xd68249),
                        Mark.Bloom=>(0x8f3437,0xbe4b3b),Mark.OnionOil=>(0x727442,0xa4a956),
                        _=>(0x99693e,0xc49a50)
                    };
                    Arc(34,62,35,59,3,deep,220);Arc(34,62,37,48,2,glint);
                    Arc(34,62,43,47,1,0xe2c47c);
                    Arc(34,62,66,88,3,deep,207);Arc(34,62,69,83,1,glint);
                    Box(35,51,3,6,deep,190);Box(36,50,2,4,glint);Box(37,50,1,2,0xd6b773);
                    if(mark is Mark.Splash or Mark.Bloom or Mark.Toast)
                    {
                        Arc(29,61,48,58,2,glint,196);Arc(29,61,66,77,1,glint,183);
                        Box(79,40,5,3,deep);Box(79,40,3,1,0xd7aa72);
                    }
                    if(mark==Mark.Splash)
                    {
                        // Hot oil runs around the food, leaving the centre visible.
                        for(int i=0;i<16;i++)
                        {
                            int x=41+(int)Math.Round(3*Math.Sin(i*.28));
                            Box(x,49+i,4,1,deep,200);Box(x,49+i,1,1,glint);
                        }
                        Fleck(50,46,deep,0xd5a264);Fleck(40,69,deep,glint);
                    }
                    if(mark==Mark.Bloom)for(int i=0;i<3;i++)Fleck(45+i*11,45-i*3,deep,glint);
                }
                break;
        }
        return pixels;
    }
}
#endif
