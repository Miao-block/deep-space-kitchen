namespace ProbablyStolenCooking.Core;

// A source is one physical input. Equal amounts do not imply equal identities.
// Coalesce the same label set on each side so repeated cutting is bounded.
public sealed class DoughSource
{
    public string[] Tags {get;set;}=Array.Empty<string>();
    public string? Ingredient {get;set;}
    public bool ShouldSerializeIngredient()=>!string.IsNullOrEmpty(Ingredient);
    public decimal Amount {get;set;}
    public bool Filling {get;set;}
    internal string Key=> (Filling?"f":"s")+Ingredient?.Length+":"+Ingredient+"|"+string.Concat(Tags.Select(t=>t.Length+":"+t));
    internal DoughSource With(decimal n,bool? filling=null)=>new(){Ingredient=Ingredient,Amount=n,Filling=filling??Filling,Tags=Tags.ToArray()};
    internal static DoughSource[]? Combine(IEnumerable<DoughSource> src)
    {
        var groups=src.Where(s=>s.Amount>0&&s.Tags.Length>0).GroupBy(s=>s.Key,StringComparer.Ordinal)
            .OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>g.First().With(g.Sum(s=>s.Amount))).ToArray();
        return groups.Length==0?null:groups;
    }
    internal static IEnumerable<DoughSource> Read(CookedIngredientState part)
    {
        if(part.Dough is {RecipeAmount:>0,RecipeSources:{Length:>0} sources} h)
            return sources.Select(s=>s.With(s.Amount*part.Amount/h.RecipeAmount));
        return new[]{new DoughSource {Ingredient=part.Name,Amount=part.Amount,Tags=part.IdentityTags?.ToArray()??Array.Empty<string>()}};
    }
}

