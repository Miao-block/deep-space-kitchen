#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
namespace ProbablyStolenCooking.Integration;

internal sealed class HandPixels
{
    // The machinery window displays one source texel per logical pixel.
    // The old 362 px film shrank fractional texels and shimmered on motion.
    internal const int Size=DoughPad.Display,Area=197;
    const int W=Size,H=Size,X=W/2,Y=H/2,N=W*H;
    internal readonly Color32[] Pixels=new Color32[N];
    private static readonly int[] Floor=Basin();
    private readonly int[] pixels=new int[N];
    private readonly Cell[] cells=new Cell[N];
    private struct Cell
    {
        public float Red,Green,Blue,Density,Smooth,Wet,Salt,Oil,Filling,Crack,
            Pull,Flour,Nearest,Second,FreeWater,Metal;
    }
    private static int Color(int r,int g,int b)=>(Math.Clamp(r,0,255)<<16)|
        (Math.Clamp(g,0,255)<<8)|Math.Clamp(b,0,255);
    private static int Light(int c,int v)=>Color((c>>16&255)+v,(c>>8&255)+v,(c&255)+v);
    private static int Noise(int x,int y)
    {
        uint v=unchecked((uint)(x*835681+y*2934079));
        v^=v>>13;v*=187765331;
        return (int)((v^(v>>11))&255);
    }

    private static int[] Basin()
    {
        var floor=new int[N];
        for(int y=0;y<H;y++)for(int x=0;x<W;x++)
        {
            double a=x-X+.5,b=y-Y+.5,r=Math.Sqrt(a*a+b*b);
            double normal=(-a*.65-b*.76)/Math.Max(1,r);
            int grain=Noise(x/4,y/3);
            int c;
            if(r>114)c=0x333132;
            else if(r>98.5)
            {
                // Rolled edge, flat chipped enamel, then the inner shadow.
                bool lit=normal>.20, spec=normal>.74 || normal<-.95;
                c=r>112?0x241e2c:r>110?0x44404b:r>109?0x726570:
                    r>106?lit?0x9b9a90:0x736c71:r>105?lit?0xc7c1a0:0x959588:
                    r>101?lit?0x828a83:0x676971:r>100?0x4c4856:0x312c3c;
                if(spec && r>105 && r<108)c=0xb8b7a2;
                if(r>102 && r<109 && grain<12)
                    c=Noise(x,y)<75?0x8b5a4d:0x62505a;
            }
            else
            {
                int ring=(int)(r+normal*5);
                c=ring>=98?0x332e3f:ring>=94?0x403847:ring>=88?0x4d4754:
                    ring>=82?0x544f5a:ring>=62?0x615f66:0x67666b;
                if(r>=78 && r<80)c=normal>0?0x534f5b:0x797777;
                if(r>80 && r<95 && b<0 && Math.Abs(a)<(y%8==0?6:1))c=0x888489;
                if(r>89 && grain<24)c=Light(c,-5);
                if(r<76 && (x+3*y==351 || 3*x+7*y==1210) && (grain&3)==0)c=0x797777;
            }
            floor[x+y*W]=c;
        }
        return floor;
    }
    readonly struct Point{
        public readonly float X,Y;
        public Point(Vector2 p){X=Size+(p.x-.5f)*Area*2;Y=Size+(p.y-.5f)*Area*2;}
    }
    Point last,fold;
    float ux,uy,fx,fy,palm,seam;
    internal void Start(Vector2 pos){last=new(pos);palm=1;ux=0;uy=-1;direction=false;}
    bool direction,held;
    internal void Push(Vector2 pos){var p=new Point(pos);
        float dx=p.X-last.X,dy=p.Y-last.Y,len=MathF.Sqrt(dx*dx+dy*dy);
        if(len<3)return;
        dx/=len;dy/=len;
        if(direction && ux*dx+uy*dy<-.2f){fold=last;fx=ux;fy=uy;seam=1;}
        direction=true;ux=dx;uy=dy;last=p;held=true;palm=1;
    }
    public void Release(){held=false;}
    public void Reset(){palm=seam=0;held=false;}
    public bool Tick(float seconds){if(palm<.005f&&seam<.005f)return false;
        if(!held)palm*=MathF.Exp(-seconds*5);
        seam*=MathF.Exp(-seconds*.95f);return true;
    }
    float HandLight(int x,int y){
        float scale=313f/Area;
        float a=(x-last.X*.5f)*scale,b=(y-last.Y*.5f)*scale;
        float u=a*ux+b*uy,v=b*ux-a*uy;
        float q=MathF.Sqrt(u*u+v*v*.62f);
        float shadow=palm*(Math.Clamp((q-28)/9,-1,0)*19+Math.Max(0,1-Math.Abs(q-29)/6)*13);
        if(u>3 && u<41 && Math.Abs(v)<26)shadow-=palm*Math.Max(0,1-Math.Abs(v%12)/3)*9;
        if(seam>.01f){
            a=(x-fold.X*.5f)*scale;b=(y-fold.Y*.5f)*scale;
            u=a*fx+b*fy;v=b*fx-a*fy;
            float d=u+31+v*v*.008f;
            float f=seam*Math.Max(0,1-v*v/1800);
            shadow+=f*(Math.Max(0,1-Math.Abs(d+6)/6)*24-Math.Max(0,1-Math.Abs(d)/4)*52);
        }
        return shadow;
    }
    private static bool Inside(int x,int y)
    {
        int a=x*2+1-W,b=y*2+1-H;
        return a*a+b*b<=Area*Area;
    }

