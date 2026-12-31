namespace ProbablyStolenCooking.Core;

// Assign whole pastries round-robin. The same order distributes any indivisible
// coins, calories or microlitres left over after giving every piece its quotient.
public struct ServingWeight
{
    public int Pieces {get;set;}
    public int Plates {get;set;}
    public int Index {get;set;}
    // When siblings return together, keep their positions, including gaps.
    public int Joined {get;set;}
    public bool ShouldSerializeJoined()=>Joined!=0;
    internal int Positions => Joined!=0 ? Joined : 1<<Index;
    internal bool Valid=>Plates is >=2 and <=4 && Pieces>=Plates && Index>=0 && Index<Plates &&
        Joined>=0 && Joined<(1<<Plates);
    internal int Units=>Pieces/Plates+(Index<Pieces%Plates?1:0);
    internal long Split(long value)
    {
        if(Joined!=0)
        {
            long sum=0;
            for(int i=0;i<Plates;i++)
                if((Joined&(1<<i))!=0)sum+=At(i).Split(value);
            return sum;
        }
        long left=value%Pieces;
        return value/Pieces*Units+left/Plates+(Index<left%Plates?1:0);
    }
    internal decimal Split(decimal value)
    {
        if(Joined!=0)
        {
            decimal sum=0;
            for(int i=0;i<Plates;i++)
                if((Joined&(1<<i))!=0)sum+=At(i).Split(value);
            return sum;
        }
        int start=Pieces/Plates*Index+Math.Min(Index,Pieces%Plates);
        int total=Pieces;
        decimal Boundary(int end)=>end==total?value:value<=decimal.MaxValue/Math.Max(1,end)?
            value*end/total:value*((decimal)end/total);
        return Boundary(start+Units)-Boundary(start);
    }
    private ServingWeight At(int i)=>new(){Pieces=Pieces,Plates=Plates,Index=i};
}

// Integer remainder order for a portion of a batch, including nested splits.
// Splitting part i of n again gives ranks i, i+n, i+2n, ... in the original
// batch. Thus repricing all children at the same new rate equals repricing
// the whole once. Extra ingredients and mixed batches use their own cost.
public sealed class ServingDivision
{
    // Local to this meal. No previous multiplier, score or retail price.
    public string? Lot {get;set;}
    public bool ShouldSerializeLot()=>Lot!=null;
    internal const int MaxSteps=48;
    public decimal BatchCost { get; set; }
    public long Count { get; set; }
    public long Index { get; set; }
    // A remainder of 1–3 µL goes to the first plate. Its measured ingredient
    // cost need not equal the mathematical fraction of the batch. Never save a
    // sale price or a multiplier here: each reheat evaluates the current dish.
    public decimal? OilShareCost { get; set; }
    public bool ShouldSerializeOilShareCost() => OilShareCost.HasValue;

    // Only a direct, even split with a non-zero kcal remainder needs this.
    // This does not participate in pricing or replace the portion's calories.
    public int? BatchCalories { get; set; }
    public bool ShouldSerializeBatchCalories()=>BatchCalories.HasValue;
    internal bool MatchesCalories(int actual) =>
        Count is >=2 and <=4 && Index>=0 && Index<Count && Weights is not { Length:>0 } &&
        BatchCalories is int total && total>0 && total%Count!=0 &&
        actual==total/Count+(Index<total%Count?1:0);
    // Direct equal shares use Count/Index. Keep the last cut visible on
    // nested splits so a partial reunion can recover its remainder order.
    public ServingWeight[]? Weights {get;set;}
    public bool ShouldSerializeWeights()=>Weights is {Length:>0};
    internal ServingDivision Copy() => new(){Lot=Lot,BatchCost=BatchCost,Count=Count,Index=Index,OilShareCost=OilShareCost,BatchCalories=BatchCalories,Weights=Weights?.ToArray()};

    private decimal ExpectedCost()
    {
        if(Count<1||Count>long.MaxValue/4||Index<0||Index>=Count||BatchCost<=0||Weights?.Length>MaxSteps)return 0;
        if(Count==1&&Weights is not {Length:>0})return 0;
        decimal expected=BatchCost/Count;
        if(Weights!=null)foreach(var step in Weights)
        {
            if(!step.Valid)return 0;
            expected=step.Split(expected);
        }
        if (OilShareCost is decimal allocated)
        {
            if (allocated <= 0 || allocated > BatchCost) return 0;
            expected = allocated;
        }
        return expected;
    }

    internal bool Matches(decimal cost)
    {
        var expected=ExpectedCost();
        return cost>0 && expected>0 && Math.Abs(expected-cost)<0.000000000000000001m;
    }

    // Join only disjoint children of a single cut. A different batch, a new
    // ingredient, or measured liquid added/removed starts a new calculation.
    internal static ServingDivision? Join(IReadOnlyList<IngredientPortion> food,decimal cost)
    {
        if(food.Count is <2 or >4 || cost<=0)return null;
        var parts=food.Select(x=>x.IsPrepared?x.Contents.Material.Division:null).ToArray();
        if(parts[0] is not {Lot:{Length:>0}} root)return null;
        var result=root.Copy();
        var path=root.Weights;
        int depth=path?.Length??0;
        if(depth==0 && root.Count is <2 or >4)return null;
        var group=depth==0?new ServingWeight{Pieces=(int)root.Count,Plates=(int)root.Count}:path![depth-1];
        group.Index=group.Joined=0;
        decimal expected=0;
        foreach(var part in parts)
        {
            if(part==null||part.Lot!=root.Lot||part.BatchCost!=root.BatchCost||part.Count!=root.Count||
                (part.Weights?.Length??0)!=depth)return null;
            var share=part.ExpectedCost();
            if(share<=0)return null;
            expected+=share;
            int positions;
            if(depth==0)positions=1<<(int)part.Index;
            else
            {
                if(part.Index!=root.Index||!part.Weights!.Take(depth-1).SequenceEqual(path!.Take(depth-1)))return null;
                var last=part.Weights![depth-1];
                if(last.Pieces!=group.Pieces||last.Plates!=group.Plates)return null;
                positions=last.Positions;
            }
            if((positions&group.Joined)!=0)return null;
            group.Joined|=positions;
        }
        if(Math.Abs(expected-cost)>=0.000000000000000001m)return null;
        if(depth==0){result.Count=1;result.Index=0;}
        var prefix=(path??Array.Empty<ServingWeight>()).Take(Math.Max(0,depth-1));
        result.Weights=(group.Joined==(1<<group.Plates)-1?prefix:prefix.Append(group)).ToArray();
        if(result.Weights.Length==0)result.Weights=null;
        result.BatchCalories=null;
        result.OilShareCost=cost;
        return result.Matches(cost)?result:null;
    }

