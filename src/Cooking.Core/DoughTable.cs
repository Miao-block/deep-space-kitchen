using System;
using System.Collections.Generic;

namespace DoughV2.Model;

// Pieces of material have fixed volume. Contact exchanges fractions of two pieces,
// hence adding dry flour can soak up a puddle locally, but never a distant puddle.
public sealed class Grain
{
    public string PowderId {get; internal set;}="";
    public float X { get; internal set; }
    public float Y { get; internal set; }
    public float Radius { get; internal set; }
    public float Flour => (float)F;
    public float Water => (float)W;
    public float Oil => (float)O;
    public float Salt => (float)S;
    public float Filling { get; internal set; }
    public float Smoothness { get; internal set; }
    public float Cohesion { get; internal set; }
    public float Stress { get; internal set; }
    public float Crack => Flour<=0 ? 0 : (1-Smoothness)*Math.Clamp(1-Water/(.33f*Flour),0,1) + Stress*.25f*Smoothness;
    internal double F,W,O,S,Mass;
    internal float PullX,PullY,Touch;
    internal int Group;
    internal void Shift(float x,float y)
    {
        x+=X-.5f;y+=Y-.5f;
        float radius=.5f-Radius,d2=x*x+y*y;
        float scale=d2>radius*radius?radius/MathF.Sqrt(d2):1;
        X=.5f+x*scale;Y=.5f+y*scale;
    }
    internal void Hydrate()
    {
        float bound=Math.Min(Flour,Water/.35f);
        float excess=Math.Max(0,Water-.35f*Flour);
        Cohesion=bound<=0?0:Math.Clamp(bound/(Flour+excess*5+Oil*.8f+Salt*.3f),0,1);
        Smoothness=Math.Min(Smoothness,Cohesion);
    }
}

public sealed partial class DoughTable
{
    private readonly List<Grain> grains=new();
    public IReadOnlyList<Grain> Grains=>grains;
    public float Flour { get; private set; }
    public float Water { get; private set; }
    public float Oil { get; private set; }
    public float Salt { get; private set; }
    public float Filling { get; private set; }
    public float Cohesion { get; private set; }
    public float Smoothness { get; private set; }
    public float CenterX { get; private set; }=.5f;
    public float CenterY { get; private set; }=.5f;
    public float Stress { get; private set; }
    public float Crack { get; private set; }
    public bool Held { get; private set; }
    public string Description=>grains.Count==0?"空案面":Flour<=0?"等待加粉":Water<=0?"干粉":
        Water>Flour*.56f?"水多，添粉收拢":Water<Flour*.2f?"干粉偏多，少量补水":
        Cohesion<.16f?"干湿分离，推水入粉":Cohesion<.55f?"面絮，往回收拢":
        Smoothness<.52f?"粗面团，推开再折回":Stress>.4f?"拉伸中，松手回弹":"光滑面团";

    private const float Step=.009f;
    private float lastX,lastY,prevX,prevY,headingX,headingY,fold;
    private float[] cx=Array.Empty<float>(),cy=Array.Empty<float>(),weight=Array.Empty<float>(),grip=Array.Empty<float>();
    private int serial;
    private double remainder;

    public void Clear()
    {
        grains.Clear();Held=false;serial=0;
        Flour=Water=Oil=Salt=Filling=Stress=Crack=Smoothness=Cohesion=0;
        CenterX=CenterY=.5f;
    }
    private static bool Valid(float x,float y)=>x>=0&&x<=1&&y>=0&&y<=1;

