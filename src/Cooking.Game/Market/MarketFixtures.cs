#if COOKING_WALL
using UnityEngine;
using UnityEngine.UI;
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private sealed partial class MarketScreen
    {
        // One four-pixel dot in the original 1920×1080 wall space. Reuse the
        // painted parts throughout a visit. Backgrounds belong to ModLoader.
        private enum Part { Name, Station, West, East, Tag, Stamp, Key, Shadow, Till, Slip, Folder, Register, Check, Clip }
        private readonly Dictionary<(Part,int,int,Color32),Texture2D> fittings=new();
        private RectTransform Fixture(Transform parent,Part part,int x,int y,int w,int h,Color32 face=default)
        {
            var key=(part,w,h,face);
            if(!fittings.TryGetValue(key,out var texture))
                fittings[key]=texture=Paint(part,(w+3)/4,(h+3)/4,face);
            var r=Box(part.ToString(),parent,x,y,w,h);
            var raw=r.gameObject.AddComponent<RawImage>();
            raw.texture=texture;raw.raycastTarget=false;
            return r;
        }

        private static Texture2D Paint(Part part,int w,int h,Color32 face)
        {
            var px=new Color32[w*h];
            var shade=new Color32(21,12,33,112);
            var hole=new Color32(28,20,40,255);
            var dark=new Color32(44,33,52,255);
            var steel=new Color32(74,72,91,255);
            var metal=new Color32(117,117,128,255);
            var glint=new Color32(184,178,169,255);
            var yellow=new Color32(216,149,73,255);
            var old=new Color32(165,122,92,255);
            var kraft=new Color32(200,174,132,255);
            var brass=new Color32(143,85,59,255);
            void Mark(int x,int y,Color32 value)
            {
                if(x>=0 && x<w && y>=0 && y<h)px[(h-y-1)*w+x]=value;
            }
            void Bar(int x,int y,int width,int height,Color32 value)
            {
                for(int row=y;row<y+height;row++)
                    for(int col=x;col<x+width;col++)Mark(col,row,value);
            }
            void Bevel(int x,int y,int width,int height,Color32 fill,int cut=1)
            {
                for(int i=0;i<height;i++)
                {
                    int trim=Math.Max(0,cut-Math.Min(i,height-i-1));
                    Bar(x+trim,y+i,width-2*trim,1,fill);
                }
            }
            void Bolt(int x,int y)
            {
                Bar(x,y-1,1,3,hole);Bar(x-1,y,3,1,hole);
                Mark(x,y,metal);Mark(x,y-1,glint);
            }
            void Rivet(int x,int y)
            {
                Bar(x,y,2,2,hole);Mark(x,y,glint);
            }
            void LCD(int x,int y,int width,int height)
            {
                Bevel(x,y+1,width,height,metal);
                Bevel(x,y,width,height,hole);
                Bar(x+1,y+1,width-2,height-2,new(25,37,45,255));
                Bar(x+2,y+2,width-4,height-4,new(33,53,55,255));
                for(int i=3;i<height-2;i+=2)Bar(x+2,y+i,width-4,1,new(37,58,61,255));
            }
            switch(part)
            {
                case Part.Shadow:
                    for(int i=0;i<h;i++)
                    {
                        double offset=(i+.5)/h*2-1;
                        int radius=(int)(w*.5*Math.Sqrt(1-offset*offset));
                        Bar(w/2-radius,i,2*radius,1,new(24,13,38,80));
                        if(i>=h/3 && i<h-h/3)
                            Bar(w/2-radius*3/4,i,2*(radius*3/4),1,new(22,15,40,128));
                    }
                    break;
                case Part.Tag:
                    // Folded labels. Two flat brass clips on the face of the counter.
                    Bevel(2,4,w-2,h-4,shade);
                    Bevel(0,2,w-2,h-3,hole);
                    Bevel(1,3,w-4,h-5,old);
                    Bar(2,3,w-6,h-6,face);
                    Bar(2,3,w-6,1,Ivory);
                    Bar(2,h-4,w-6,1,kraft);
                    Bar(1,h-2,w-3,1,dark);
                    Mark(3,h-5,kraft);Mark(w-5,4,kraft);
                    foreach(int cx in new[]{5,w-9})
                    {
                        Bar(cx,0,4,5,hole);Bar(cx+1,0,2,4,steel);
                        Bar(cx+1,1,2,1,glint);Bar(cx+1,3,2,1,metal);
                    }
                    break;
                case Part.Stamp:
                    Bevel(1,1,w-1,h-1,shade,2);
                    Bevel(0,0,w-1,h-1,hole,2);
                    Bevel(1,1,w-3,h-3,face);
                    Bar(3,1,w-7,1,new(201,219,193,125));
                    break;
                case Part.West:
                case Part.East:
                    for(int i=0;i<h-1;i++)
                    {
                        int cut=Math.Abs(h/2-1-i);
                        int start=part==Part.West?cut:0;
                        Bar(start,i,w-cut,1,hole);
                        if(i>0 && i<h-2)
                        {
                            Bar(start+2,i,w-cut-4,1,i==1?metal:i==h-3?dark:steel);
                            Bar(start+3,i,w-cut-6,1,i==1?metal:face);
                        }
                    }
                    for(int i=-4;i<=4;i++)
                    {
                        int d=Math.Abs(i);
                        Bar(part==Part.West?6+d:w-9-d,h/2-1+i,3,1,Amber);
                    }
                    for(int i=0;i<3;i++)Bar(part==Part.West?13+i:w-14-i,h/2-1,1,1,Amber);
                    break;
                case Part.Name:
                case Part.Station:
                    Bevel(1,2,w-1,h-2,shade,2);
                    Bevel(0,0,w-1,h-1,hole,2);
                    Bevel(1,1,w-3,h-3,part==Part.Name?brass:steel);
                    Bar(2,1,w-5,1,part==Part.Name?yellow:metal);
                    Bar(2,h-3,w-5,1,dark);
                    Bevel(2,2,w-5,h-6,face);
                    Bar(4,2,w/4,1,part==Part.Name?kraft:metal);
                    Bolt(4,4);Bolt(w-6,h-6);Rivet(w-6,3);Rivet(3,h-6);
                    break;
                case Part.Key:
                    Bevel(0,1,w,h-1,hole,2);
                    Bevel(1,0,w-2,h-2,hole);
                    Bevel(1,1,w-2,h-3,dark);
                    Bevel(1,1,w-2,h-4,face);
                    Bar(2,1,w-4,1,new(255,242,207,130));
                    Bar(2,h-4,w-4,1,new(28,12,33,75));
                    Mark(1,2,glint);Mark(w-2,h-4,steel);
                    break;
                case Part.Till:
                    // Worn steel cash register, rear printer slot, recessed
                    // green display, air intake, mechanical selector bank.
                    Bevel(1,h-10,w-1,10,shade,4);
                    Bevel(8,h-5,w-16,5,hole);
                    Bar(19,h-3,w-38,3,shade);
                    Bevel(5,2,w-10,h-7,hole,3);
                    Bevel(6,3,w-12,h-9,steel,2);
                    Bar(9,3,w-18,2,glint);
                    Bar(8,4,w-16,2,metal);
                    Bar(10,5,w-20,2,hole);
                    Bar(12,7,w-24,1,metal);
                    Bevel(4,9,w-8,30,hole,2);
                    Bevel(5,10,w-10,28,new(80,94,102,255),2);
                    Bar(7,10,w-14,1,new(139,145,143,255));
                    Bar(5,12,1,24,metal);
                    Bar(w-7,12,2,24,steel);
                    LCD(9,13,w-24,22);
                    for(int i=0;i<4;i++)Bar(w-13,18+i*3,5,2,dark);
                    Bar(w-13,14,5,2,hole);Bar(w-12,14,3,1,Sea);
                    Bolt(7,12);Bolt(w-8,34);Rivet(6,34);Rivet(w-9,12);
                    Bar(13,11,9,1,metal);Mark(26,10,old);Mark(27,10,brass);
                    for(int i=0;i<4;i++)Bar(4-i,38+i,w-8+i*2,1,i==0?dark:i==1?metal:steel);
                    Bevel(1,40,w-2,h-43,hole,2);
                    Bevel(2,41,w-4,h-45,steel);
                    Bar(3,41,w-6,1,glint);Bar(4,42,w-8,1,metal);
                    Bar(4,h-8,w-8,2,dark);Bar(4,h-6,w-8,1,metal);
                    Bar(9,h-8,6,1,brass);Mark(14,h-7,old);
                    for(int i=0;i<3;i++)Bar(w-24+i*4,h-7,3,1,i==0?yellow:metal);
                    break;
                case Part.Slip:
                    Bar(2,3,w-2,h-3,shade);
                    Bar(0,2,w-2,h-2,old);
                    Bar(1,1,w-4,h-1,face);
                    Bar(2,1,1,h-1,kraft);Bar(w-5,2,1,h-2,kraft);
                    for(int i=1;i<w-3;i+=3)Bar(i,0,2,1,face);
                    for(int i=5;i<h-3;i+=5)
                    {
                        Bar(2,i,1,2,old);Bar(w-5,i,1,2,old);
                    }
                    break;
                case Part.Folder:
                    Bevel(1,3,w-1,h-3,shade,3);
                    Bevel(0,2,w-2,h-3,hole,3);
                    Bevel(1,3,w-4,h-5,brass,2);
                    Bar(3,4,w-8,h-7,old);
                    Bar(5,5,w-12,h-10,hole);
                    Bar(5,4,w-13,h-10,kraft);
                    Bar(4,4,w-13,h-11,face);
                    Bar(4,4,w-13,1,Ivory);
                    Bar(11,4,1,h-11,new(198,147,120,255));
                    for(int i=10;i<h-9;i+=9)Bar(6,i,2,2,old);
                    Bolt(3,h-5);Bolt(w-6,h-5);
                    break;
                case Part.Register:
                    Bevel(2,3,w-2,h-3,shade,3);
                    Bevel(0,1,w-2,h-3,hole,3);
                    Bevel(1,2,w-4,h-5,steel,2);
                    Bar(3,2,w-8,1,glint);
                    LCD(4,5,w-10,h-13);
                    Bolt(3,4);Bolt(w-6,4);Bolt(3,h-6);Bolt(w-6,h-6);
                    break;
                case Part.Check:
                    Bar(1,1,10,9,dark);Bar(2,2,8,7,face);
                    Bar(4,6,2,2,Ink);Bar(5,7,2,1,Ink);
                    for(int i=0;i<4;i++)Bar(6+i,6-i,2,1,Ink);
                    break;
                case Part.Clip:
                    Bevel(0,2,w,h-2,hole);
                    Bevel(1,1,w-2,h-3,steel);
                    Bar(2,2,w-4,1,glint);Bar(1,h-3,w-2,1,metal);
                    Bar(w/4,0,w/2,2,hole);
                    Bar(w/4+1,0,w/2-2,1,metal);
                    Bolt(4,h/2);Bolt(w-5,h/2);
                    break;
            }
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false)
            { name="Market "+part,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp };
            tex.SetPixels32(px);tex.Apply(false,true);
            return tex;
        }
    }
}
#endif
