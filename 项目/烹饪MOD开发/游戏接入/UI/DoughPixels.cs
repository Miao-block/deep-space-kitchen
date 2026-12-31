#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

// Each cell of the physical field spans eight native pixels. All four material
// maps are sampled at the same inverse displacement while the hand is down.
internal sealed class DoughPixels
{
    internal const int Size=DoughPad.Display, Margin=18, Area=Size-2*Margin, N=DoughBatch.Side;
    private const int CellSize=Area/N;
    internal readonly Color32[] Pixels=new Color32[Size*Size];
    private readonly float[] surface=new float[Size*Size];
    internal bool HasSurface(float x,float y)
    {
        int i=Math.Clamp((int)(x*Area),0,Area-1),j=Math.Clamp((int)(y*Area),0,Area-1);
        return surface[Margin+i+(Margin+j)*Size]>.02f;
    }
    private readonly short[] source=new short[Size*Size];
    private static Color32 Rgb(int c)=>new((byte)(c>>16),(byte)(c>>8),(byte)c,255);
    private static readonly Color32[] Crust=Array.ConvertAll(new[]{
        0x493333,0x6f4333,0x926042,0xb58455,0xd8ac74,0xeac98f,0xf5dfa8,0xffefc5},Rgb);
    private static readonly Color32[] Dough=Array.ConvertAll(new[]{
        0x483b3b,0x755646,0x9e7758,0xb99570,0xdcb789,0xeacc9d,0xf3deb3,0xffefcf},Rgb);
    private static readonly Color32[] Board=MakeBoard();
    private static Color32[] MakeBoard()
    {
        var b=new Color32[Size*Size];
        for(int y=0;y<Size;y++)
        for(int x=0;x<Size;x++)
        {
            int edge=Math.Min(Math.Min(x,y),Size-1-Math.Max(x,y));
            int sx=Math.Min(x,Size-1-x),sy=Math.Min(y,Size-1-y);
            int patch=(x/9*347+y/5*521+(x/9)*(y/5)*19)%179;
            int c=edge switch{0=>0x221e29,1=>x==1||y==1?0x98888a:0x514c57,
                2 or 3=>0x635965,4=>0x312c3c,5=>0x4c4953,_=>0x615f62};
            if(sx<13 && sy<13 && (sx-8)*(sx-8)+(sy-8)*(sy-8)<=8)
                c=sy==8?0x25242a:sy<8?0xa9a594:0x777172;
            if(edge>=9 && edge<14 && (x==14||y==14||sx==9||sy==9))c=0x433d4b;
            if(edge>=14)
            {
                c=edge<16?0x433d4b:edge<18?0x726f6d:
                    edge<24?0x625f64:patch<13?0x6a676a:0x6b686a;
                if(edge>=21 && (x+4*y==256 || 5*x+y==688 || x*2-y==130) && patch>42)c=0x7b7575;
            }
            if(edge>8 && sx<=13 && (y-Margin)%CellSize==0 ||
               edge>8 && sy<=13 && (x-Margin)%CellSize==0)c=0x959588;
            b[(Size-1-y)*Size+x]=Rgb(c);
        }
        return b;
    }

    internal static int Cell(float x,float y) =>
        Math.Clamp((int)(x*N),0,N-1)+N*Math.Clamp((int)(y*N),0,N-1);
    internal static bool Edge(DoughBatch b,float x,float y)
    {
        const float step=1.65f/N;
        return x<step || y<step || x>1-step || y>1-step ||
            b.Depth[Cell(x-step,y)]<=.02f || b.Depth[Cell(x+step,y)]<=.02f ||
            b.Depth[Cell(x,y-step)]<=.02f || b.Depth[Cell(x,y+step)]<=.02f;
    }