    internal static decimal Seal(decimal value,int percent)=>percent==0 ? value :
        decimal.Round(value*(1m+percent/100m),0,MidpointRounding.AwayFromZero);

    internal long Reprice(decimal multiplier,int seal=0)
    {
        var total=Seal(decimal.Round(BatchCost*multiplier,0,MidpointRounding.AwayFromZero),seal);
        var remainder=total%Count;
        long share=checked((long)((total-remainder)/Count)+(Index<remainder?1L:0L));
        if(Weights!=null)foreach(var step in Weights)share=step.Split(share);
        return share;
    }

    internal ServingDivision Child(int count,int index,ServingWeight? split)
    {
        if(count==1)return Copy();
        if(split==null && Weights==null && Count==1)
            return new(){Lot=Lot,BatchCost=BatchCost,Count=count,Index=index};
        var part=split??new ServingWeight{Pieces=count,Plates=count,Index=index};
        return new(){Lot=Lot,BatchCost=BatchCost,Count=Count,Index=Index,
            Weights=(Weights??Array.Empty<ServingWeight>()).Append(part).ToArray()};
    }
}

public sealed class FinishedPortion
{
    internal FinishedPortion(string name, int score, long value, double temperature, PortionContents contents,
        IReadOnlyDictionary<string, decimal> tastes, IEnumerable<string> ingredients,
        IEnumerable<CookedIngredientState> preparation, long water, long oil, bool empty, bool seasoningOnly)
    {
        if (water < 0 || oil < 0 || oil > long.MaxValue - water)
            throw new ArgumentOutOfRangeException(nameof(water));
        WaterMicroliters = water;
        OilMicroliters = oil;
        IsEmpty = empty;
        IsSeasoningOnly = seasoningOnly;
        Name = name;
        Score = score;
        Value = value;
        rawTemperature = temperature;
        Contents = contents;
        RawTastes = Check.Amounts(tastes);
        Ingredients = Array.AsReadOnly(ingredients.Distinct().ToArray());
        Preparation = Array.AsReadOnly(preparation.ToArray());
    }

    public IReadOnlyDictionary<int,string> LooseItems { get; internal set; } = new Dictionary<int,string>();
    public IReadOnlyDictionary<string,long> NativeSolutes { get; internal set; } = new Dictionary<string,long>();
    public IReadOnlyList<string> ScoreNotes { get; internal set; } = Array.Empty<string>();
    public long WaterMicroliters { get; }
    public long OilMicroliters { get; }
    public bool IsCharcoal { get; internal set; }
    public decimal PricedCost => Contents.PricedCost;
    public bool IsEmpty { get; }
    public bool IsSeasoningOnly { get; }
    public decimal SolidAmount => Preparation.Sum(piece => piece.Amount);
    public decimal TotalTasteWeight => SolidAmount + (decimal)(WaterMicroliters + OilMicroliters) / Pan.TasteWeightUnitMicroliters;
    public decimal FishWaterUl => Contents.Material.FishWaterUl;
    public decimal FineFishWaterUl => Contents.Material.FineFishWaterUl;
    public int ReheatCount => Contents.Material.ReheatCount;
    public int FreezeCount => Contents.Material.FreezeCount;
    public int IrradiationCount => Contents.Material.IrradiationCount;
    public IReadOnlyDictionary<string, decimal> IngredientAmountsById => Check.Amounts(Contents.Material.IngredientAmountsById);
    public IReadOnlyDictionary<string, decimal> SourceAmounts => Check.Amounts(Contents.Material.SourceAmounts);
    public IReadOnlyDictionary<string, decimal> SolidTags => Check.Amounts(Contents.Material.SolidTags);
    public bool IsDrink { get; internal set; }
    public decimal DrinkStrength => DrinkRatio(DrinkMainAmount * DrinkTuning.DefaultYield);
    public decimal DrinkJuiceFraction => Math.Min(1,DrinkRatio(Contents.Material.DrinkWeights.GetValueOrDefault(DrinkBatch.FruitKey)));
    private decimal DrinkRatio(decimal n) => IsDrink && WaterMicroliters+OilMicroliters>0
        ? DrinkTuning.Ratio(n,WaterMicroliters+OilMicroliters) : 0;
    public decimal DrinkMainAmount => Contents.Material.DrinkWeights.GetValueOrDefault(DrinkBatch.MainKey);
    public IReadOnlyDictionary<string, decimal> DrinkTags => Contents.Material.DrinkWeights
        .Where(p => !p.Key.StartsWith("@", StringComparison.Ordinal) && p.Value > 0)
        .ToDictionary(p => p.Key, p => p.Value);
    public bool IsMainIngredient(string tag) => IsDrink
        ? DrinkTuning.Ratio(DrinkTags.GetValueOrDefault(tag),DrinkMainAmount) >= .25m
        : SolidAmount > 0 && SolidTags.TryGetValue(tag, out var n) && n >= SolidAmount / 4;
    public string Name { get; }
    public int Score { get; }
    public long Value { get; }
    public int Calories => Contents.Calories;
    public decimal Cost => Contents.Cost;
    private readonly double rawTemperature;
    public double TemperatureCelsius
    {
        get
        {
            if (!IsDrink) return rawTemperature;
            var range=DrinkSense.Limits(WaterMicroliters+OilMicroliters,OilMicroliters,NativeSolutes);
            return Math.Clamp(rawTemperature,range.Min,range.Max);
        }
    }
    public IReadOnlyDictionary<string, decimal> Tags => Contents.Tags;
    public IReadOnlyDictionary<string, decimal> Effects => Contents.Effects;
    internal IReadOnlyDictionary<string, decimal> RawTastes { get; }
    public IReadOnlyDictionary<string, decimal> Tastes => IsDrink
        ? DrinkSense.Flavor(RawTastes,NativeSolutes,Contents.Material.DrinkWeights) : RawTastes;
    public IReadOnlyList<string> Ingredients { get; }
    public IReadOnlyList<CookedIngredientState> Preparation { get; }
    // A skewer is returned on plating. Its arrangement belongs to this plate
    // alone, never to the preparation or processing history of a reheated dish.
    internal bool FromSkewer {get;set;}
    internal string? HotShape()
    {
        if (ColdLayout!=null || IsDrink || IsEmpty || IsSeasoningOnly || IsConsumed ||
            !FromSkewer && !Preparation.Any(p=>p.Dough!=null)) return null;
        var solids=Preparation.Where(p=>p.Amount>0).ToArray();
        if (solids.Length==0 || solids.Any(p=>p.Dough is {Broken:true})) return null;
        if (FromSkewer && solids.All(p=>p.Faces!=null)) return "skewer";

        // Match the dough naming threshold, but refuse a tie or a larger side.
        var groups=solids.GroupBy(p=>(Form:p.Dough?.Form,Other:p.Dough==null?p.Name:null))
            .Select(g=>(g.Key.Form,Amount:g.Sum(p=>p.Amount))).OrderByDescending(g=>g.Amount).ToArray();
        if (groups[0].Amount<SolidAmount/4 || groups.Length>1 && groups[0].Amount==groups[1].Amount) return null;
        return groups[0].Form switch
        {
            "面条"=>"noodles", "饺子"=>"dumpling", "包子"=>"bun", "面饼" or "馅饼"=>"pie", _=>null
        };
    }