// All material accounts are extensive. Geometry, strain and quality describe one representative piece.
public sealed partial class DoughBatch
{
    public const int RestDuration=180;
    public const int MaxPieces=99;
    public long Capacity {get;set;}=3000000;
    public long Volume {get;set;}
    public long Flour {get;set;}
    public long Water {get;set;}
    public long Oil {get;set;}
    // SheetOil is a location within Oil. It never increases material or value.
    public long SheetOil {get;set;}
    public bool FoldedOil {get;set;}
    public bool CanOilSheet=>!HandMode && Formed && !Covered && Filling==0 &&
        Flatness>=40 && Shape is "round" or "rect" && !FoldedOil;
    public bool CanRollSheet=>CanOilSheet && SheetOil>0 && SheetOil<=Oil;
    public bool HasOilLayers=>FoldedOil && SheetOil>0 && SheetOil<=Oil && Filling==0;
    public bool OilSheet(DrinkInput input,long amount,float x,float y)
    {
        if(!CanOilSheet || !(x>=0 && x<=1 && y>=0 && y<=1) ||
            Depth[Math.Min(Side-1,(int)(x*Side))+Side*Math.Min(Side-1,(int)(y*Side))]<=.02f ||
            !Add(input,"oil",amount,x,y))return false;
        SheetOil+=amount;
        return true;
    }
    void RemixOil(){SheetOil=0;FoldedOil=false;}
    private void CheckLayerShare()
    {
        SheetOil=Math.Min(Oil,SheetOil);
        if(SheetOil<=0)RemixOil();
    }
    public long Filling {get;set;}
    public decimal Cost {get;set;}
    public decimal Calories {get;set;}
    public Dictionary<string,decimal> Tags {get;set;}=new();
    public DoughSource[]? Sources {get;set;}
    public bool ShouldSerializeSources()=>Sources is {Length:>0};
    public Dictionary<string,decimal> Tastes {get;set;}=new();
    public Dictionary<string,decimal> Effects {get;set;}=new();
    public Dictionary<string,decimal> Materials {get;set;}=new();
    public Dictionary<string,decimal> Ingredients {get;set;}=new();
    public MaterialState Origin {get;set;}=new();
    public string[] History {get;set;}=Array.Empty<string>();
    public double FillingMaturity {get;set;}
    public double FillingChar {get;set;}
    public double PriorChar {get;set;}
    public int Count {get;set;}=1;
    public bool Covered {get;set;}
    public bool Reversed {get;set;}
    public double RestSeconds {get;set;}
    public double Hydration {get;set;}
    public double Gluten {get;set;}
    public double Stress {get;set;}
    public double Damage {get;set;}
    public double Fermentation {get;set;}
    public double Uniformity {get;set;}
    public double Relaxed {get;set;}
    public double Flatness {get;set;}
    public double Seam {get;set;}
    public double FillQuality {get;set;}
    public double Temperature {get;set;}=26;
    public bool Automatic {get;set;}
    public string Shape {get;set;}="ball";
    public string Closure {get;set;}="";
    public double FillX {get;set;}=.5;
    public double FillY {get;set;}=.5;
    public bool IsEmpty=>Volume<=0;
    public int MaxCount=>Math.Max(1,(int)Math.Min(MaxPieces,Math.Min(Volume,Flour)));
    public double Moisture=>Flour==0?0:100d*Water/Flour;
    public double Ideal=>35+10*Ratio("starch")+18*Ratio("glue");
    public bool Formed=>Flour>0 && Hydration>=25 && Moisture>=Ideal*.5 && Moisture<Ideal*1.85;
    public double Integrity=>Limit(100-Damage-Math.Max(0,Stress-85)*.5-
        Math.Max(0,Filling/(double)Math.Max(1,Volume-Filling)-(.7+Gluten*.01))*40-
        (Filling>0 ? (100-Seam)*.6:0));
    public double Quality=>!Formed?0: Math.Min(Automatic?90:100,Limit(
        .2*Limit(100-Math.Abs(Moisture-Ideal)*4)+.25*Gluten+.15*Uniformity+.15*Hydration+
        .15*Relaxed+.1*(100-Damage)-Stress*.22-Damage*.55-
        Math.Max(0,Fermentation-105)*.4-Math.Max(0,Ratio("salt")-.05)*80));
    // Potential at full doneness; CookingScore also handles heat damage and the share on a plate.
    internal static double Craft(double quality)=>Math.Pow(Math.Clamp((quality-65)/35,0,1),1.5);
    internal static double SkinPoints(double quality)=>.18*quality+18*Craft(quality);
    internal static double FillingPoints(double quality,double filling)=>(.35+.16*Craft(quality))*filling;
    public int Bonus=>(int)Math.Round(SkinPoints(Quality))+(Filling>0 && Volume>0
        ?(int)Math.Round(FillingPoints(Quality,FillQuality*Seam/100*Math.Min(1,5d*Filling/Volume))):0);
    public const long PieMicroliters=180000;
    public string Name=>Identify(Shape,Closure,Count,Filling,Volume,Seam,Flatness);
    private string Identify(string shape,string closure,int count,long filling,long volume,double seam,double flatness)=>
        IsEmpty?"空盆":Flour==0?"混合材料":Water==0?(Oil>0?"油酥":"混合粉"):
        Moisture>=Ideal*1.85?"面糊":!Formed?"湿面絮":filling>0?
        (seam<60?(flatness>50?"开放式饼坯":"未合口面坯"):
          closure=="wrap"?"夹馅面卷":closure=="gather"?
          (Ratio("glue")>.4?"汤圆":Fermentation>25?"包子":"含馅面团"):
          closure=="fold"?(volume/Math.Max(1,count)>=PieMicroliters?"馅饼":"饺子"):"含馅面食"):
        HasOilLayers && shape=="roll"?"层酥卷":
        HasOilLayers && (shape is "round" or "rect")?"层酥饼":
        shape=="strip"?"面条":shape=="pieces"?"面片":shape=="roll"?"面卷":
        flatness>=65?"面皮":flatness>=40?"面饼":Fermentation>25?"发酵面团":"面团";
    public (string Name,decimal Milliliters) PreviewForm(string shape,int count,long extraFilling=0)
    {
        if(count<1||count>MaxCount||extraFilling<0||extraFilling>Capacity-Volume||
            (Filling>0&&extraFilling>0)||Covered||!Formed)return ("",0m);
        bool filling=Filling+extraFilling>0;
        if(filling ? shape is not ("fold" or "wrap" or "gather") : shape is not ("round" or "rect" or "strip" or "ball"))
            return ("",0m);
        long total=Volume+extraFilling;
        var name=Identify(shape,shape,count,Filling+extraFilling,total,100,shape is "round" or "rect"?75:0);
        return (name,total/1000m/count);
    }
    public string Description=>IsEmpty?"倒入粉料和水。":Flour==0?"缺少能成团的粉料。":Moisture<Ideal*.5?"一碰就散，试着添水。":
        Moisture>=Ideal*1.85?"摊开成糊，可以补粉。":Damage>=20?"补制面粉再加水，揉匀后盖膜。":
        Fermentation>110?"大气泡正在塌陷。":Covered?(RestSeconds>=180?"已经醒透。":"覆膜静置中。"):
        Stress>70?"回缩明显，建议盖膜醒面。":Uniformity<45?"还看得见干粉，继续拌合。":
        Fermentation>25?"表面冒着细小气泡。":Gluten>=80?"光滑柔软，按压后缓慢回弹。":"表面略显粗糙。";
    static double Limit(double value)=>Math.Clamp(value,0,100);
    double Ratio(string role)=>Materials.TryGetValue(role,out var n)?(double)n/Math.Max(1,Flour):0;
    static void Acc(Dictionary<string,decimal> map,string key,decimal n)
    {
        map.TryGetValue(key,out var before);
        map[key]=before+n;
    }
    static void Combine(Dictionary<string,decimal> map,Dictionary<string,decimal> add)
    { foreach(var pair in add) Acc(map,pair.Key,pair.Value); }