    private readonly Color32[] hue=new Color32[N*N];
    private readonly List<(float X,float Y,Color32 C,float Weight)> marks=new();
    private void Pigments(DoughBatch b)
    {
        marks.Clear();
        float r=0,g=0,blue=0,sum=0;
        foreach(var pair in b.Ingredients)
        {
            if(pair.Value<=0)continue;
            int count=0;
            foreach(var layer in b.Powder)if(layer.Name==pair.Key)count++;
            if(count==0)
            {
                int old=DoughBatch.PowderColor(pair.Key);
                if(old!=0)marks.Add((.5f,.5f,Rgb(old),(float)pair.Value));
            }
            else foreach(var layer in b.Powder)
                if(layer.Name==pair.Key)marks.Add((layer.X,layer.Y,Rgb(layer.Color),(float)pair.Value/count));
        }
        foreach(var m in marks)
        {
            r+=m.C.r*m.Weight;g+=m.C.g*m.Weight;blue+=m.C.b*m.Weight;sum+=m.Weight;
        }
        if(sum==0){Array.Fill(hue,Rgb(0xffebc7));return;}
        r/=sum;g/=sum;blue/=sum;
        float mixed=(float)Math.Clamp(b.Uniformity*.01,0,1);
        for(int i=0;i<hue.Length;i++)
        {
            float x=(i%N+.5f)/N,y=(i/N+.5f)/N;
            float red=0,green=0,bv=0,w=0;
            foreach(var m in marks)
            {
                float dx=x-m.X,dy=y-m.Y;
                float d=.004f+dx*dx+dy*dy;
                float weight=m.Weight/(d*d);
                red+=weight*m.C.r;green+=weight*m.C.g;bv+=weight*m.C.b;w+=weight;
            }
            float k=(1-mixed)/w;
            hue[i]=new Color32((byte)Math.Min(255,red*k+r*mixed+.5f),
                (byte)Math.Min(255,green*k+g*mixed+.5f),(byte)Math.Min(255,bv*k+blue*mixed+.5f),255);
        }
    }

    // Draw at the lower rim, outside the shaped portion. This is not an
    // input target. The raised notch marks the same 60% threshold as the name.
    private void SeamMeter(DoughBatch b)
    {
        const int width=100,top=Size-13;
        int length=Math.Min(width,(int)b.Seam);
        int color=b.Seam<60?0xce8550:b.Seam<100?0x74aa92:0xdac789;
        for(int y=top-2;y<=top+7;y++)
        for(int x=Size/2-width/2-1;x<=Size/2+width/2;x++)
        {
            int dx=x-Size/2+width/2;
            int c=0;
            if(y>=top && y<=top+6)
                c=dx<0||dx==width||y==top||y==top+6?0x252534:dx<length?color:0x504857;
            if(dx==60 && (y<top+3 || y>top+4))c=0xd9cb9e;
            if(c!=0)Pixels[(Size-1-y)*Size+x]=Rgb(c);
        }
    }