    internal bool Sear(string shape)
    {
        if (shape is not ("skewer" or "pie")) return false;
        var solids=Preparation.Where(p=>p.Amount>0).ToArray();
        if (solids.Any(p=>p.Maturity<100 || p.Dough is {Cook:<100} or {Filled:true,FillChar:>=25} || p.Charring>=25)) return false;
        // Use the existing golden crust / double-sided toast threshold, on
        // the illustrated food itself. A browned side dish cannot colour a pie.
        return solids.Any(p=>p.Charring>=3 && (shape=="pie" ? p.Dough?.Form is "面饼" or "馅饼"
            : p.IdentityTags?.Any(t=>t is "肉" or "肉类" or "鱼")==true));
    }

    public string[]? ColdLayout {get;internal set;}
    public string[]? ColdArtwork {get;internal set;}
    // Null is the original six-cell artwork. Even a plain, newly arranged
    // plate records its own finish, so it cannot inherit a previous dressing.
    internal string? ColdDressing {get;set;}
    internal bool DressedPudding {get;set;}
    public PuddingCut? DessertCut {get;internal set;}
    private static string? Dressing(string? style)=>style is "plain" or "drizzle" or "sprinkle" ? style : null;
    public double? PlateCelsius {get;internal set;}
    public IReadOnlyList<string> Sources => Contents.Sources;
    public IReadOnlyList<string> ProcessingHistory => Contents.ProcessingHistory;
    public FoodProcessShare[] ProcessShares => FoodProcessShare.Combine(Preparation.SelectMany(FoodProcessShare.Read));
    public bool WasIrradiated => Contents.WasIrradiated;
    public bool IsConsumed { get; internal set; }
    internal PortionContents Contents { get; private set; }
    internal PortionContents LiquidContents { get; set; } = PortionContents.Empty;

    public FinishedPortion ForServing(bool irradiated)
    {
        if (IsConsumed)
            throw new InvalidOperationException("The portion has already been consumed.");
        var material = Contents.Material.Copy();
        if (irradiated)
            material.IrradiationCount = checked(IrradiationCount + 1);
        Contents = Contents.WithMaterial(material, irradiated ? "辐照包装" : "装盘");
        return this;
    }

    public void RecordFreezing()
    {
        if (IsConsumed)
            throw new InvalidOperationException("The portion has already been consumed.");
        var material = Contents.Material.Copy();
        material.FreezeCount = checked(FreezeCount + 1);
        Contents = Contents.WithMaterial(material, "冷冻");
    }