    public bool Add(DrinkInput input,string role,long microliters)=>Add(input,role,microliters,.5f,.5f);
    public bool Add(DrinkInput input,string role,long microliters,float x,float y)
    {
        long n=microliters;
        bool hand=HandMode;
        if(Table.Held||!(x>=0&&x<=1&&y>=0&&y<=1))return false;
        if(input==null||n<=0||Covered||n>Capacity-Volume||string.IsNullOrEmpty(role)||
           (role=="filling"&&!Formed)) return false;
        if(role=="filling")
        {
            double q=40+Math.Min(input.Tags.Count,4)*5+Math.Min(input.Tastes.Count,4)*6+
                Math.Min(16,input.Maturity*.16)-input.Charring*.5;
            FillQuality=(FillQuality*Filling+Limit(q)*n)/(Filling+n);
            FillingMaturity=(FillingMaturity*Filling+input.Maturity*n)/(Filling+n);
            FillingChar=(FillingChar*Filling+input.Charring*n)/(Filling+n);
            RemixOil();
            Filling+=n;
            Seam=0;
        }
        else
        {
            if(role=="flour"||role=="starch"||role=="glue")
            {
                // Only new dough-forming dry matter dilutes structural wear.
                double oldShare=Flour/(double)(Flour+n);
                Stress*=oldShare;
                Damage*=oldShare;
                Flour+=n;
            }
            if(role=="water") Water+=n;
            if(role=="oil") Oil+=n;
            double retained=(Volume-Filling)/(double)(Volume-Filling+n);
            Uniformity*=retained;
            if(role=="flour"||role=="starch"||role=="glue")
            { Hydration*=retained;Gluten*=retained;Relaxed*=retained; }
            RestSeconds=0;
        }
        Temperature=(Temperature*Volume+input.Temperature*n)/(Volume+n);
        PriorChar=(PriorChar*Volume+input.Charring*n)/(Volume+n);
        var material=input.Material;
        if(role=="filling")
        {
            material=material.Copy();
            var sources=material.ProcessShares??new[]{new FoodProcessShare{Source=input.Name,Amount=input.Amount}};
            material.ProcessShares=sources.Select(s=>input.History.Contains("绞馅")?s.After("绞馅").After("包馅"):s.After("包馅")).ToArray();
            Origin.BindLiquid(input);
        }
        Origin.Merge(material);
        if(input.Amount>0 && input.Material.SourceAmounts.Count==0)
            Acc(Origin.SourceAmounts,string.IsNullOrEmpty(input.Name)?input.Id:input.Name,n/100000m);
        History=History.Concat(input.History).Distinct().ToArray();
        Volume+=n;
        Cost+=input.Cost; Calories+=input.Calories;
        Acc(Materials,role,n);
        Acc(Ingredients,string.IsNullOrEmpty(input.Name)?input.Id:input.Name,n);
        if(role is not ("water" or "oil") && input.Tags.Count>0)
        {
            var groups=input.RecipeSources??new[]{new DoughSource{Ingredient=input.Name,Amount=input.Tags.Values.Max(),
                Tags=input.Tags.Where(t=>t.Value>0).Select(t=>t.Key).OrderBy(t=>t,StringComparer.Ordinal).ToArray()}};
            Sources=DoughSource.Combine((Sources??Array.Empty<DoughSource>()).Concat(groups.Select(s=>s.With(s.Amount,role=="filling"))));
        }
        Combine(Tags,input.Tags); Combine(Tastes,input.Tastes); Combine(Effects,input.Effects);
        if(Count>MaxCount) Count=MaxCount;
        if(!DepositPowder(input,role,n,x,y))Deposit(n/(float)Volume, role=="water"||role=="oil");
        if(hand)DepositHand(role,n/1000f,x,y,string.IsNullOrEmpty(input.Id)?input.Name:input.Id);
        return true;
    }

