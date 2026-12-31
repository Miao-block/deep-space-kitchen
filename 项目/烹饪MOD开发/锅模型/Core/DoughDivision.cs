namespace ProbablyStolenCooking.Core;

public sealed partial class DoughBatch
{
    static Dictionary<string,decimal> DivideAmounts(Dictionary<string,decimal> src,decimal ratio)
    {
        var result=new Dictionary<string,decimal>();
        foreach(var key in src.Keys.ToArray())
        {
            var amount=src[key]*ratio;
            result[key]=amount;
            src[key]-=amount;
        }
        return result;
    }
    // Largest remainder with deterministic ties. No fractional µL can leak into liquid transfers.
    static Dictionary<string,decimal> DivideVolume(Dictionary<string,decimal> src,long take,long total)
    {
        var result=new Dictionary<string,decimal>();
        long left=take;
        foreach(var pair in src)
        {
            long whole=(long)(pair.Value*take/total);
            result[pair.Key]=whole;
            left-=whole;
        }
        foreach(string key in src.Keys.OrderByDescending(k=>src[k]*take%total).ThenBy(k=>k,StringComparer.Ordinal))
        {
            if(left<=0)break;
            result[key]++;
            left--;
        }
        foreach(var pair in result)src[pair.Key]-=pair.Value;
        return result;
    }
    void Recount()
    {
        long Amount(string key)=>Materials.TryGetValue(key,out decimal n)?(long)n:0;
        Flour=Amount("flour")+Amount("glue")+Amount("starch");
        Oil=Amount("oil");Water=Amount("water");Filling=Amount("filling");
        Count=Math.Min(Count,MaxCount);
    }
    DoughBatch? Divide(long take,int pieces,int keep)
    {
        if(take<=0||take>=Volume||Covered||Table.Held)return null;
        LeaveHand();
        decimal ratio=(decimal)take/Volume;
        var other=new DoughBatch
        {
            Powder=new(Powder),Origin=Origin.Map(v=>v*ratio),History=History.ToArray(),FillingMaturity=FillingMaturity,FillingChar=FillingChar,PriorChar=PriorChar,
            Shaped=true,Capacity=Capacity,Count=pieces,Volume=take,Shape=Shape,Closure=Closure,
            FillX=FillX,FillY=FillY,Reversed=Reversed,Seam=Seam,Temperature=Temperature,
            Hydration=Hydration,Gluten=Gluten,Stress=Stress,Damage=Damage,Relaxed=Relaxed,
            Fermentation=Fermentation,Uniformity=Uniformity,Flatness=Flatness,FillQuality=FillQuality,
            RestSeconds=RestSeconds,Automatic=Automatic,
            Depth=(float[])Depth.Clone(),Toast=(float[])Toast.Clone(),Crack=(float[])Crack.Clone(),Bubble=(float[])Bubble.Clone(),
            Ingredients=DivideVolume(Ingredients,take,Volume),Materials=DivideVolume(Materials,take,Volume),
            Tastes=DivideAmounts(Tastes,ratio),Tags=DivideAmounts(Tags,ratio),Effects=DivideAmounts(Effects,ratio),
            Cost=Cost*ratio,Calories=decimal.Floor(Calories*ratio)
        };
        other.Sources=Sources?.Select(s=>s.With(s.Amount*ratio)).ToArray();
        Sources=Sources?.Select(s=>s.With(s.Amount-s.Amount*ratio)).ToArray();
        Origin=Origin.Map(v=>v-v*ratio);
        Count=keep;Volume-=take;Cost-=other.Cost;Calories-=other.Calories;
        Recount();other.Recount();
        // The two oil subsets must fit their own integer-µL allocation.
        other.SheetOil=Math.Clamp((long)(SheetOil*ratio),Math.Max(0,SheetOil-Oil),other.Oil);
        SheetOil-=other.SheetOil;
        other.FoldedOil=FoldedOil;
        CheckLayerShare();other.CheckLayerShare();
        return other;
    }
    public DoughBatch? Split(int n)=>n>0&&n<Count?Divide(Volume/Count*n+Math.Min(n,Volume%Count),n,Count-n):null;
    public DoughBatch? Tear(float ratio)=>ratio>0&&ratio<1&&Volume>=2?
        Divide(Math.Clamp((long)Math.Round(Volume*(double)ratio),1,Volume-1),1,Math.Max(1,Count-1)):null;
    // A stroke must span the actual dough, not just trace a mark within the sheet.
    public DoughBatch? Cut(float x,float y,float u,float v)
    {
        if(!Formed||Covered||Filling>0||Count!=1||Volume<2||
            !(x>=0&&y>=0&&u>=0&&v>=0&&x<=1&&y<=1&&u<=1&&v<=1))return null;
        double dx=u-x,dy=v-y,length=Math.Sqrt(dx*dx+dy*dy);
        if(length<.04)return null;
        bool left(int i)=>dx*((i/Side+.5)/Side-y)-dy*((i%Side+.5)/Side-x)>0;
        double all=0,a=0;
        bool hit=false;
        for(int i=0;i<Cells;i++)
        {
            all+=Depth[i];if(left(i))a+=Depth[i];
            if(Depth[i]<.02f)continue;
            double bx=(i%Side+.5)/Side-x,by=(i/Side+.5)/Side-y;
            if(Math.Abs(dx*by-dy*bx)>length*.72/Side)continue;
            double t=(dx*bx+dy*by)/length;
            if(t<-.032||t>length+.032)return null;
            hit=true;
        }
        if(!hit||all<=0||a<all*.01||a>all*.99)return null;
        bool pick=a<=all*.5;
        long take=(long)Math.Round(Volume*(pick?a:all-a)/all);
        var other=Divide(take,1,1);
        if(other==null)return null;
        for(int i=0;i<Cells;i++)
        {
            var clear=left(i)==pick?this:other;
            clear.Depth[i]=clear.Crack[i]=clear.Bubble[i]=clear.Toast[i]=0;
        }
        RemixOil();other.RemixOil();Shape=other.Shape="pieces";
        ResetSpring();other.ResetSpring();
        return other;
    }
    // Plain dough may be kneaded back into one ball. Filled batches cannot
    // fall back to that path: it would silently open every sealed piece.
    internal bool ExceedsFilledLimit(DoughBatch other) =>
        !IsEmpty && !other.IsEmpty && (Filling>0 || other.Filling>0) && Count>MaxPieces-other.Count;