    public FinishedPortionState CaptureState() => new()
    {
        FromSkewer=FromSkewer, ColdLayout=ColdLayout?.ToArray(), PlateCelsius=PlateCelsius,
        ColdArtwork=ColdPlateArt.Copy(ColdLayout,ColdArtwork),
        ColdDressing=Dressing(ColdDressing), DressedPudding=DressedPudding,
        DessertCut=DessertCut,
        Liquid = LiquidContents == PortionContents.Empty ? null : LiquidShareState.Capture(LiquidContents),
        LooseItems = new(LooseItems),
        NativeSolutes = NativeSolutes.ToDictionary(x => x.Key,x => x.Value),
        ScoreNotes = ScoreNotes.Count == 0 ? null : ScoreNotes.ToArray(),
        Material = Contents.Material.Copy(), WaterMicroliters = WaterMicroliters, OilMicroliters = OilMicroliters,
        IsDrink = IsDrink, IsCharcoal = IsCharcoal, IsEmpty = IsEmpty, IsSeasoningOnly = IsSeasoningOnly,
        Name = Name, Score = Score, Value = Value, Cost = Cost, Calories = Calories,
        TemperatureCelsius = TemperatureCelsius, Tags = new(Tags), Effects = new(Effects), Tastes = new(RawTastes),
        Ingredients = Ingredients.ToArray(), Preparation = Preparation.ToArray(), Sources = Sources.ToArray(),
        ProcessingHistory = ProcessingHistory.ToArray(), WasIrradiated = WasIrradiated, IsConsumed = IsConsumed
    };

    public static FinishedPortion RestoreState(FinishedPortionState state)
    {
        if (state == null)
            throw new ArgumentNullException(nameof(state));
        if (state.Value < 0)
            throw new ArgumentOutOfRangeException(nameof(state.Value));
        if (state.IsCharcoal && (!state.IsSeasoningOnly || state.IsEmpty || state.Value != 0 ||
            state.WaterMicroliters != 0 || state.OilMicroliters != 0 || state.Preparation.Length != 0 ||
            state.Material?.CharcoalCost != state.Cost || !state.Tags.TryGetValue("焦炭", out var tag) || tag <= 0))
            throw new ArgumentException("Invalid charcoal snapshot.", nameof(state));
        if (state.LooseItems==null || state.LooseItems.Count>Pan.SeasoningCapacity ||
            ((state.IsEmpty || state.IsCharcoal) && state.LooseItems.Count!=0) ||
            state.LooseItems.Any(p=>!Pan.IsLooseSlot(p.Key)||!Pan.IsResidue(p.Value)||!state.Tags.ContainsKey(p.Value)))
            throw new ArgumentException("Invalid physical serving contents.",nameof(state));
        var result = new FinishedPortion(Check.Name(state.Name), state.Score, state.Value,
            Check.Temperature(state.TemperatureCelsius, nameof(state.TemperatureCelsius)),
            new PortionContents(state.Tags, state.Effects, state.Cost, state.Calories, state.Sources,
                state.WasIrradiated, state.ProcessingHistory, state.Material ?? MaterialState.Legacy(state.Preparation, state.Tags)),
            state.Tastes, state.Ingredients.Select(IngredientDisplay.Checked), state.Preparation, state.WaterMicroliters,
            state.OilMicroliters, state.IsEmpty, state.IsSeasoningOnly)
        {
            ColdLayout=state.ColdLayout is {Length:6}?state.ColdLayout.ToArray():null, PlateCelsius=state.PlateCelsius,
            ColdArtwork=ColdPlateArt.Copy(state.ColdLayout,state.ColdArtwork),
            FromSkewer=state.FromSkewer && state.ColdLayout==null,
            LooseItems = new Dictionary<int,string>(state.LooseItems),
            NativeSolutes = Pan.ValidateSolutes(state.NativeSolutes,state.WaterMicroliters),
            ScoreNotes = state.ScoreNotes != null && state.ScoreNotes.Length > 0 ? Array.AsReadOnly(state.ScoreNotes.ToArray()) : Array.Empty<string>(),
            IsDrink = state.IsDrink, IsCharcoal = state.IsCharcoal, IsConsumed = state.IsConsumed
        };
        result.ColdDressing=Dressing(state.ColdDressing);
        result.DressedPudding=state.DressedPudding&&result.ColdLayout!=null&&result.ColdDressing=="drizzle";
        if(state.DessertCut is {} cut)
        {
            if(!cut.Valid||result.ColdLayout==null||!result.ProcessingHistory.Contains(PuddingCut.Step))
                throw new ArgumentException("Invalid cold dessert slice.",nameof(state));
            result.DessertCut=cut;
        }
        if (state.Liquid != null)
        {
            result.LiquidContents = state.Liquid.Restore();
            if (state.WaterMicroliters + state.OilMicroliters == 0 || result.SolidAmount <= 0 ||
                result.LiquidContents.Material.SolidTags.Count > 0)
                throw new ArgumentException("Invalid liquid share.", nameof(state));
            Pan.ValidateShare(result.Contents, result.LiquidContents);
        }
        return result;
    }
}

public sealed class FinishedPortionState
{
    public bool IsDrink { get; set; }
    public MaterialState? Material { get; set; }
    public LiquidShareState? Liquid { get; set; }
    public Dictionary<int,string> LooseItems { get; set; } = new();
    public Dictionary<string,long> NativeSolutes { get; set; } = new();
    public string[]? ScoreNotes { get; set; }
    public long WaterMicroliters { get; set; }
    public long OilMicroliters { get; set; }
    public bool IsCharcoal { get; set; }
    public bool IsEmpty { get; set; }
    public bool IsSeasoningOnly { get; set; }
    public string Name { get; set; } = "";
    public int Score { get; set; }
    public long Value { get; set; }
    public decimal Cost { get; set; }
    public int Calories { get; set; }
    public double TemperatureCelsius { get; set; }
    public Dictionary<string, decimal> Tags { get; set; } = new();
    public Dictionary<string, decimal> Effects { get; set; } = new();
    public Dictionary<string, decimal> Tastes { get; set; } = new();
    public string[] Ingredients { get; set; } = Array.Empty<string>();
    public bool FromSkewer {get;set;}
    public bool ShouldSerializeFromSkewer()=>FromSkewer;
    public string[]? ColdLayout {get;set;}
    public string[]? ColdArtwork {get;set;}
    public string? ColdDressing {get;set;}
    public bool DressedPudding {get;set;}
    public PuddingCut? DessertCut {get;set;}
    public bool ShouldSerializeDessertCut()=>DessertCut.HasValue;
    public bool ShouldSerializeDressedPudding()=>DressedPudding;
    public bool ShouldSerializeColdDressing()=>ColdDressing!=null;
    public double? PlateCelsius {get;set;}
    public CookedIngredientState[] Preparation { get; set; } = Array.Empty<CookedIngredientState>();
    public string[] Sources { get; set; } = Array.Empty<string>();
    public string[] ProcessingHistory { get; set; } = Array.Empty<string>();
    public bool WasIrradiated { get; set; }
    public bool IsConsumed { get; set; }
}