    // One palette for the open sheet and the bowl. Use only the filling
    // provenance: a wheat skin must never turn minced greens into beige paste.
    internal readonly struct FillingPaint
    {
        private readonly int green,red,gold,dark,protein;
        public FillingPaint(DoughBatch b)
        {
            float total=0,leaves=0,fruit=0,egg=0,meat=0;
            if(b.Sources!=null)
                foreach(var s in b.Sources)
                {
                    if(!s.Filling || s.Amount<=0)continue;
                    float amount=(float)s.Amount;
                    total+=amount;
                    bool Has(string tag)=>Array.IndexOf(s.Tags,tag)>=0;
                    if(Has("肉") || Has("肉类") || Has("鱼"))meat+=amount;
                    else if(Has("茄果") || Has("水果") || Has("营养果"))fruit+=amount;
                    else if(Has("叶菜") || Has("蔬菜"))leaves+=amount;
                    else if(Has("蛋") || Has("玉米"))egg+=amount;
                }
            float weight=total>0 ? 256/total : 0;
            green=(int)(leaves*weight); red=green+(int)(fruit*weight);
            gold=red+(int)(egg*weight); protein=gold+(int)(meat*weight);
            dark=(int)(b.FillingChar*.58+b.FillingMaturity*.13);
        }

        internal int Pixel(float density,int x,int y)
        {
            // A few staggered, chipped clusters catch light on the upper edge.
            int patch=Noise(x/3,y/4),u=x+3*(y/5)+(patch&1),v=y+(x/7)%3;
            int group=Noise(u/5,v/4);
            int c=group<green?0x78884b:group<red?0xb6523c:group<gold?0xdca952:
                group<protein?0xb66451:0xa57953;
            int grain=Noise(u/4,v/3);
            if(grain<15)c=0xdbc38a;
            int shade=(grain/55-2)*11+(u%5==0 || v%4==0 ? 17 : v%4==3 ? -18 : 0);
            return Light(c,shade+(density>.48f?8:density<.16f?-46:-8)-dark);
        }
    }