    public bool Merge(DoughBatch other)
    {
        if(other==null||ReferenceEquals(other,this)||other.IsEmpty||Covered||other.Covered||other.Volume>Capacity-Volume)
            return false;
        if(ExceedsFilledLimit(other)||Table.Held||other.Table.Held)return false;
        bool mixedByHand=HandMode&&!IsEmpty&&Filling+other.Filling==0&&Count==1&&other.Count==1;
        var incoming=IsEmpty?other.HandSurface:null;
        bool receivingEmpty=IsEmpty,wasShaped=other.Shaped;
        LeaveHand();other.LeaveHand();
        if(receivingEmpty)Shaped=wasShaped;
        double w=other.Volume/(double)(Volume+other.Volume);
        double Avg(double a,double b)=>a+(b-a)*w;
        Temperature=Avg(Temperature,other.Temperature);
        Hydration=Avg(Hydration,other.Hydration);Gluten=Avg(Gluten,other.Gluten);
        Stress=Avg(Stress,other.Stress);Damage=Avg(Damage,other.Damage);
        Fermentation=Avg(Fermentation,other.Fermentation);Uniformity=Avg(Uniformity,other.Uniformity);
        Relaxed=Avg(Relaxed,other.Relaxed);Flatness=Avg(Flatness,other.Flatness);
        PriorChar=Avg(PriorChar,other.PriorChar);
        Origin.Merge(other.Origin);
        Sources=DoughSource.Combine((Sources??Array.Empty<DoughSource>()).Concat(other.Sources??Array.Empty<DoughSource>()));
        other.Sources=null;
        History=History.Concat(other.History).Distinct().ToArray();
        other.Origin=new();other.History=Array.Empty<string>();
        if(Filling+other.Filling>0)
        {
            FillingMaturity=(FillingMaturity*Filling+other.FillingMaturity*other.Filling)/(Filling+other.Filling);
            FillingChar=(FillingChar*Filling+other.FillingChar*other.Filling)/(Filling+other.Filling);
            FillQuality=(FillQuality*Filling+other.FillQuality*other.Filling)/(Filling+other.Filling);
        }
        Automatic=Automatic||other.Automatic;
        bool same=Shape==other.Shape&&Closure==other.Closure&&Count+other.Count<=MaxPieces;
        if(receivingEmpty){SheetOil=other.SheetOil;FoldedOil=other.FoldedOil;}
        else if(same && FoldedOil==other.FoldedOil && SheetOil>0 && other.SheetOil>0)
            SheetOil+=other.SheetOil;
        else RemixOil();
        other.RemixOil();
        Count=IsEmpty?other.Count:same?Count+other.Count:1;
        if(IsEmpty){Shape=other.Shape;Closure=other.Closure;FillX=other.FillX;FillY=other.FillY;Reversed=other.Reversed;RestSeconds=other.RestSeconds;}
        else if(!same){Shape="ball";Closure="";}
        Seam=Closure==""?0:Avg(Seam,other.Seam);
        for(int i=0;i<Cells;i++)
        {
            Depth[i]=(float)Avg(Depth[i],other.Depth[i]);
            Toast[i]=(float)Avg(Toast[i],other.Toast[i]);
            Crack[i]=(float)Avg(Crack[i],other.Crack[i]);
            Bubble[i]=(float)Avg(Bubble[i],other.Bubble[i]);
        }
        foreach(var layer in other.Powder)AddLayer(layer);
        other.Powder.Clear();
        Combine(Materials,other.Materials);Combine(Ingredients,other.Ingredients);
        Combine(Tags,other.Tags);Combine(Tastes,other.Tastes);Combine(Effects,other.Effects);
        Cost+=other.Cost;Calories+=other.Calories;Volume+=other.Volume;
        ResetSpring();Recount();
        other.Volume=0;other.Cost=0;other.Calories=0;
        other.Materials.Clear();other.Ingredients.Clear();other.Tags.Clear();other.Tastes.Clear();other.Effects.Clear();
        other.Recount();
        if(incoming!=null)HandSurface=incoming;
        else if(receivingEmpty)ResumeHand();
        else if(mixedByHand){Count=1;ReturnHand();}
        return true;
    }
}