public sealed partial class Pan
{
    public IReadOnlyList<string> ProcessingHistory => process.OrderBy(item => item).ToArray();

    public bool HasBroth => broth.Tags.ContainsKey("高汤");

    public bool CanFinish => ingredientCount > 0 || HasBroth || broth.Material.ReleasedFood || seasonings.Count > 0;
    public bool IsSeasoningOnly => CanFinish && SolidAmount == 0 && LiquidMicroliters == 0 && !HasBroth
        && Ingredients.All(item => !item.TagAmounts.ContainsKey("高汤"));

    public int SuggestedPortionCount => ingredientCount==1 && Ingredients[0].IsPrepared &&
        Ingredients[0].Contents.Material.ReheatCount>0 && seasonings.Count==0 ? 1 : SolidAmount switch
    {
        0 => CanFinish ? 1 : 0,
        < 3 => 1,
        < 5 => 2,
        < 6 => 3,
        _ => 4
    };

    public IReadOnlyList<FinishedPortion> Finish(string name, int count, Func<Pan, int>? score = null,
        decimal multiplier = 1, bool irradiated = false)
    {
        if (multiplier < 0)
            throw new ArgumentOutOfRangeException(nameof(multiplier));
        return FinishBatch(name, count, pan => (score?.Invoke(pan) ?? 100, multiplier, Array.Empty<string>()), irradiated, recordPlating: true);
    }

    public IReadOnlyList<FinishedPortion> FinishScored(string name, int count, bool irradiated = false,
        bool recordPlating = true, IEnumerable<CookingScoringRule>? scoringRules = null) =>
        FinishBatch(name,count,pan=>ScoreBatch(pan,scoringRules),irradiated,recordPlating);

    internal IReadOnlyList<FinishedPortion> FinishOven(string name,int count,int pieces)=>
        FinishBatch(name,count,pan=>ScoreBatch(pan,null),false,true,pieces);

    private static (int Score,decimal Multiplier,string[] Notes) ScoreBatch(Pan pan,IEnumerable<CookingScoringRule>? rules)
    {
        var evaluation=CookingScore.Evaluate(pan,rules);
        return (evaluation.Score,evaluation.Multiplier,CookingScore.SummarizeMatches(evaluation.Matches));
    }

