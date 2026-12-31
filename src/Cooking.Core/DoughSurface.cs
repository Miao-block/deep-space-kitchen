namespace ProbablyStolenCooking.Core;

public sealed partial class DoughBatch
{
    public const int Side=24;
    const int Cells=Side*Side;
    public float[] Depth {get;set;}=new float[Cells];
    public float[] Crack {get;set;}=new float[Cells];
    public float[] Bubble {get;set;}=new float[Cells];
    public float[] Toast {get;set;}=new float[Cells];
    // Rest depths and displacement are transient. Volume is kept in integral µL separately.
    readonly float[] scratch=new float[Cells];
    readonly float[] spring=new float[Cells];
    float retreat;
    void Seed()
    {
        ResetSpring();
        for(int i=0;i<Cells;i++)
        {
            float x=(i%Side-11.5f)/Side,y=(i/Side-11.5f)/Side;
            float radius=HasOilLayers && Shape=="roll"?Math.Max(Math.Abs(x)*.78f,Math.Abs(y)*2.8f):
                Shape=="strip"?Math.Max(Math.Abs(x)*.8f,Math.Abs(y)*4):
                Shape=="rect"?Math.Max(Math.Abs(x),Math.Abs(y)):MathF.Sqrt(x*x+y*y);
            float scale=.26f+(float)Flatness*.0019f;
            Depth[i]=Math.Clamp((scale-radius)*15,0,1)*(1-(float)Flatness*.006f);
            Crack[i]=Depth[i]>0?(float)Damage*.01f:0;
        }
        UpdateBubbles();
    }
    void ResetSpring(){retreat=0;}
    void Deposit(float fraction,bool liquid)
    {
        if(fraction>=1)Seed();
        else for(int i=0;i<Cells;i++)
        {
            float x=(i%Side-11.5f)/Side,y=(i/Side-11.5f)/Side;
            float r=x*x+y*y;
            float mound=Math.Max(0,1-r/(liquid?.16f:.07f));
            Depth[i]=Depth[i]*(1-fraction*.55f)+fraction*mound;
        }
        ResetSpring();
    }
    void UpdateBubbles()
    {
        double level=Math.Min(1,Fermentation*.01+Math.Min(Ratio("acid"),Ratio("soda"))*12);
        for(int i=0;i<Cells;i++)
            Bubble[i]=Depth[i]>.1f && (i*193+i/Side*29)%503<level*45?(float)level:0;
    }
    bool Rebound(float seconds)
    {
        if(retreat<=0)return false;
        float amount=Math.Min(retreat,seconds*2);
        for(int i=0;i<Cells;i++) Depth[i]=Math.Max(0,Depth[i]+spring[i]*amount);
        retreat-=amount;
        return true;
    }

