#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

// One sprite per storage window. The closed fixture and the 26x5 save grid
// remain untouched. Only the wall revealed by removing the machine changes.
internal sealed class ShelfLining : MonoBehaviour
{
    private Texture2D? texture;
    private Sprite? sprite;
    internal Sprite SpriteForRack()
    {
        if(sprite!=null) return sprite;
        texture=new Texture2D(440,98,TextureFormat.RGBA32,false)
            { name="Inset spice rack",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp };
        texture.SetPixels32(Draw());
        texture.Apply(false,true);
        return sprite=Sprite.Create(texture,new Rect(0,0,440,98),new Vector2(.5f,.5f),
            100,0,SpriteMeshType.FullRect);
    }

    internal static Color32[] Draw()
    {
        var pixels=new Color32[440*98];
        void Bar(int x,int y,int w,int h,int rgb)
        {
            var c=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
            for(int j=y;j<y+h;j++) Array.Fill(pixels,c,(97-j)*440+x,w);
        }
        // The light above the worktop catches the left return and lower lip.
        Bar(0,0,440,98,0x392e3c);
        Bar(1,0,438,94,0x292234);
        Bar(3,1,434,90,0x373541);
        Bar(4,1,432,1,0x554d55);
        for(int y=2;y<89;y++)
        {
            int depth=Math.Min(14,Math.Min(2*(y-2),2*(89-y)));
            Bar(5,y,430,1,y<10?0x24202f:0x544952);
            Bar(5,y,depth,1,y<25?0x35303f:0x45404c);
            Bar(435-depth,y,depth,1,y<30?0x252130:0x322c3b);
            if(depth<14) continue;
            int tone=y<14?0x2f2b3a:y<21?0x392e3c:y<30?0x3e3644:y<68?0x443c4a:0x413947;
            Bar(19,y,402,1,tone);
            Bar(19,y,2,1,0x272335);
            Bar(420,y,1,1,0x221e2e);
            if(y>=19)
            {
                int x=68+(y-19)/2;
                Bar(x,y,290-y/2,1,y<28?0x3c3645:y<70?0x48414d:0x453c49);
            }
        }
        // A dark keyway with a thin ledge at the bottom of each 16 px bay.
        // Keep the entire niche open: no divider, slot overlay or hit target.
        for(int row=0;row<5;row++)
        {
            int y=5+16*row;
            int slot=row==0?0x231e2d:0x362f3c;
            int lip=row==0?0x453943:0x584d58;
            for(int col=0;col<26;col++)
            {
                int x=12+16*col;
                Bar(x+7,y+3,2,3,slot);
                Bar(x+7,y+6,2,1,lip);
                Bar(x+2,y+14,12,2,slot);
                Bar(x+3,y+14,10,1,lip);
                Bar(x+2,y+13,1,2,lip);
            }
        }
        Bar(21,85,399,1,0x2b2736);
        Bar(6,88,428,2,0x837f77);
        Bar(11,88,301,1,0xa39f8d);
        Bar(6,90,428,2,0x524b52);
        Bar(2,93,436,2,0x231e2d);
        foreach(int x in new[]{8,425})
        {
            Bar(x,17,5,57,0x272333);
            for(int y=19;y<74;y+=12)
            {
                Bar(x+1,y,3,6,0x59505a);
                Bar(x+1,y,3,5,0x1c1927);
            }
        }
        foreach(int x in new[]{28,412})
            foreach(int y in new[]{13,73})
            {
                Bar(x,y,4,4,0x292334);
                Bar(x+1,y,2,2,0x574e59);
            }
        foreach(int x in new[]{28,97,168,271,391})
        {
            Bar(x,89,8,2,0x5d4343);
            Bar(x+1,88,3,2,0x875645);
            Bar(x+6,89,1,4,0x42323b);
            Bar(x-3,90,1,1,0x282231);
        }
        Bar(324,83,45,1,0x66585a);
        Bar(49,84,20,1,0x695d61);
        return pixels;
    }

    private void OnDestroy()
    {
        if(sprite!=null) Destroy(sprite);
        if(texture!=null) Destroy(texture);
    }
}
#endif