    private IReadOnlyList<FinishedPortion> FinishBatch(string name, int count, Func<Pan, (int Score, decimal Multiplier, string[] Notes)> score,
        bool irradiated, bool recordPlating, int ovenPieces=0)
    {
        Check.Name(name);
        Check.InRange(count, 1, 4, nameof(count));
        if (!CanFinish)
            return Array.Empty<FinishedPortion>();

        foreach(var part in Ingredients) HeatDough(part,serve:true);
        var contents = CurrentContents();
        bool seasoningOnly = IsSeasoningOnly;
        var (dishScore, multiplier, scoreNotes) = seasoningOnly ? (0, 1m, Array.Empty<string>()) : score(this);
        if (multiplier < 0)
            throw new ArgumentOutOfRangeException(nameof(multiplier));
        // 原料成本只在本轮乘一次倍率，旧售价既不算成本，也不限制本轮价值。
        var division = seasonings.Count!=0 ? null :
            ingredientCount==1 && Ingredients[0].IsPrepared ? Ingredients[0].Contents.Material.Division :
            ServingDivision.Join(Ingredients,contents.PricedCost);
        if (division?.Matches(contents.PricedCost)!=true) division=null;
        long batchValue = division?.Reprice(multiplier) ??
            checked((long)decimal.Round(contents.PricedCost * multiplier, 0, MidpointRounding.AwayFromZero));
        var names = Ingredients.SelectMany(ingredient => ingredient.IsPrepared
                ? ingredient.Sources : new[] { ingredient.Name })
            .Concat(seasonings.Select(seasoning => seasoning.Name)).Concat(broth.Sources)
            .Concat(HasBroth ? new[] { "高汤" } : Array.Empty<string>()).ToArray();
        double temperature = ingredientCount > 0 ? Ingredients.Average(portion => portion.Thermal.TemperatureCelsius)
            : LiquidMicroliters == 0 ? thermal.AmbientCelsius
            : (WaterTemperatureCelsius * WaterMicroliters + OilTemperatureCelsius * OilMicroliters) / LiquidMicroliters;
        // Topping and arranging use a disposable carrier. A shared plate
        // temperature must not overwrite the heat of each component.
        var preparation = Ingredients.SelectMany(portion => arranging && portion.IsPrepared
                ? portion.PreviousPreparation : portion.CurrentPreparation())
            .GroupBy(piece => (piece.Name, piece.Cut, piece.TemperatureCelsius, piece.Maturity, piece.Charring, piece.TagKey,DoughKey:piece.Dough?.Key,Faces:piece.Faces?.MergeKey,Methods:piece.Methods?.Key))
            .Select(group => new CookedIngredientState(group.Key.Name, group.Key.Cut, group.Key.TemperatureCelsius,
                group.Key.Maturity, group.Key.Charring, group.Sum(piece => piece.Amount), group.First().IdentityTags,group.First().Dough,group.First().Faces,FinishMethods(group.First()))).ToArray();
        var result = new FinishedPortion[count];
        // For liquid-only batches both remainders belong to serving zero.
        // If neither liquid has a full quotient, only that serving is populated.
        int populated = SolidAmount == 0 && LiquidMicroliters > 0 &&
            WaterMicroliters < count && OilMicroliters < count ? 1 : count;
        // Bound the size of saved data even if a tiny remnant is repeatedly
        // divided. A full reunion collapses a cut instead of lengthening it.
        if(populated>1 && (division==null || division.Weights?.Length>=ServingDivision.MaxSteps))
            division=new ServingDivision{Lot=Guid.NewGuid().ToString("N"),Count=1,BatchCost=contents.PricedCost};
        var remaining = new Dictionary<string,long>(solutes);
        int? splitCalories=populated>1&&ovenPieces==0&&contents.Calories%populated!=0&&
            SolidAmount>0&&contents.Material.ReheatCount==0&&!Ingredients.Any(i=>i.IsPrepared)?contents.Calories:null;
        // A poured sauce and the solid it coats are two subsets of the same
        // material. Preserve that partition even if a plate receives 0 or 1 µL.
        var liquidLeft=LiquidMicroliters==0?PortionContents.Empty:LiquidForServing();
        bool measured=liquidLeft.Material.AppliedTaste is {Count:>0} || liquidLeft.Material.Infusion!=null;
        var bound=measured?SubtractContents(contents,liquidLeft):contents;
        long phase = WaterMicroliters,oilOffset=0;
        decimal spent=0,spentBroth=0;
        var allocated = new Dictionary<string, decimal>();
        decimal weight = SolidAmount + (decimal)LiquidMicroliters / TasteWeightUnitMicroliters;
        for (int index = 0; index < count; index++)
        {
            ServingWeight? byPiece=ovenPieces>0?new ServingWeight{Pieces=ovenPieces,Plates=count,Index=index}:null;
            long water = byPiece?.Split(WaterMicroliters)??SplitLiquid(WaterMicroliters, count, index);
            long oil = byPiece?.Split(OilMicroliters)??SplitLiquid(OilMicroliters, count, index);
            if (index >= populated)
            {
                result[index] = new FinishedPortion(name, dishScore, 0, temperature, PortionContents.Empty,
                    PortionContents.Empty.Tags, Array.Empty<string>(), Array.Empty<CookedIngredientState>(), 0, 0, true, false);
                continue;
            }
            decimal Divide(decimal amount) => byPiece?.Split(amount)??SplitDecimal(amount, populated, index);
            long Integer(long amount) => byPiece?.Split(amount)??SplitInteger(amount, populated, index);
            Dictionary<string,decimal> Map(IReadOnlyDictionary<string,decimal> map)=>
                map.ToDictionary(k=>k.Key,k=>Divide(k.Value));
            var pieces = preparation.Select(piece => new CookedIngredientState(piece.Name, piece.Cut, piece.TemperatureCelsius,
                piece.Maturity, piece.Charring, Divide(piece.Amount), piece.IdentityTags,piece.Dough,piece.Faces,piece.Methods)).ToArray();
            decimal w = pieces.Sum(p => p.Amount) + (decimal)(water + oil) / TasteWeightUnitMicroliters;
            PortionContents DivideContents(PortionContents whole,ref decimal spentCost)
            {
                var tags=Map(whole.Tags);
                var material=whole.Material.Map(Divide);
                if(whole!=broth && whole.Material.BoundLiquids.GetValueOrDefault("fat")>0)
                    IngredientOrigin.SplitOil(whole.Material,material,OilMicroliters,oilOffset,oil,whole.Tags,tags,broth,Divide);
                else IngredientOrigin.SplitOil(whole.Material,material,OilMicroliters,oilOffset,oil,whole.Tags,tags);
                decimal cost=Divide(whole.Cost-whole.Material.OilCost)+material.OilCost;
                if(whole.Material.OilCost>0)
                {
                    cost=index==populated-1?whole.Cost-spentCost:
                        Math.Min(whole.Cost-spentCost,decimal.Round(cost,12));
                    spentCost+=cost;
                }
                var sources=whole.Sources.Where(n=>!IngredientOrigin.IsOilLabel(n)||material.SourceAmounts.GetValueOrDefault(n)>0);
                return new PortionContents(tags,Map(whole.Effects),cost,(int)Integer(whole.Calories),
                    sources,whole.WasIrradiated,whole.ProcessingHistory,material);
            }
            var liquid=PortionContents.Empty;
            PortionContents share;
            if(measured)
            {
                if(water+oil>0)
                {
                    liquid=Soup.Share(liquidLeft,phase,OilMicroliters-oilOffset,water,oil);
                    liquidLeft=ReferenceEquals(liquidLeft,liquid)?PortionContents.Empty:SubtractContents(liquidLeft,liquid);
                }
                var held=new PortionContents(Map(bound.Tags),Map(bound.Effects),Divide(bound.Cost),(int)Integer(bound.Calories),
                    bound.Sources,bound.WasIrradiated,bound.ProcessingHistory,bound.Material.Map(Divide));
                share=CombineContents(new[]{held,liquid});
            }
            else
            {
                share=DivideContents(contents,ref spent);
                if(water+oil>0 && pieces.Length>0 && broth!=PortionContents.Empty)
                    liquid=DivideContents(broth,ref spentBroth);
            }

            decimal Flavor(string key,decimal total)
            {
                decimal free=total,tracked=0;
                if(measured)
                {
                    free=Math.Max(0,total-(contents.Material.AppliedTaste?.GetValueOrDefault(key)??0));
                    tracked=share.Material.AppliedTaste?.GetValueOrDefault(key)??0;
                }
                return Math.Min(total-allocated.GetValueOrDefault(key),
                    tracked+(byPiece!=null || weight==0?Divide(free):WeightedShare(free,w,weight)));
            }
            var flavor=index==populated-1?SubtractAmounts(tastes,allocated):
                tastes.ToDictionary(pair=>pair.Key,pair=>Flavor(pair.Key,pair.Value));
            Check.AddAmounts(allocated,flavor);
            if (populated>1 || division!=null)
            {
                share.Material.Division=division!.Child(populated,index,byPiece);
                var split = share.Material.Division;
                if (populated > 1 && (measured || contents.Material.OilCost > 0) && !split.Matches(share.PricedCost))
                    split.OilShareCost = share.PricedCost;
                split.BatchCalories=splitCalories;
            }
            string label=name=="汤面" && water<Pairings.SoupThreshold && DoughDishName()==name
                ?DoughDishAt(water)??name:name;
            result[index] = new FinishedPortion(label, dishScore, Integer(batchValue),
                temperature, share, flavor, names, pieces, water, oil, false, seasoningOnly)
                {
                    NativeSolutes = DrawSolutes(remaining, phase, water),
                    ScoreNotes = scoreNotes.Length == 0 ? Array.Empty<string>() : Array.AsReadOnly(scoreNotes)
                };
            phase -= water;
            if (pieces.Length>0)result[index].LiquidContents=liquid;
            oilOffset+=oil;
        }
        // The first serving always has contents, even when splitting one microliter.
        result[0].LooseItems=new Dictionary<int,string>(looseItems);
        looseItems.Clear();
        oreSlots.Clear();
        foreignTrace = false;
        if (irradiated || recordPlating)
            foreach (var portion in result)
                portion.ForServing(irradiated);

        Changed(order:true);
        Array.Clear(positions, 0, positions.Length);
        ingredientCount = 0;
        seasonings.Clear();
        StarterSlots=0;
        residues.Clear();
        tastes.Clear();
        solidTasteOnly = false;
        process.Clear();
        arranging=false;
        broth = PortionContents.Empty;
        solutes.Clear();
        DeductWater(WaterMicroliters);
        OilMicroliters = 0;
        OilTemperatureCelsius = thermal.AmbientCelsius;
        return Array.AsReadOnly(result);
    }

