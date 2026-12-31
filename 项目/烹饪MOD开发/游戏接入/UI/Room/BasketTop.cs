#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

// Same 128 px plate as both overhead pot sprites. Screen y grows downwards.
internal static class BasketTop
{
    private static Sprite? open,closed;
    internal static Sprite SpriteFor(bool lid)
    {
        ref var cache=ref (lid ? ref closed : ref open);
        if(cache!=null)return cache;
        var tex=new Texture2D(128,128,TextureFormat.RGBA32,false)
            {name=lid?"Steamer lid":"Steamer deck",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
        tex.SetPixels32(Draw(lid));
        tex.Apply(false,true);
        return cache=Sprite.Create(tex,new Rect(0,0,128,128),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
    }

    internal static void Clear()
    {
        if(open!=null)SurfaceArt.ReleaseGenerated(open);
        if(closed!=null)SurfaceArt.ReleaseGenerated(closed);
        open=closed=null;
    }

    internal static Color32[] Draw(bool lid)
    {
        var pixels=new Color32[128*128];
        void Put(int x,int y,int rgb)=>pixels[(127-y)*128+x]=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        void Block(int x,int y,int w,int h,int c)
        {
            for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++)Put(i,j,c);
        }
        const int ink=0x292335,dark=0x383343,iron=0x45484d,steel=0x606b6b,
            matt=0x88948b,edge=0xaab0a2,light=0xcecab3;
        // The bottom skirt projects beyond the lower pot's inner lip. The
        // front channel is deliberately exposed below the two locking tabs.
        for(int y=8;y<115;y++)
        for(int x=14;x<114;x++)
        {
            double u=x-63.5,v=(y-59.5)*1.04;
            double r=Math.Sqrt(u*u+v*v),key=u+.85*v;
            bool lit=key<5;
            if(r>=49)
            {
                double skirt=Math.Sqrt(u*u+(v-7)*(v-7));
                if(skirt<49)Put(x,y,skirt>47?ink:skirt>46?steel:skirt>43?iron:dark);
                continue;
            }
            int c=r>47.5?ink:r>46.4?(lit?light:matt):r>44?(lit?edge:steel):
                r>42.5?(lit?matt:iron):r>40.5?dark:r>38.5?(lit?iron:steel):0;
            if(c==0)
            {
                if(lid)
                {
                    c=r>37?steel:r>35?(lit?light:matt):r>33?iron:r>31?(lit?edge:steel):
                        key< -25?edge:key< -19?light:key< -14 || (key>4 && key<9)?edge:
                        key<24?matt:steel;
                }
                else
                {
                    // The perforations are punched out of a stamped sheet.
                    // Keep the highlights one pixel below the ventilation cuts.
                    int a=(x+((y/7&1)*4))%9,b=y%7;
                    c=r>36?dark:r>34?steel:
                        a<4 && b<3?(b==2?iron:dark):a<4 && b==3?edge:
                        key< -28?steel:key<16?matt:0x747f79;
                }
            }
            Put(x,y,c);
        }
        foreach(int x in new[]{7,103})
        {
            Block(x+2,43,14,32,ink);Block(x,46,18,26,ink);
            Block(x+1,46,16,24,iron);Block(x+3,44,12,26,steel);
            Block(x+4,44,10,2,edge);Block(x+3,46,2,23,matt);
            Block(x+3,50,12,15,dark);Block(x+4,51,10,12,iron);
            Block(x+4,51,10,2,steel);Block(x+4,64,10,1,matt);
            Block(x+7,46,3,3,dark);Block(x+7,46,2,2,light);
            Block(x+7,67,3,3,dark);Block(x+7,67,2,2,edge);
        }
        if(lid)
        {
            Block(45,54,38,14,iron);Block(45,49,38,13,ink);Block(46,50,36,11,iron);
            Block(47,50,17,1,matt);Block(47,51,34,10,dark);Block(48,52,32,9,edge);
            for(int y=48;y<=60;y+=6)
            {
                Block(85,y+1,4,3,edge);Block(85,y,3,3,dark);
            }
        }
        return pixels;
    }
}
#endif
