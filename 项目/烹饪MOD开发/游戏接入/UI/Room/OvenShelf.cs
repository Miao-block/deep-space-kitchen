#if COOKING_WALL
using UnityEngine;
namespace ProbablyStolenCooking.Integration;

// The door, tray and pointer share OvenBlank's top-left coordinate system.
// A raised bath is cyan, stored water sits behind a dim front rail.
internal static class OvenShelf
{
    private static readonly Sprite?[] frames=new Sprite?[18*4];

    internal static bool OnEdge(float x,float y)=>
        x>=21 && x<205 && y>=75 && y<108 && (y>=100 || x<39 || x>=185);

    internal static int Frame(int water,bool raised,bool hot)
    {
        int offset=hot?9:0;
        if(water<=0)return offset;
        int level=Math.Min(4,1+(water-1)/25000);
        return offset+(raised?level:4+level);
    }

    internal static Sprite Image(int index)
    {
        if(frames[index] is {} cached && cached!=null)return cached;
        var tex=new Texture2D(96,16,TextureFormat.RGBA32,false)
            {name="Oven water tray",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
        tex.SetPixels32(Draw(index));
        tex.Apply(false,true);
        return frames[index]=Sprite.Create(tex,new Rect(0,0,96,16),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
    }

    internal static Color32[] Draw(int index)
    {
        var pixels=new Color32[96*16];
        void Line(int x,int y,int length,int rgb)
        {
            var c=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
            for(int i=x;i<x+length;i++)pixels[(15-y)*96+i]=c;
        }
        int samples=index/18;
        index%=18;
        bool hover=index>=9;
        index%=9;
        bool raised=index is >=1 and <=4;
        int level=raised?index:Math.Max(0,index-4);
        for(int y=0;y<15;y++)
        {
            int left=Math.Max(5,10-y/2),span=96-2*left;
            Line(left-1,y,span+2,0x211c29);
            Line(left,y,span,0x7e7063);
            if(y>0)Line(left+1,y,span-2,0x46353b);
        }
        if(level>0)
        {
            int water=raised?0x427988:0x39485b,shine=raised?0xbce0d8:0x687886;
            for(int y=13-2*level;y<14;y++)
            {
                int left=Math.Max(6,11-y/2);
                Line(left,y,11-left,water);Line(85,y,11-left,water);
                if(y==13-2*level)
                {
                    Line(left,y,11-left,shine);Line(85,y,11-left,shine);
                }
            }
            Line(6,13,84,water);
            Line(15,13,9,shine);Line(68,13,4,shine);
        }
        // The dry insert remains above the bath. Its dark top and bright lip
        // follow the food, leaving only the two gutters and front edge wet.
        for(int y=0;y<12;y++)
        {
            int left=14-y/4;
            Line(left-1,y,98-2*left,0x251e2b);
            Line(left,y,96-2*left,y<2?0xb8a58a:0x93806e);
            if(y>1&&y<10)Line(left+1,y,94-2*left,y<4?0x382d35:0x514044);
        }
        Line(12,10,72,0xc4ad8f);Line(45,10,6,0x8c7864);
        for(int n=0;n<samples;n++)
        {
            // Match the centre of each 48×36 sample in OvenDrawing.Slide.
            int x=24+(3-samples)*25/2+25*n;
            Line(x-6,8,12,0x30252e);Line(x-4,9,9,0x3d3039);
        }
        Line(12,11,72,0x6f5c58);Line(11,12,74,0x251e2b);
        Line(5,14,86,0x98765f);Line(4,15,88,0x211c29);
        Line(32,14,31,0x33262c);Line(34,15,27,0x755d51);
        if(hover)
        {
            Line(7,9,4,0x86d5ca);Line(85,9,4,0x86d5ca);
            Line(7,13,22,0x62b5b2);Line(67,13,22,0x62b5b2);
            Line(34,13,27,0xb1f2df);
        }
        return pixels;
    }

    internal static void Clear()
    {
        foreach(var icon in frames)
            if(icon!=null)SurfaceArt.ReleaseGenerated(icon);
        Array.Clear(frames,0,frames.Length);
    }
}
#endif