    public void Add(string kind,float ml,float x,float y,string powderId="")
    {
        if(!Valid(x,y)||!(ml>0&&ml<=3000)||Held)return;
        switch(kind)
        {
            case "flour":Flour+=ml;break;
            case "water":Water+=ml;break;
            case "salt":Salt+=ml;break;
            case "oil":Oil+=ml;break;
            case "filling":Filling+=ml;break;
            default:return;
        }
        int n=Math.Clamp((int)Math.Ceiling(ml/2),1,64);
        float spread=Math.Min(.32f,MathF.Sqrt(ml)*.014f)*(kind=="filling"?.56f:1);
        double size=(double)ml/n;
        for(int i=0;i<n;i++)
        {
            float angle=2.399963f*(i+serial);
            float r=spread*MathF.Sqrt(i/(float)n);
            var p=new Grain{X=x,Y=y,PowderId=powderId,Mass=size,Radius=Math.Clamp(.018f*MathF.Sqrt((float)size),.012f,.047f)};
            p.Shift(r*MathF.Cos(angle),r*MathF.Sin(angle));
            if(kind=="flour")p.F=size;
            if(kind=="water")p.W=size;
            if(kind=="oil")p.O=size;
            if(kind=="salt")p.S=size;
            if(kind=="filling")p.Filling=(float)size;
            grains.Add(p);
        }
        serial+=n;
        Compact();
        if(grains.Count>weight.Length)
        {
            int cap=grains.Count*2;
            cx=new float[cap];cy=new float[cap];weight=new float[cap];grip=new float[cap];
        }
        Measure();
    }
    // Equal arc-length samples, independent of the number of mouse events.
    public bool Begin(float x,float y)
    {
        if(Held||!Valid(x,y)||grains.Count==0)return false;
        lastX=prevX=x;lastY=prevY=y;
        remainder=headingX=headingY=fold=0;
        Contact=false;Held=true;
        return true;
    }
    public void Move(float x,float y)
    {
        if(!Held||!Valid(x,y))return;
        double dx=(double)x-prevX,dy=(double)y-prevY,d=Math.Sqrt(dx*dx+dy*dy);
        if(d<1e-7f)return;
        double ux=dx/d,uy=dy/d,at=Step-remainder;
        while(at<=d+1e-10)
        {
            Sweep((float)(prevX+at*ux),(float)(prevY+at*uy),Step);
            at+=Step;
        }
        remainder=Math.Clamp(d+Step-at,0,Step);
        prevX=x;prevY=y;
        Measure();
    }
    public void End()
    {
        if(!Held)return;
        if(remainder>1e-6f)Sweep(prevX,prevY,(float)remainder);
        Held=false;Measure();
    }
    public void Tick(float seconds)
    {
        if(Held||!(seconds>0&&seconds<float.PositiveInfinity))return;
        float factor=1-MathF.Exp(-seconds*5);
        float fillDx=0,fillDy=0,mass=0;
        foreach(var g in grains)
        {
            if(g.Filling>0)continue;
            float oldX=g.X,oldY=g.Y;
            g.Shift(-g.PullX*factor,-g.PullY*factor);
            if(Filling>0)
            {
                fillDx+=(g.X-oldX)*(float)g.Mass;fillDy+=(g.Y-oldY)*(float)g.Mass;
                mass+=(float)g.Mass;
            }
            g.PullX*=1-factor;g.PullY*=1-factor;g.Stress*=1-factor;
        }
        if(mass>0)CarryFilling(fillDx/mass,fillDy/mass);
        Measure();
    }
    private void CarryFilling(float x,float y)
    {
        foreach(var g in grains)if(g.Filling>0)g.Shift(x,y);
    }
    private void Measure()
    {
        double sx=0,sy=0,m=0,s=0,c=0,r=0;
        Stress=0;
        foreach(var g in grains)
        {
            if(g.Filling>0)continue;
            m+=g.Mass;sx+=g.X*g.Mass;sy+=g.Y*g.Mass;
            s+=g.Smoothness*g.F;c+=g.Cohesion*g.F;r+=g.Crack*g.F;
            Stress=Math.Max(Stress,g.Stress);
        }
        if(m>0){CenterX=(float)(sx/m);CenterY=(float)(sy/m);}
        double basis=Math.Max(.00001,Flour);
        Cohesion=(float)(c/basis);Smoothness=(float)(s/basis);Crack=(float)(r/basis);
    }
    private static void Exchange(ref double a,ref double b,double wa,double wb)
    {
        double net=a*wa-b*wb;
        a-=net;b+=net;
    }
    private int Root(int i)
    {
        while(grains[i].Group!=i)
        {
            grains[i].Group=grains[grains[i].Group].Group;
            i=grains[i].Group;
        }
        return i;
    }
    private void Sweep(float x,float y,float travel)
    {
        // Snap below a hundredth of one screen pixel to remove sub-ULP drift
        // between a single long segment and many collinear mouse samples.
        x=MathF.Round(x*100000)/100000;y=MathF.Round(y*100000)/100000;
        float dx=x-lastX,dy=y-lastY,len=MathF.Sqrt(dx*dx+dy*dy);
        lastX=x;lastY=y;
        if(len<.000001f)return;
        float nx=dx/len,ny=dy/len;
        fold=Math.Max(0,fold-travel*3.5f);
        if(nx*headingX+ny*headingY<-.3f)fold=1;
        headingX=nx;headingY=ny;
        float dt=travel/Step,fillDx=0,fillDy=0,mass=0;
        for(int i=0;i<grains.Count;i++)
        {
            var g=grains[i];
            g.Group=i;cx[i]=cy[i]=weight[i]=grip[i]=0;
            float u=g.X-x,v=g.Y-y;
            g.Touch=Math.Max(0,1-(u*u+v*v)/.017f);
            if(g.Touch>0 && g.Filling==0)Contact=true;
        }
        // Adjacent wet crumbs stick locally. The palm exchanges moisture only
        // in the swept patch. Salt and oil travel with it, filling stays distinct.
        for(int i=0;i<grains.Count;i++)
        {
            var a=grains[i];if(a.Filling>0)continue;
            for(int j=0;j<i;j++)
            {
                var b=grains[j];if(b.Filling>0)continue;
                float u=b.X-a.X,v=b.Y-a.Y,d2=u*u+v*v;
                float contact=a.Radius+b.Radius;
                if(d2>contact*contact*3.24f)continue;
                if(Math.Min(a.Cohesion,b.Cohesion)>.14f)
                {
                    int k=Root(i),l=Root(j);
                    if(k!=l)grains[k].Group=l;
                }
                float touch=Math.Max(a.Touch,b.Touch);
                if(touch<=0)continue;
                float d=MathF.Sqrt(d2);
                float cross=Math.Max(0,1-d/(1.45f*contact))*touch*dt;
                if(cross>0&&(a.W+b.W>0||a.O+b.O>0))
                {
                    double rate=.48*cross/(a.Mass+b.Mass),wa=rate*b.Mass,wb=rate*a.Mass;
                    Exchange(ref a.F,ref b.F,wa,wb);Exchange(ref a.W,ref b.W,wa,wb);
                    Exchange(ref a.S,ref b.S,wa,wb);Exchange(ref a.O,ref b.O,wa,wb);
                }
                if(d<.78f*contact)
                {
                    float q=(.78f*contact-d)*.21f*touch*dt;
                    if(d<1e-6f){u=1;v=0;d=1;}
                    a.Shift(-u*q/d,-v*q/d);b.Shift(u*q/d,v*q/d);
                }
            }
        }
        for(int i=0;i<grains.Count;i++)
        {
            var g=grains[i];if(g.Filling>0)continue;
            g.Hydrate();
            int k=Root(i);
            float w=(float)g.Mass;
            cx[k]+=g.X*w;cy[k]+=g.Y*w;weight[k]+=w;
            grip[k]=Math.Max(grip[k],g.Touch);
        }
        for(int i=0;i<grains.Count;i++)
        {
            var g=grains[i];if(g.Filling>0)continue;
            int k=g.Group;
            if(Filling>0)mass+=(float)g.Mass;
            if(grip[k]<=0)continue;
            float oldX=g.X,oldY=g.Y;
            float u=cx[k]/weight[k]-g.X,v=cy[k]/weight[k]-g.Y;
            float sticky=g.Cohesion*grip[k];
            float compression=travel*sticky*(.60f+fold*3.75f);
            float fluid=(float)(g.W/g.Mass);
            float follow=g.Touch*(.74f+.12f*g.Cohesion+.56f*fluid);
            float entrain=.068f*dt*g.Touch*fluid;
            // A pushed sheet lags behind the hand. On reversal the loose edge
            // is folded toward the same clump, including when the grip began inside.
            float offset=(u*nx+v*ny)*.35f;
            g.Shift((x-g.X)*entrain+dx*(follow+sticky*.065f)+(u-offset*nx)*compression,
                    (y-g.Y)*entrain+dy*(follow+sticky*.065f)+(v-offset*ny)*compression);
            float work=travel*(g.Touch+.12f*grip[k])*g.Cohesion;
            if(Filling>0)
            {
                fillDx+=(g.X-oldX)*(float)g.Mass;fillDy+=(g.Y-oldY)*(float)g.Mass;
            }
            g.Smoothness+=(g.Cohesion-g.Smoothness)*(1-MathF.Exp(-work*(2+fold*4)));
            float elasticity=sticky*(.13f+.23f*g.Smoothness);
            float retain=MathF.Exp(-travel*(2+fold*8));
            g.PullX=g.PullX*retain+dx*g.Touch*elasticity;
            g.PullY=g.PullY*retain+dy*g.Touch*elasticity;
            g.Stress=Math.Clamp(MathF.Sqrt(g.PullX*g.PullX+g.PullY*g.PullY)*18,0,1);
        }
        if(mass>0)CarryFilling(fillDx/mass,fillDy/mass);
    }
}