    internal void Paint(DoughBatch b){var batch=b.Table;
        var mince=new FillingPaint(b);
        Array.Clear(cells,0,N);
        Array.Copy(Floor,pixels,N);
        bool formed=b.Formed;
        int left=W,right=0,top=H,bottom=0;
        foreach(var grain in batch.Grains){
            float x0=X-.5f+(grain.X-.5f)*Area,y0=Y-.5f+(grain.Y-.5f)*Area;
            float radius=grain.Radius*Area*(1.65f+.72f*grain.Smoothness+.32f*grain.Cohesion);
            int tone=DoughBatch.PowderColor(grain.PowderId);
            float rr=1/(radius*radius);
            int x1=Math.Max(3,(int)(x0-radius)),x2=Math.Min(W-4,(int)(x0+radius));
            int y1=Math.Max(3,(int)(y0-radius)),y2=Math.Min(H-4,(int)(y0+radius));
            left=Math.Min(left,x1);right=Math.Max(right,x2);top=Math.Min(top,y1);bottom=Math.Max(bottom,y2);
            for(int y=y1;y<=y2;y++)for(int x=x1;x<=x2;x++){
                float z=1-((x-x0)*(x-x0)+(y-y0)*(y-y0))*rr;
                if(z<=0)continue;
                z*=z;
                ref var p=ref cells[x+y*W];
                if(grain.Filling>0){p.Filling+=z;continue;}
                if(grain.Flour>0){
                    if(z>=p.Nearest){p.Second=p.Nearest;p.Nearest=z;}
                    else p.Second=Math.Max(p.Second,z);
                }
                if(grain.Water>grain.Flour*.45f)p.FreeWater+=z*(grain.Water-grain.Flour*.45f);
                // A metallic additive rides in the non-flour channel.
                // Keep the silver flecks visible without counting them as flour.
                if(tone==0x959faa && grain.Flour==0)p.Metal+=z;
                if(tone!=0){
                    float f=z*grain.Flour;
                    p.Red+=f*((tone>>16&255)-255);p.Green+=f*((tone>>8&255)-235);p.Blue+=f*((tone&255)-199);
                }
                p.Density+=z;p.Flour+=z*grain.Flour;p.Smooth+=z*grain.Smoothness;
                p.Wet+=z*grain.Water;p.Salt+=z*grain.Salt;p.Oil+=z*grain.Oil;
                p.Crack+=z*grain.Crack;p.Pull+=z*grain.Stress;
            }
        }
        for(int y=top;y<=bottom;y++)for(int x=left;x<=right;x++){
            int i=y*W+x;
            ref var p=ref cells[i];
            if(!Inside(x,y))continue;
            float h=p.Density;
            int m=Noise(x,y),q=Noise(x/2,y/2);
            if(p.Filling>.075f+q*.00045f){
                pixels[i]=mince.Pixel(p.Filling,x,y);
                continue;
            }
            if(h<.022f||h<.12f&&m<100&&p.Smooth<h*.5f){
                if(cells[i-W].Density>.23f || cells[i+W].Density>.23f ||
                   cells[i-1].Density>.23f || cells[i+1].Density>.23f)pixels[i]=0x382b39;
                else if(cells[i-W*3-2].Density>.2f)pixels[i]=Light(Floor[i],-24);
                continue;
            }
            float smooth=p.Smooth/h,water=p.Wet/(p.Flour+.001f),rough=1-smooth;
            float dx=cells[i+2].Density-cells[i-2].Density,dy=cells[i+W*2].Density-cells[i-W*2].Density;
            float light=Math.Clamp((dx*.52f+dy*.8f)/(h+.2f),-1,1);
            int tint=(int)(light*39+Math.Min(h,2)*6+rough*((m-124)*.035+(q-100)*.034)-p.Pull/h*12);
            int c=0;
            if(p.Flour<h*.04f){
                c=p.Salt>p.Oil+p.Wet?0xd9d2be:p.Oil>p.Wet?0xb5743d:0x59828a;
                if(h<.24f&&light>0)c=0xb2caba;
                if(p.Metal>h*.18f)
                {
                    pixels[i]=h<.1f?0x433a4f:q<55?0x5f6171:q<136?0x78818e:
                        m>212?0xd4cfae:0x9ca9ac;
                    continue;
                }
            }else{
                c=water<.04f?0xd8c8a9:water>.72f?0x9e836d:smooth>.55f?0xc6aa84:0xba9774;
                if(h<.19f)c=water<.04f?0xb69c83:0x856358;
                // Speckles stay visible until the flour has been worked in.
                // A well-rested plain dough smooths out without gaining gas.
                if(water<.08f || !formed && water<.5f)
                {
                    if(q<18)tint+=23;
                    else if(q>235)tint-=19;
                }
                else if(formed && h>.42f && p.FreeWater<.28f && p.Flour>.03f)
                {
                    if(b.RestSeconds>=DoughBatch.RestDuration)tint=tint*3/4+6;
                    if(b.Fermentation>0)
                    {
                        int cx=x/27,cy=y/25,r=Noise(cx,cy);
                        int a=x%27-8-r%11,j=y%25-7-(r/11)%10;
                        if(r<Math.Min(190,b.Fermentation*3))
                        {
                            int radius=3+r%4;
                            int dist=a*a+j*j;
                            if(b.Fermentation>110)
                            {
                                int dent=a*a+5*j*j;
                                if(dent<radius*radius*2)tint+=j<=0?-68:34;
                                if(Math.Abs(a)<radius+2 && j==((a+r)&1))tint-=64;
                            }
                            else if(dist<=radius*radius)
                                tint+=dist<(radius-1)*(radius-1)?24:(a+j<0?53:-51);
                        }
                    }
                }
                tint+=(int)(HandLight(x,y)*Math.Min(1,h*2));
                if(p.Crack/h>.25f && p.Second>.09f && p.Nearest-p.Second<.13f && q>25){
                    tint-=(int)((24+(q%17))*Math.Min(1,p.Crack/h));
                }
                if(m>249&&smooth<.7f)c=0xe5d6ad;
                if(smooth>.45f && light>.46f)c=0xddc394;
                float free=p.FreeWater/(h+.001f);
                if(free>.12f){
                    float rim=cells[i+W*2+1].FreeWater-cells[i-W*2-1].FreeWater;
                    // Free liquid collects along the edge. Where the water
                    // overlaps actual flour, retain that powder's own hue.
                    bool pool=free>.53f && water>4.5f;
                    c=pool?0x91b8bc:water>.8f?0xe6d4b7:0xc8b999;
                    tint=(int)(light*23+(m/49)-p.Pull*17+HandLight(x,y));
                    if(pool)
                    {
                        if(rim>.32f)c=0xe4f2e2;
                        else if(rim<-.30f)c=0x648e99;
                    }
                    else
                    {
                        tint+=(int)Math.Clamp(rim*12,-20,26);
                        if(water>2.5f)c=0xcac6ae;
                    }
                    if((x+y*2)%41<3 && q>138)c=pool?0xd7ecdf:0xfff4db;
                }
            }
            if(p.Flour>.01f){
                float f=.88f/p.Flour;
                c=Color((c>>16&255)+(int)(f*p.Red),(c>>8&255)+(int)(f*p.Green),(c&255)+(int)(f*p.Blue));
            }
            if(p.Metal>h*.03f && q<82)c=m<120?0x555667:0x949eaa;
            pixels[i]=Light(c,(int)MathF.Round(tint/15f)*15);
        }
        for(int y=0;y<H;y++)for(int x=0;x<W;x++){
            int c=pixels[y*W+x];
            if(b.Covered && Inside(x,y))
            {
                // The stretched film darkens the food just enough to show the
                // tension folds. Keep its gloss in broad, broken strokes.
                int k=x+2*y;
                c=Color((c>>16&255)*3/4+30,(c>>8&255)*3/4+36,(c&255)*3/4+40);
                if(k==194 || k==225 || k==390 || k==418 || k==514 ||
                    (k>197 && k<221 || k>390 && k<399 || k>503 && k<511) && Noise(x/5,y/2)<220)
                    c=Light(c,k==194 || k==390 || k==514?64:28);
                if(Math.Abs(2*x-y-100)<2 && y<56 || Math.Abs(x-2*y+235)<2 && x>144)
                    c=Light(c,35);
            }
            Pixels[(H-y-1)*W+x]=new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255);
        }
    }
}
#endif
