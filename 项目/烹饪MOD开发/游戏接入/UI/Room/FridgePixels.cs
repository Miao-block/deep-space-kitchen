#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

// One logical pixel corresponds to two in the 1920x1080 room art. Draw from
// the top left; Unity's texture buffer is bottom-up. No painted inventory cells.
internal static class FridgePixels
{
    internal const int Width=164, Height=201;
    internal static Color32[] Draw(int halfGrid)
    {
        const int ink=0x292234, rubber=0x373541, groove=0x2f2b3a, rim=0x5f6868;
        const int blue=0x69898c, light=0x95aba3, shine=0xa7c9bd, frost=0xc4e4d9;
        var pixels=new Color32[Width*Height];
        void Bar(int x,int y,int w,int h,int rgb)
        {
            var color=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
            for(int row=y;row<y+h;row++)
                Array.Fill(pixels,color,(Height-1-row)*Width+x,w);
        }
        void Shell(int pad,int radius,int color)
        {
            for(int y=pad;y<Height-pad;y++)
            {
                int inset=pad+Math.Max(0,radius-Math.Min(y-pad,Height-1-pad-y));
                Bar(inset,y,Width-inset*2,1,color);
            }
        }
        // The thick compression seal is darker on the hinge side.
        Shell(0,3,ink); Shell(1,3,rim); Shell(2,3,rubber);
        Shell(4,2,groove); Shell(6,2,0x637779); Shell(7,2,0x3e4c59);
        Bar(2,7,1,187,0x484452); Bar(159,10,2,178,0x2d2936);
        Bar(11,194,142,1,light); Bar(24,195,95,1,0x404f58);
        // Recessed ceiling, enamel side walls and a dim rear plate.
        for(int y=8;y<=192;y++)
        {
            int depth=Math.Min(12,Math.Min((y-8)*2,192-y));
            int left=8+depth;
            int shade=y<16?0x373541:y<21?0x435a5f:y<48?0x54727a:
                y<64?0x52686c:y<152?0x394953:y<180?0x43555f:0x505f64;
            Bar(8,y,148,1,shade);
            if(depth<1) continue;
            Bar(8,y,depth,1,y<58?0x759194:0x546973);
            Bar(156-depth,y,depth,1,y<58?0x65828a:0x455866);
            Bar(left-1,y,1,1,0x313846); Bar(Width-left,y,1,1,0x313846);
        }
        Bar(9,15,1,173,0x859d9e); Bar(153,29,1,152,blue);
        Bar(21,19,122,2,0x3b4856); Bar(22,21,120,1,0x83a0a0);
        // A short recessed light with a cold pool, not a status display.
        for(int y=22;y<60;y++)
        {
            int x=30+(y-22)/4;
            Bar(x,y,Width-2*x,1,y<29?0x77999e:y<40?0x62838e:y<48?0x5c7b86:0x556f79);
        }
        Bar(37,9,90,10,ink); Bar(39,10,86,8,rim);
        Bar(43,11,78,7,0x517782); Bar(45,12,74,5,0x8bc6c4);
        Bar(48,12,68,4,frost); Bar(51,12,60,2,0xe1efdc);
        Bar(53,17,52,1,shine); Bar(43,19,78,1,blue);
        Bar(41,12,1,2,groove); Bar(122,12,1,2,groove);
        // Chilled return air slots, a few frost chips and an old seal patch.
        for(int x=39;x<=122;x+=5)
        {
            Bar(x,23,3,7,0x819a9d); Bar(x,23,3,6,0x363948);
            Bar(x,24,2,4,0x495765);
        }
        Bar(44,31,29,1,light); Bar(97,31,15,1,light);
        Bar(22,22,13,1,shine); Bar(22,23,7,2,light); Bar(23,25,2,4,light);
        Bar(27,25,1,1,frost); Bar(33,23,5,1,light); Bar(40,22,5,1,shine);
        Bar(131,22,11,2,light); Bar(139,24,3,3,light); Bar(137,24,1,1,frost);
        Bar(2,51,4,6,0x584d53); Bar(3,52,2,3,0x806256);
        Bar(159,157,2,9,0x584952); Bar(159,159,1,4,0x775c58);

        // Centre at (340 - 124) / 2. Leave the ceiling lamp uncovered.
        int half=Math.Clamp(halfGrid,16,88);
        int top=108-half, bottom=108+half;
        // Spring clips project just below the native cell floor. Unlike painted
        // shelves, they leave the tall bottles and wide trays free to span rows.
        for(int row=1;row<=11;row++)
        {
            int y=top+2*half*row/11-2;
            int dark=y<55?0x40535b:y<155?0x314049:0x34444d;
            int lit=y<55?0x789398:y<155?0x526671:0x65787e;
            for(int col=0;col<10;col++)
            {
                int x=82+(2*col-9)*half/11;
                Bar(x-5,y,10,2,dark);
                Bar(x-4,y,8,1,lit);
                Bar(x-5,y-1,1,1,lit);
            }
        }
        // A matching recessed grip above the usable area remains clickable
        // when all 110 cells are full. No control is drawn across inventory.
        Bar(122,8,33,11,rubber); Bar(123,9,31,9,ink);
        Bar(125,11,26,4,rim); Bar(125,11,26,1,light);
        Bar(125,14,26,1,blue);
        // Keep the recess, cold light and vents visible through the transparent grid.
        Bar(3,top-1,158,1,blue);
        Bar(5,bottom,154,1,light);
        Bar(8,bottom+1,148,1,groove);
        Bar(32,bottom+2,96,1,groove);
        // Small uneven reflections and worn corners in the existing palette.
        Bar(13,30,2,3,light); Bar(13,39,1,3,0x80999b);
        Bar(144,172,3,1,0x77888a); Bar(145,170,1,2,0x77888a);
        Bar(9,174,1,4,0x725553); Bar(10,177,2,2,0x92685a);
        Bar(31,194,6,1,0x674f52); Bar(131,194,3,1,0x6c5352);
        return pixels;
    }
}
#endif