    internal void Paint(DoughBatch b,string tool,float x,float y,float u,float v,bool seamArt=false)
    {
        Array.Copy(Board,Pixels,Board.Length);
        if(b.IsEmpty){Array.Clear(surface,0,surface.Length);return;}
        bool pressing=tool is "press" or "roll", moving=tool is "push" or "stretch" or "fold" or "gather" or "wrap" or "tear";
        float dx=u-x,dy=v-y,length=Math.Max(.00001f,dx*dx+dy*dy);
        float radius=tool=="roll"?.25f:.17f;
        int end=Size-Margin;
        for(int py=Margin;py<end;py++)
        for(int px=Margin;px<end;px++)
        {
            int pos=px+py*Size;
            float a=(px-Margin+.5f)/Area,c=(py-Margin+.5f)/Area;
            if(pressing || moving || tool=="mix")
            {
                float t=Math.Clamp(((a-x)*dx+(c-y)*dy)/length,0,1);
                float rx=a-x-t*dx,ry=c-y-t*dy;
                float k=Math.Max(0,1-(rx*rx+ry*ry)/(radius*radius));
                if(pressing){a-=rx*k*.52f;c-=ry*k*.52f;}
                else if(moving)
                {
                    float weight=tool=="push"?.33f:.72f;
                    a-=dx*k*weight*t;c-=dy*k*weight*t;
                }
                else {a-=ry*k*.55f;c+=rx*k*.55f;}
            }
            source[pos]=(short)Cell(a,c);
            float gx=Math.Clamp(a*N-.5f,0,N-1.001f),gy=Math.Clamp(c*N-.5f,0,N-1.001f);
            int ix=(int)gx,iy=(int)gy,idx=iy*N+ix;
            float fx=gx-ix,fy=gy-iy;
            float h=((1-fx)*b.Depth[idx]+fx*b.Depth[idx+1])*(1-fy)+
                ((1-fx)*b.Depth[idx+N]+fx*b.Depth[idx+N+1])*fy;
            surface[pos]=h;
        }
        Pigments(b);
        bool liquid=b.Flour==0 && marks.Count==0, powder=b.Water==0 && b.Oil==0;
        float wet=powder?0:1-(float)Math.Min(b.Hydration*.01,1);
        var mince=new HandPixels.FillingPaint(b);
        int fx0=Margin+(int)(b.FillX*Area),fy0=Margin+(int)(b.FillY*Area);
        for(int py=Margin-2;py<end+3;py++)
        for(int px=Margin-2;px<end+3;px++)
        {
            int p=py*Size+px,i=(Size-1-py)*Size+px;
            float h=surface[p];
            if(h<=.02f)
            {
                if(surface[p-1]>.02f || surface[p+1]>.02f || surface[p+Size]>.02f || surface[p-Size]>.02f)
                    Pixels[i]=Rgb(0x392d2d);
                else if(surface[p-2-3*Size]>.02f)Pixels[i]=Rgb(0x303333);
                continue;
            }
            int src=source[p],noise=(px*523+py*151+px*py*43)%193;
            float light=(surface[p+Size]+surface[p+1]-surface[p-Size]-surface[p-1])*6;
            int tone=Math.Clamp((int)(3.4f+Math.Min(1,h)*2+Math.Clamp(light,-2,2)),1,7);
            if(noise<9-b.Gluten*.08)tone--;
            else if(noise>189)tone=Math.Min(7,tone+1);
            int toast=(int)(b.Toast[src]*6);
            var tint=hue[src];
            int brightness=powder?(noise%3)*6+150+tone*12:118+tone*17;
            if(wet>0 && !liquid)
            {
                if(h<.19f*wet && b.Water>0)tint=Rgb(0x88b8c9);
                else if((src*3+src/N*7)%11<5*wet)brightness-=14;
            }
            byte Shade(byte value)=>(byte)Math.Clamp(value*brightness/255,0,255);
            var color=liquid?Rgb(b.Oil>b.Water?0xb38949:0x769a9c):
                toast>0?Crust[Math.Max(0,tone-toast)]:new Color32(Shade(tint.r),Shade(tint.g),Shade(tint.b),255);
            int cx=(px-Margin)%CellSize-CellSize/2,cy=(py-Margin)%CellSize-CellSize/2;
            if(b.Bubble[src]>.02f && cx*cx+cy*cy<=1+5*b.Bubble[src])
                color=b.Fermentation>110?Rgb(cy<1?0x96633c:0xf7d9a1):
                    Rgb(cy<0?0xffefcc:cy>0?0xb68d61:0xecc893);
            if(b.Crack[src]>.02f && Math.Abs(cx-(cy<0?-1:0)-(src%2))<1+b.Crack[src]*.7f)
                color=Rgb(b.Crack[src]>.6f?0x66473b:0xaa7e5c);
            int rx=px-fx0,ry=py-fy0;
            // An unwrapped sheet shows all the mince. Once folded, the optional
            // local seam art contains just the exposed sliver between the lips.
            if(b.SheetOil>0 && b.Filling==0 && toast==0)
            {
                int ax=px-Size/2, ay=py-Size/2;
                if(b.HasOilLayers)
                {
                    int band=b.Shape=="roll"?ay+20+ax*ax/650:
                        (int)Math.Sqrt(ax*ax+ay*ay)+(int)(Math.Atan2(ay,ax)*1.43)+9;
                    int edge=band%(b.Shape=="roll"?7:9);
                    if(edge==0)color=Rgb(0xb9783c);
                    else if(edge==1)color=Rgb(0xffe6a4);
                }
                else
                {
                    int glint=(px+py*2+ax*ax/340)%23;
                    if(glint<=3 && noise%5!=0)color=Rgb(glint==0?0xffefb4:0xe3b05b);
                }
            }
            if(!seamArt && b.Filling>0 && b.Seam<60 && !b.Reversed)
            {
                // Keep a loose mound at the actual point of deposit. Closed
                // seams have only a thin opening in the corresponding sprite.
                if(b.Closure=="" && Math.Abs(rx)<33 && Math.Abs(ry)<24)
                {
                    int sx=rx+3+ry/6,sy=ry+2;
                    int block=(px/4*197+py/3*79+px/4*(py/3)*211)%19;
                    int edge=sx*sx*2+sy*sy*4-1060-(block-9)*24;
                    int clumps=Math.Min((rx-19)*(rx-19)+(ry-3)*(ry-3)-63,
                        Math.Min((rx+22)*(rx+22)+(ry-6)*(ry-6)-30,
                            (rx-9)*(rx-9)+(ry+13)*(ry+13)-39));
                    if(edge<0 || clumps<0)
                        color=Rgb(mince.Pixel(Math.Max(-edge/1060f,-clumps/120f),px,py));
                    else if((sx-2)*(sx-2)*2+(sy-2)*(sy-2)*4<1150 || clumps<19)
                        color=Dough[3];
                }
                else if(b.Closure!="")
                {
                    int fillRadius=Math.Max(1,(int)(14*(1-b.Seam/60)));
                    int distance=rx*rx+ry*ry;
                    if(distance<fillRadius*fillRadius)
                        color=Rgb(mince.Pixel(1-distance/(float)(fillRadius*fillRadius),px,py));
                }
            }
            // A shallow imprint on the underside guides the next pinch.
            // It follows SealDistance including the mirrored edge of a roll,
            // without showing the filling through the back of the dough.
            if(b.Filling>0 && b.Reversed && b.Closure!="" && toast==0)
            {
                int d=rx*rx+ry*ry;
                int ridge=b.Closure=="gather" ? (int)Math.Sqrt(d)-12 :
                    b.Closure=="fold" ? ry+24-rx*rx/115 : ry-rx/10;
                if(Math.Abs(rx)<61 && Math.Abs(ridge)<=1)
                    color=Dough[ridge<0?7:b.Seam<60?3:4];
                if(b.Closure=="gather" && d<22 && b.Seam<60)color=Dough[4];
            }
            if(!seamArt && b.Closure!="" && b.Filling>0 && !b.Reversed && toast==0)
            {
                int d=rx*rx+ry*ry;
                if(b.Closure=="gather" && d<1070)
                {
                    float pleat=MathF.Cos(10*MathF.Atan2(ry,rx)+d*.0016f);
                    if(d<14 || pleat<-.76f)color=Dough[d<14?2:3];
                    else if(pleat>.75f)color=Dough[7];
                }
                else if(b.Closure=="fold" && Math.Abs(rx)<63)
                {
                    int seam=ry+24-rx*rx/115;
                    if(Math.Abs(seam)<=2)color=Dough[(rx+50)%6<2?3:seam<0?6:7];
                }
                else if(b.Closure=="wrap" && Math.Abs(rx)<61)
                {
                    int seam=ry+rx/10;
                    if(Math.Abs(seam)<2)color=Dough[seam<0?3:6];
                }
            }
            if(b.Covered && ((px+2*py)%39<=2 || noise<28))color=Rgb(0xb8cfc5);
            Pixels[i]=color;
        }
        if(b.Filling>0 && b.Closure!="")SeamMeter(b);
        if(tool.Length>0)
        {
            int ax=Margin+(int)(x*Area),ay=Margin+(int)(y*Area);
            int bx=Margin+(int)(u*Area),by=Margin+(int)(v*Area);
            if(tool is "cut" or "heat" or "seal")
            {
                int steps=Math.Max(1,Math.Max(Math.Abs(ax-bx),Math.Abs(ay-by)));
                for(int j=0;j<=steps;j++)
                    Pixels[(Size-1-ay-(by-ay)*j/steps)*Size+ax+(bx-ax)*j/steps]=
                        Rgb(tool=="cut"?0x231f26:tool=="heat"?0xed7736:0xffdf95);
            }
            for(int q=-4;q<=4;q++) if(Math.Abs(q)>1)
            {
                Pixels[(Size-1-by)*Size+bx+q]=Rgb(0xffe795);
                Pixels[(Size-1-by+q)*Size+bx]=Rgb(0xffe795);
            }
        }
    }
}
#endif