    public bool Cover(bool on)
    {
        if(IsEmpty||on==Covered)return false;
        Covered=on;
        if(on) RestSeconds=0;
        else ResumeHand();
        return true;
    }
    public void Overnight()=>Tick(Covered?RestDuration:1000);
    public bool Tick(float seconds)
    {
        if(IsEmpty||!(seconds>0)||float.IsInfinity(seconds))return false;
        bool changed=TickHand(seconds)|Rebound(seconds);
        if(!Covered)
        {
            // Bare dough sheds tension slowly, without proofing or earning a rest bonus.
            if(Stress<=0)return changed;
            Stress=Math.Max(0,Stress-seconds*.10);
            return true;
        }
        if(RestSeconds>=RestDuration)return changed;
        double dt=Math.Min(seconds,RestDuration-RestSeconds);
        RestSeconds+=dt;
        Stress=Math.Max(0,Stress-dt*.65);
        if(Water>0&&Flour>0)
        {
            Hydration=Limit(Hydration+dt*.25);
            if(Gluten>=15)
            {
                double ceiling=Gluten>=80?100:50;
                Relaxed=Math.Max(Relaxed,Math.Min(ceiling,Relaxed+dt*50/RestDuration));
            }
            if(Ratio("yeast")>0&&Temperature>0&&Temperature<55)
                Fermentation=Math.Min(180,Fermentation+dt*.35*Math.Min(1,Ratio("yeast")*100));
            UpdateBubbles();
        }
        return true;
    }
    double Strength=>Math.Clamp(1+Math.Min(.18,Ratio("gluten")*2)+Math.Min(.12,Ratio("salt")*4)+Math.Min(.1,Ratio("alkali")*2)
        -Oil/(double)Math.Max(1,Flour)-Ratio("acid")*.5,.2,1.2);
    public static double AutomaticTarget(int qualityBonus)=>65+(qualityBonus<0?.15:.25)*Math.Clamp(qualityBonus,-100,100);
    public bool AutoKnead(int qualityBonus=0)
    {
        double target=AutomaticTarget(qualityBonus);
        if(Covered||Table.Held||Count!=1||Flour<=0||Water<=0||Filling>0||Quality>=target-.0001||
            Moisture<Ideal*.5||Moisture>=Ideal*1.85)return false;
        double previous=Quality;
        var snapshot=(Automatic,Hydration,Uniformity,Gluten,Stress,Relaxed);
        var original=HandSurface;
        if(!HandMode&&!ReturnHand())return false;
        Automatic=true;
        // The paddle disperses moisture and smooths grains on the same surface
        // that the player's next stroke will touch. No separate skill gains.
        Table.Motor(target);
        ReadKneading(true);
        Relaxed=Math.Max(Relaxed,Math.Max(0,(target-85)/.15));
        if(Quality<=previous+.0001)
        {
            (Automatic,Hydration,Uniformity,Gluten,Stress,Relaxed)=snapshot;
            HandSurface=original;
            return false;
        }
        RemixOil();Flatness=0;Shape="ball";Shaped=false;
        ProjectHand();
        return true;
    }
    public bool Preset(string shape,int count)
    {
        if(Table.Held||Covered||!Formed||count<1||count>MaxCount||Filling>0)return false;
        switch(shape)
        {
            case "round":case "rect": Flatness=75;break;
            case "strip":Flatness=55;break;
            case "ball":Flatness=0;break;
            default:return false;
        }
        LeaveHand();
        if(shape is "strip" or "ball")RemixOil();
        Shape=shape;Count=count;Seed();return true;
    }
}