    private static decimal WeightedShare(decimal amount, decimal part, decimal total)
    {
        // Multiply before dividing to avoid repeatedly rounding ratios such as 1/3.
        if (part <= 1 || amount <= decimal.MaxValue / part)
            return amount * part / total;
        return amount * (part / total);
    }

    private static long SplitLiquid(long amount, int count, int index) =>
        amount / count + (index == 0 ? amount % count : 0);

    public bool CanAddFinishedPortion(FinishedPortion portion) =>
        portion != null && !portion.IsCharcoal && !portion.IsConsumed && !portion.IsEmpty && ingredientCount < IngredientCapacity &&
        portion.LooseItems.Count<=SeasoningCapacity-UsedSeasoningSlots &&
        (portion.LooseItems.Count==0 || !IsCovered) &&
        portion.WaterMicroliters + portion.OilMicroliters <= LiquidCapacityMicroliters - LiquidMicroliters;

    public IngredientPortion? AddFinishedPortion(FinishedPortion portion, double? temperatureCelsius = null,
        bool canTransfer = false, bool coldAssembly = false)
        => StagePortion(portion,temperatureCelsius,coldAssembly?"冷拼":"回锅");

    private IngredientPortion? StagePortion(FinishedPortion portion,double? temperatureCelsius,string operation)
    {
        if (portion == null)
            throw new ArgumentNullException(nameof(portion));
        if (!CanAddFinishedPortion(portion))
            return null;
        var material = portion.Contents.Material.Copy();
        if(operation=="回锅") material.ReheatCount = checked(material.ReheatCount + 1);
        var all = portion.Contents.WithMaterial(material,operation);
        bool carrier = portion.SolidAmount == 0 && portion.WaterMicroliters + portion.OilMicroliters > 0;
        var released = carrier ? all : portion.LiquidContents;
        var contents = carrier ? new PortionContents(material:new MaterialState { Division=material.Division }) :
            released == PortionContents.Empty ? all : SubtractContents(all, released);
        if (!carrier)
            contents.Material.ReleasedFood = false;
        var combined = broth;
        if (released != PortionContents.Empty)
        {
            var liquidMaterial = released.Material.Copy();
            liquidMaterial.ReheatCount = material.ReheatCount;
            liquidMaterial.IrradiationCount = material.IrradiationCount;
            liquidMaterial.FreezeCount = material.FreezeCount;
            liquidMaterial.ReleasedFood |= carrier;
            released = new PortionContents(released.Tags, released.Effects, released.Cost, released.Calories,
                released.Sources, all.WasIrradiated, all.ProcessingHistory, liquidMaterial);
            combined = CombineContents(new[] { broth, released });
        }
        double temperature = temperatureCelsius ?? portion.TemperatureCelsius;
        var (maturity, charring) = IngredientPortion.InheritedProgress(portion.Preparation);
        var result = InsertIngredient(portion.Name, CutLevel.Whole,
            CreateState(temperature, 0, maturity, charring),
            FoodThermalProfile.ForFood(portion.Name), contents, false, portion.RawTastes);
        MergeSolutes(portion.NativeSolutes);
        MixLiquid(LiquidKind.Water, portion.WaterMicroliters, temperature);
        MixLiquid(LiquidKind.Oil, portion.OilMicroliters, temperature);
        broth = combined;
        residues.UnionWith(portion.Tags.Keys.Where(IsResidue));
        result.IsLiquidCarrier = carrier;
        result.PreviousPreparation = portion.Preparation;
        result.IsPrepared = true;
        foreach (var pair in portion.LooseItems.OrderByDescending(x=>x.Key)) AddLooseItem(pair.Value);
        portion.IsConsumed = true;
        return result;
    }

