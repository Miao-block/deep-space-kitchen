using System;
using System.Collections.Generic;
namespace DoughV2.Model;

// Volume, price and food effects belong to DoughBatch. This is a visual and
// mechanical snapshot only. Never convert these floating point values to items.
public sealed class HandState
{
    public float[] Points {get;set;}=Array.Empty<float>();
    public string[] Pigments {get;set;}=Array.Empty<string>();
    public int Serial {get;set;}
}

public sealed partial class DoughTable
{
    internal bool Contact {get;private set;}
    private const int MaxParticles=174, Stride=12;
    private void Compact()
    {
        // Merge neighbouring parcels of the same phase on very full boards.
        // The filling is never blended into the dough.
        while(grains.Count>MaxParticles)
        {
            int i=serial%grains.Count,j=-1;
            float closest=float.MaxValue;
            for(int tries=0;tries<2 && j<0;tries++)
            {
                i=(i+tries)%grains.Count;
                var g=grains[i];
                for(int k=0;k<grains.Count;k++)
                {
                    var h=grains[k];
                    if(i==k||(g.Filling>0)!=(h.Filling>0))continue;
                    float x=g.X-h.X,y=g.Y-h.Y;
                    float d=x*x+y*y+(g.PowderId==h.PowderId?0:.12f);
                    if(d<closest){j=k;closest=d;}
                }
            }
            var a=grains[i];var b=grains[j];
            float t=(float)(b.Mass/(a.Mass+b.Mass));
            float Avg(float l,float r)=>l+(r-l)*t;
            a.X=Avg(a.X,b.X);a.Y=Avg(a.Y,b.Y);
            a.F+=b.F;a.W+=b.W;a.O+=b.O;a.S+=b.S;a.Filling+=b.Filling;
            a.Mass+=b.Mass;
            a.Smoothness=Avg(a.Smoothness,b.Smoothness);
            a.PullX=Avg(a.PullX,b.PullX);a.PullY=Avg(a.PullY,b.PullY);
            a.Stress=Avg(a.Stress,b.Stress);
            if(t>.5f)a.PowderId=b.PowderId;
            a.Radius=Math.Clamp(.018f*MathF.Sqrt((float)a.Mass),.012f,.047f);
            a.Shift(0,0);a.Hydrate();grains.RemoveAt(j);
        }
    }
    internal HandState Capture()
    {
        var ids=new List<string>();
        var p=new float[grains.Count*Stride];int i=0;
        foreach(var g in grains)
        {
            int id=ids.IndexOf(g.PowderId);
            if(id<0){id=ids.Count;ids.Add(g.PowderId);}
            p[i++]=g.X;p[i++]=g.Y;p[i++]=g.Flour;p[i++]=g.Water;p[i++]=g.Oil;p[i++]=g.Salt;
            p[i++]=g.Filling;p[i++]=g.Smoothness;p[i++]=g.PullX;p[i++]=g.PullY;p[i++]=g.Stress;p[i++]=id;
        }
        return new HandState{Points=p,Pigments=ids.ToArray(),Serial=serial};
    }
    internal void Restore(HandState? state)
    {
        Clear();
        if(state==null)return;
        var p=state.Points;
        if(p==null||p.Length>MaxParticles*Stride||p.Length%Stride!=0||state.Serial<0||state.Serial>100000000)
            throw new InvalidOperationException("面团形态记录失效");
        serial=state.Serial;
        for(int i=0;i<p.Length;i+=Stride)
        {
            for(int k=0;k<Stride;k++)
                if(!(p[i+k]>=((k==8||k==9)?-1:0)&&p[i+k]<=3001))throw new InvalidOperationException("面团坐标失效");
            var g=new Grain{X=p[i],Y=p[i+1],F=p[i+2],W=p[i+3],O=p[i+4],S=p[i+5],Filling=p[i+6],
                Smoothness=p[i+7],PullX=p[i+8],PullY=p[i+9],Stress=p[i+10],PowderId=state.Pigments[(int)p[i+11]]};
            g.Mass=g.F+g.W+g.O+g.S+g.Filling;
            if(g.Mass<=0||!Valid(g.X,g.Y))throw new InvalidOperationException("面团物料失效");
            g.Radius=Math.Clamp(.018f*MathF.Sqrt((float)g.Mass),.012f,.047f);
            g.Hydrate();grains.Add(g);
            Flour+=g.Flour;Water+=g.Water;Oil+=g.Oil;Salt+=g.Salt;Filling+=g.Filling;
        }
        if(weight.Length<grains.Count)
        {
            int n=grains.Count*2;
            cx=new float[n];cy=new float[n];weight=new float[n];grip=new float[n];
        }
        Measure();
    }
    // Standard flour at 35% hydration: full cohesion contributes 29.75
    // quality; smoothness contributes another 26.5, capped by full gluten.
    // Lower grades leave a fraction of water unbound, higher grades fold more.
    internal void Motor(double target)
    {
        double bound=Math.Min(1,(target-30)/29.75);
        double smooth=Math.Clamp(Math.Max((target-59.75)/26.5,(target-79.75)/5.25),0,1);
        double total=Flour+Water+Oil+Salt;
        double free=Water*(1-bound);
        for(int i=0;i<grains.Count;i++)
        {
            var g=grains[i];
            float a=i*2.399963f,r=.22f*MathF.Sqrt(i/(float)grains.Count);
            g.X=.5f+r*MathF.Cos(a);g.Y=.5f+r*MathF.Sin(a);
            g.Stress=g.PullX=g.PullY=0;
            double f=g.Mass/total;
            g.F=f*Flour;g.W=f*(Water-free);g.O=f*Oil;g.S=f*Salt;
            g.Mass=g.F+g.W+g.S+g.O;
            g.Radius=Math.Clamp(.018f*MathF.Sqrt((float)g.Mass),.012f,.047f);
            g.Hydrate();
            g.Smoothness=Math.Min(g.Cohesion,Math.Max(g.Smoothness,(float)smooth*g.Cohesion));
        }
        if(free>0){Water-=(float)free;Add("water",(float)free,.5f,.5f);}
        else Measure();
    }
    internal void FromShape(float[] depth,int side,float structure)
    {
        float sum=0;foreach(float h in depth)sum+=h;
        double total=Flour+Water+Oil+Salt;
        if(sum<=0||total<=0)return;
        int i=0,k=0;float walked=depth[0];
        foreach(var g in grains)
        {
            float mark=sum*(i+++.5f)/grains.Count;
            while(k+1<depth.Length&&walked<mark)walked+=depth[++k];
            g.X=(k%side+.5f)/side;g.Y=(k/side+.5f)/side;g.Shift(0,0);
            g.F=g.Mass*Flour/total;g.W=g.Mass*Water/total;
            g.O=g.Mass*Oil/total;g.S=g.Mass*Salt/total;
            g.Hydrate();
            g.Smoothness=Math.Clamp((structure-20*g.Cohesion)/85,0,g.Cohesion);
        }
        Measure();
    }
}
