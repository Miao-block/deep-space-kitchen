using System;
using DoughV2.Model;
namespace ProbablyStolenCooking.Core;

public sealed partial class DoughBatch
{
    public readonly DoughTable Table=new();
    private HandState? checkpoint;
    // Distinguish deliberately shaped balls from an older unstaged batch.
    public bool Shaped {get;set;}
    public bool ShouldSerializeTable()=>false;
    public bool ShouldSerializeHandMode()=>false;
    public bool HandMode=>IsEmpty||Table.Grains.Count!=0;
    // Mid-gesture saves retain the last committed state, just like cancelling.
    public HandState? HandSurface
    {
        get=>checkpoint??(Table.Grains.Count==0?null:Table.Capture());
        set{checkpoint=null;Table.Restore(value);}
    }
    private void DepositHand(string role,float ml,float x,float y,string id)
    {
        string kind=role switch{"flour" or "starch" or "glue"=>"flour","water" or "oil" or "filling"=>role,_=>"salt"};
        Table.Add(kind,ml,x,y,id);
        if(kind=="filling"){FillX=x;FillY=y;}
    }
    public bool BeginHand(float x,float y)
    {
        if(Covered||IsEmpty||!HandMode||Table.Held||Count!=1)return false;
        checkpoint=Table.Capture();
        if(Table.Begin(x,y))return true;
        checkpoint=null;
        return false;
    }
    public void MoveHand(float x,float y)=>Table.Move(x,y);
    public bool EndHand(bool cancel=false)
    {
        if(checkpoint==null)return false;
        var before=checkpoint;
        checkpoint=null;
        Table.End();
        if(cancel||!Table.Contact){Table.Restore(before);return false;}
        // A shape is not undone by opening the work surface or by a cancelled
        // drag. An actual new knead works only the skin, leaving the filling intact.
        RemixOil();
        Shape="ball";Flatness=0;Closure="";Seam=0;Shaped=false;
        if(Filling>0)LocateFilling();
        ReadKneading();
        ProjectHand();
        return true;
    }
    private void ReadKneading(bool motor=false)
    {
        if(Flour>0&&Water>0)
        {
            // Local water binding drives development. The same movement cannot
            // earn additional development by arriving as more pointer samples.
            double cohesion=Table.Cohesion;
            double smooth=Table.Smoothness;
            Hydration=Limit(Math.Max(Hydration,100*cohesion));
            Uniformity=Limit(Math.Max(Uniformity,65*cohesion+35*smooth));
            Gluten=Math.Min(100-Damage,Limit(Math.Max(Gluten, (20*cohesion+85*smooth)*Strength)));
            Stress=Limit(18*Table.Stress);
            if(!motor&&smooth>.85f&&Gluten>=95)Automatic=false;
        }
    }
    private bool TickHand(float seconds)
    {
        if(!HandMode||Table.Held||Table.Stress<.001f)return false;
        Table.Tick(seconds);
        if(Filling>0)LocateFilling();
        Stress=Math.Min(Stress,18*Table.Stress);
        ProjectHand();
        return true;
    }
    private void ProjectHand()
    {
        Array.Clear(Depth,0,Cells);
        foreach(var g in Table.Grains)
        {
            if(g.Filling>0)continue;
            float px=g.X*Side-.5f,py=g.Y*Side-.5f;
            float width=Math.Clamp(g.Radius*Side*2.7f,1.45f,3.2f);
            for(int y=Math.Max(0,(int)(py-width));y<=Math.Min(Side-1,py+width);y++)
            for(int x=Math.Max(0,(int)(px-width));x<=Math.Min(Side-1,px+width);x++)
            {
                float dx=x-px,dy=y-py;
                float h=Math.Max(0,1-(dx*dx+dy*dy)/(width*width));
                int i=y*Side+x;
                Depth[i]=Math.Min(1.4f,Depth[i]+h*.46f);
            }
        }
        ResetSpring();UpdateBubbles();
    }
    private void LeaveHand()
    {
        Shaped=true;
        if(Table.Grains.Count==0)return;
        Table.Clear();checkpoint=null;
    }
    public bool ShapeHand()
    {
        if(!HandMode||Table.Held||!Formed||Covered)return false;
        if(!Shaped)ProjectHand();
        LeaveHand();return true;
    }
    public bool ReturnHand()
    {
        if(HandMode||Covered||Count!=1||IsEmpty||Table.Held)return false;
        string id=Powder.Count>0?Powder[0].Name:"flour";
        foreach(var pair in Materials)
            if(pair.Value>0&&pair.Key!="filling")DepositHand(pair.Key,(float)pair.Value/1000,.5f,.5f,id);
        // Invert EndHand's gain curve. Reopening a shaped piece must not
        // repeatedly credit the same base hydration as new kneading work.
        Table.FromShape(Depth,Side,(float)(Gluten/Strength));
        if(Filling>0)DepositHand("filling",Filling/1000f,(float)FillX,(float)FillY,"filling");
        return Table.Grains.Count>0;
    }
    private void LocateFilling()
    {
        double x=0,y=0,weight=0;
        foreach(var g in Table.Grains)
        {
            weight+=g.Filling;x+=g.Filling*g.X;y+=g.Filling*g.Y;
        }
        if(weight>0){FillX=x/weight;FillY=y/weight;}
    }
    public bool ResumeHand()
    {
        if(HandMode)return true;
        if(Shaped||Shape!="ball"||Closure!=""||Flatness>0||Filling>0)return false;
        return ReturnHand();
    }
    public bool Form(string shape,int count,bool auto)
    {
        if(Table.Held||Covered||!Formed||count<1||count>MaxCount)return false;
        if(Filling==0)return Preset(shape,count);
        if(!auto || shape is not ("fold" or "gather" or "wrap"))return false;
        if(!HandMode&&Closure==shape&&Count==count&&Seam>=99.999)return true;
        LeaveHand();
        Shape=shape=="wrap"?"roll":"round";
        Flatness=shape=="gather"?0:40;
        Closure=shape;Count=count;Seam=100;
        Enclose();return true;
    }
}