    // Local mass redistribution with bilinear splatting. Rebound restores only part
    // of a stretch; strain and water uptake persist after the hand lifts.
    void Spread(float x,float y,float n)
    {
        x=Math.Clamp(x,0,Side-1.001f);y=Math.Clamp(y,0,Side-1.001f);
        int a=(int)x,b=(int)y,i=b*Side+a;
        float fx=x-a,fy=y-b;
        scratch[i]+=n*(1-fx)*(1-fy);
        scratch[i+1]+=n*fx*(1-fy);
        scratch[i+Side]+=n*(1-fx)*fy;
        scratch[i+Side+1]+=n*fx*fy;
    }
    void Brush(string tool,float x,float y,float dx,float dy)
    {
        Array.Clear(scratch,0,Cells);
        float rr=dx*dx+dy*dy;
        float reach=tool=="cut"?.033f:tool=="heat"?.075f:tool=="roll"?.25f:.18f;
        for(int i=0;i<Cells;i++)
        {
            float h=Depth[i];
            if(h<=0)continue;
            float a=i%Side,b=i/Side,rx=a/(Side-1)-x,ry=b/(Side-1)-y;
            float t=rr==0?0:Math.Clamp((rx*dx+ry*dy)/rr,0,1);
            float ax=rx-t*dx,ay=ry-t*dy;
            float w=Math.Max(0,1-(ax*ax+ay*ay)/(reach*reach));
            if(tool=="heat"){Toast[i]=Math.Min(1,Toast[i]+w*.38f);continue;}
            if(tool=="cut")
            {
                if(w>0) { Crack[i]=1;Spread(a+(dy>=0?-1:1)*Math.Sign(ax*dy-ay*dx),b+Math.Sign(ay*dx-ax*dy),h); }
                else scratch[i]+=h;
                continue;
            }
            Spread(a+ax*w*Side*.45f,b+ay*w*Side*.45f,h);
        }
        if(tool=="heat")return;
        for(int i=0;i<Cells;i++)
        {
            spring[i]=Depth[i]-scratch[i];Depth[i]=scratch[i];
            if(Damage>0&&Depth[i]>.05f&&(i*47)%113<Damage)Crack[i]=Math.Max(Crack[i],(float)Damage*.01f);
        }
        retreat=tool=="cut"?0:Math.Clamp(.12f+(float)(Stress+Gluten-Damage)*.002f,.05f,.52f);
        UpdateBubbles();
    }
    // Once filled, redistribute the sheet around the filling rather than
    // continuing to pull the entire centre out of an already folded skin.
    void Enclose()
    {
        float oldMass=0,total=0;
        for(int i=0;i<Cells;i++)
        {
            oldMass+=Depth[i];
            float x=(i%Side-11.5f)/Side,y=(i/Side-11.5f)/Side;
            float r=MathF.Sqrt(x*x+y*y);
            float a=MathF.Atan2(y,x);
            float depth;
            if(Closure=="fold")
            {
                float px=x/.395f,py=(y-.11f)/.34f;
                float arc=px*px+py*py;
                float rim=.125f+.032f*MathF.Cos(x*69);
                float profile=Math.Min(1-arc,(rim-y)*7);
                depth=profile<=0?0:.32f+.8f*profile+(profile<.25f?.23f:0);
            }
            else if(Closure=="gather")
            {
                float profile=1-r/(.29f+.012f*MathF.Cos(a*10));
                depth=profile<=0?0:.32f+profile*(1.1f+.26f*MathF.Cos(a*10));
            }
            else
            {
                float edge=Math.Max(0,Math.Abs(x)-.245f);
                float profile=1-(edge*edge+y*y)/.0225f;
                depth=profile<=0?0:.28f+.78f*profile+.1f*MathF.Cos(50*x);
            }
            Depth[i]=depth;
            total+=depth;
        }
        float scale=(oldMass>0?oldMass:80)/total;
        for(int i=0;i<Cells;i++)Depth[i]*=scale;
        FillX=.5;FillY=Closure=="fold"?.46:.5;
        ResetSpring();UpdateBubbles();
    }
    static void Mirror(float[] field)
    {for(int j=0;j<Side;j++)Array.Reverse(field,j*Side,Side);}
    // Only the part of the gesture crossing the actual seam does work. The
    // centre is a small pinch zone, so the next stroke may start inside the hole.
    private double SealDistance(float x,float y,float dx,float dy,double length)
    {
        if(length<.01 || Seam>=100)return 0;
        int samples=Math.Max(1,(int)Math.Ceiling(length*Side*2)),hits=0;
        for(int i=0;i<samples;i++)
        {
            double t=(i+.5)/samples;
            double u=x+t*dx-FillX,v=y+t*dy-FillY;
            if(Closure=="gather")
            {
                double r2=u*u+v*v;
                if(r2<=.01 || r2<=.085 && u*dx+v*dy<0)hits++;
            }
            else if(Closure=="fold")
            {
                if(Math.Abs(u)<.39 && Math.Abs(v+.125-u*u*1.67)<.095)hits++;
            }
            else if(Closure=="wrap" && Math.Abs(u)<.37 &&
                Math.Abs(v+(Reversed?-u:u)*.1)<.095)hits++;
        }
        return length*hits/samples;
    }

    // The depth grid is used only after kneading, for tools and wrapping.
    public bool Stroke(string tool,float x,float y,float u,float v,bool first=true)
    {
        if(IsEmpty||Covered||Table.Held||!(x>=0&&y>=0&&u>=0&&v>=0&&x<=1&&y<=1&&u<=1&&v<=1))return false;
        if(tool is not ("flip" or "heat" or "cut" or "seal" or "roll" or "fold" or "wrap" or "gather"))return false;
        if(HandMode)return false;
        if(tool=="flip")
        {
            for(int k=0;k<Powder.Count;k++)Powder[k]=Powder[k] with {X=1-Powder[k].X};
            Mirror(Depth);Mirror(Toast);Mirror(Bubble);Mirror(Crack);
            FillX=1-FillX;Reversed=!Reversed;ResetSpring();return true;
        }
        float dx=u-x,dy=v-y;
        double length=Math.Sqrt(dx*dx+dy*dy);
        double strength=Math.Min(1,length*4);
        if(tool=="heat"){Brush(tool,x,y,dx,dy);return true;}
        if(tool=="cut")
        {
            if(strength<.12||!Formed)return false;
            if(Filling>0)Seam=0;
            else {RemixOil();Shape=Shape=="strip"?"pieces":"strip";Count=Math.Min(MaxCount,Count+1);}
            Brush(tool,x,y,dx,dy);return true;
        }
        if(tool=="seal")
        {
            if(Filling==0||Closure=="")return false;
            double worked=SealDistance(x,y,dx,dy,length);
            if(worked<=0)return false;
            Seam=Limit(Seam+worked*400);
            return true;
        }
        if(!Formed||strength<.04)return false;
        if(tool=="roll")
        {
            if(first && HasOilLayers && Shape=="roll")
            {
                Shape="round";Flatness=68;Seed();
            }
            else if(first)Flatness=Limit(Flatness+25);
            Brush(tool,x,y,dx,dy);
        }
        else
        {
            if(Filling==0)
            {
                if(tool!="wrap" || !CanRollSheet || length<.14 ||
                    Depth[Math.Min(Side-1,(int)(x*Side))+Side*Math.Min(Side-1,(int)(y*Side))]<=.02f)return false;
                FoldedOil=true;
                Shape="roll";Flatness=20;Seed();
                return true;
            }
            if(Closure==tool)return false;
            if(tool=="gather" && (x-FillX)*dx+(y-FillY)*dy>=0)return false;
            Closure=tool;
            Seam=0;
            Flatness=tool=="gather"?0:40;
            Shape=tool=="wrap"?"roll":"round";
            Enclose();
        }
        return true;
    }
}