    private PortionContents CurrentContents() => WithTraces(CombineContents(
        Ingredients.Select(ingredient => ingredient.Contents)
            .Concat(seasonings.Select(seasoning => new PortionContents(seasoning.Contents.Tags,
                seasoning.ActiveEffects, seasoning.Contents.Cost, seasoning.Contents.Calories, seasoning.Contents.Sources,
                seasoning.Contents.WasIrradiated, seasoning.Contents.ProcessingHistory, seasoning.Contents.Material)))
            .Append(ContentsWithStarterHistory()), process.Concat(Ingredients.SelectMany(i=>i.CurrentPreparation()).SelectMany(p=>p.Methods?.Order??new()).Select(m=>m switch
            { "热油炒"=>"翻炒", "贴底煎"=>"煎制", "加盖炖"=>"炖煮", "浸水煮"=>"水煮", _=>m }))));

    private static long SplitInteger(long amount, int count, int index) => amount / count + (index < amount % count ? 1 : 0);
    private static decimal SplitDecimal(decimal amount, int count, int index)
    {
        decimal share = amount / count;
        if (share * (count - 1) > amount)
            share = 0; // At decimal resolution only the last share can carry the residue.
        return index == count - 1 ? amount - share * (count - 1) : share;
    }

    private static PortionContents CombineContents(IEnumerable<PortionContents> portions,
        IEnumerable<string>? additionalProcessing = null)
    {
        var tags = new Dictionary<string, decimal>();
        var effects = new Dictionary<string, decimal>();
        var sources = new HashSet<string>();
        var processing = new HashSet<string>(additionalProcessing ?? Array.Empty<string>());
        decimal cost = 0;
        int calories = 0;
        var material = new MaterialState();
        bool irradiated = false;
        foreach (var portion in portions)
        {
            Check.AddAmounts(tags, portion.Tags);
            Check.AddAmounts(effects, portion.Effects);
            material.Merge(portion.Material);
            sources.UnionWith(portion.Sources);
            processing.UnionWith(portion.ProcessingHistory);
            cost += portion.Cost;
            calories = checked(calories + portion.Calories);
            irradiated |= portion.WasIrradiated;
        }
        return new PortionContents(tags, effects, cost, calories, sources, irradiated,
            processing.OrderBy(item => item, StringComparer.Ordinal), material);
    }

    private static PortionContents ScaleContents(PortionContents contents, decimal fraction) => new(
        ScaleAmounts(contents.Tags, fraction), ScaleAmounts(contents.Effects, fraction), contents.Cost * fraction,
        (int)(contents.Calories * fraction), contents.Sources, contents.WasIrradiated, contents.ProcessingHistory,
        contents.Material.Map(value => value * fraction));

    private static PortionContents SubtractContents(PortionContents original, PortionContents removed) => new(
        SubtractAmounts(original.Tags, removed.Tags), SubtractAmounts(original.Effects, removed.Effects),
        original.Cost - removed.Cost, original.Calories - removed.Calories,
        original.Sources.Where(name => !removed.Material.SourceAmounts.TryGetValue(name, out decimal taken)
            || original.Material.SourceAmounts.GetValueOrDefault(name) > taken),
        original.WasIrradiated, original.ProcessingHistory,
        RemainingMaterial(original.Material, removed.Material));

    private static MaterialState RemainingMaterial(MaterialState original, MaterialState removed)
    {
        var result = original.Copy();
        result.CharcoalCost -= removed.CharcoalCost;
        result.DebitSoup(removed);
        result.ReleasedFood = original.ReleasedFood;
        result.IngredientAmountsById = SubtractAmounts(original.IngredientAmountsById, removed.IngredientAmountsById);
        result.SourceAmounts = SubtractAmounts(original.SourceAmounts, removed.SourceAmounts);
        result.SolidTags = SubtractAmounts(original.SolidTags, removed.SolidTags);
        result.BoundLiquids = SubtractAmounts(original.BoundLiquids, removed.BoundLiquids);
        result.DrinkWeights = SubtractAmounts(original.DrinkWeights, removed.DrinkWeights);
        return result;
    }

    private static Dictionary<string, decimal> SubtractAmounts(IReadOnlyDictionary<string, decimal> original,
        IReadOnlyDictionary<string, decimal> removed) =>
        original.ToDictionary(pair => pair.Key,
            pair => pair.Value - (removed.TryGetValue(pair.Key, out decimal value) ? value : 0));
}

public sealed class CookingScoreMatch
{
    internal CookingScoreMatch(string rule, int points, params IngredientSlot[] slots)
    {
        Rule = rule;
        Points = points;
        Slots = Array.AsReadOnly(slots);
    }
    public string Rule { get; }
    public int Points { get; }
    // A score can be credited in several steps when split plates return.
    internal decimal Units { get; set; } = 1m;
    public IReadOnlyList<IngredientSlot> Slots { get; }
}

public sealed class CookingScoreDetails
{
    internal CookingScoreDetails(List<CookingScoreMatch> matches)
    {
        Matches = matches.AsReadOnly();
        Score = 100 + matches.Sum(match => match.Points);
    }
    public int Score { get; }
    public decimal Multiplier => CookingScore.Reward(Score).Multiplier;
    public string Comment => CookingScore.Reward(Score).Comment;
    public IReadOnlyList<CookingScoreMatch> Matches { get; }
}

