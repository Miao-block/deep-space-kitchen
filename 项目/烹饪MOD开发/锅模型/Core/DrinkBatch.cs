namespace ProbablyStolenCooking.Core;

// An interval in the original ingredient and water costs. These two components
// use different rates. Never record a previous score, multiplier or sale value.
public struct PourRange
{
    public decimal From {get;set;}
    public decimal To {get;set;}
    public decimal WaterFrom {get;set;}
    public decimal WaterTo {get;set;}
    internal decimal Cost=>To-From+(WaterTo-WaterFrom);
}

public struct PourOffset
{
    public decimal BatchIngredients {get;set;}
    public decimal BatchWater {get;set;}
    public PourRange[] Ranges {get;set;}
    // The largest tank is 3 L (600 standard 5 mL pours). One ordinary tap
    // needs one interval. Adjacent portions collapse as soon as they rejoin.
    private const int Limit=640;
    internal bool Valid=>Ranges is {Length:>0 and <=Limit};
    internal PourOffset Copy()=>new(){BatchIngredients=BatchIngredients,BatchWater=BatchWater,
        Ranges=Ranges?.ToArray()??Array.Empty<PourRange>()};

    private static (decimal ingredients,decimal water) Amount(MaterialState material,decimal cost)
    {
        decimal priced=Math.Max(0,cost-material.CharcoalCost);
        decimal water=Math.Min(priced,material.DrinkWeights.GetValueOrDefault(DrinkBatch.WaterCostKey));
        return (priced-water,water);
    }

    // Cut the same raw intervals on the mixer and on a native bottle. A
    // selected set of non-adjacent cups keeps its holes on a second split.
    internal static (PourOffset? taken,PourOffset? left) Split(MaterialState source,decimal cost,
        MaterialState part,decimal partCost)
    {
        if(cost<=0)return (null,null);
        var (ingredients,water)=Amount(part,partCost);
        var (batch,baseWater)=Amount(source,cost);
        var cursor=source.Pour is {Valid:true} prior?prior:
            new PourOffset{BatchIngredients=batch,BatchWater=baseWater,
                Ranges=new[]{new PourRange{To=batch,WaterTo=baseWater}}};
        var taken=new List<PourRange>();
        var left=new List<PourRange>();
        foreach(var range in cursor.Ranges)
        {
            var a=range; var b=range;
            a.To=b.From=Math.Min(range.To,range.From+ingredients);
            a.WaterTo=b.WaterFrom=Math.Min(range.WaterTo,range.WaterFrom+water);
            ingredients=Math.Max(0,ingredients-(a.To-a.From));
            water=Math.Max(0,water-(a.WaterTo-a.WaterFrom));
            if(a.Cost>0)taken.Add(a);
            if(b.Cost>0)left.Add(b);
        }
        return (cursor.With(taken),cursor.With(left));
    }

    private PourOffset? With(List<PourRange> parts)=>parts.Count is 0 or >Limit ? null :
        new(){BatchIngredients=BatchIngredients,BatchWater=BatchWater,Ranges=parts.ToArray()};

    private static bool Meets(decimal left,decimal right)=>Math.Abs(left-right)<1e-18m;

    internal static PourOffset? Join(MaterialState a,decimal aCost,MaterialState b,decimal bCost)
    {
        if(aCost==0)return b.Pour;
        if(bCost==0)return a.Pour;
        if(a.ServingLot==null||a.ServingLot!=b.ServingLot||
            a.Pour is not {Valid:true} first || b.Pour is not {Valid:true} second ||
            first.BatchWater!=second.BatchWater || first.BatchIngredients!=second.BatchIngredients)return null;
        var ranges=new List<PourRange>();
        foreach(var next in first.Ranges.Concat(second.Ranges).OrderBy(r=>r.From+r.WaterFrom))
        {
            if(ranges.Count>0)
            {
                var end=ranges[^1];
                if(Meets(end.To,next.From)&&Meets(end.WaterTo,next.WaterFrom))
                {
                    end.To=next.To;
                    end.WaterTo=next.WaterTo;
                    ranges[^1]=end;
                    continue;
                }
                if(end.To>next.From||end.WaterTo>next.WaterFrom)return null;
            }
            ranges.Add(next);
        }
        return first.With(ranges);
    }
}

// First-pass tuning. Amount is in food equivalents, volumes are integral µL.
// Price and kcal follow extraction yield; independent weight accounts for residue mass.
public static class DrinkTuning
{
    public static string MilkTeaName(Func<string,bool> main)
    {
        string toppings=string.Concat(new[]{"珍珠","芋圆","椰果","爆爆珠"}.Where(main));
        return (toppings.Length==0?"小料":toppings)+"奶茶";
    }
    public const int FoodSlots = 6, ObjectSlots = 6, SeasoningSlots = 8;
    public const long DefaultCapacity = 3000000, DefaultYield = 100000, WaterPerPowder = 50000;
    public const decimal JuiceShare = 0.65m, JuiceMass = 0.35m, WaterCostPerLiter = 4m;
    public const decimal JuiceBonus = 0.1m, SevereDilution = 0.001m, Dilute = 0.01m;
    public static decimal PressBonus(int quality) => Math.Clamp(quality, -30, 30) / 100m;
    public const int MaxSediment = 64;
    public const int FullMixSeconds = 30, MainBonus = 10, JuiceScore = 10, DiversityPerSource = 3, MaxDiversity = 15;
    public const int PlainPenalty = 35, TracePenalty = 25, DilutePenalty = 10, HeavyPenalty = 25;
    public const int MeatPenalty=120, RotPenalty=150, ObjectPenalty=165, UnsafePenalty=200;
    public const decimal MaxTaste = 6.5m;
    // Premium cold blends. No unit price, number of copies or number of operations enters this bonus.
    public const decimal FruitMinimum = .35m, FullFruit = .50m, FullBlend = .99999m;
    public const decimal TasteMin = .5m, TasteMax = 1.75m, TasteRatio = .65m;
    public const int FruitBonus = 35, PairBonus = 40, BlendBonus = 35, ChillBonus = 35, BalanceBonus = 35;
    public const int ColdMin = 4, ColdMax = 15;
    public const int HotMin = 55, HotMax = 80;

    // Keep the mass ledger unrounded. Only a decimal division tail at an
    // otherwise exact threshold is noise (e.g. three successive thirds).
    internal static decimal Stable(decimal value)
    {
        decimal nearest=decimal.Round(value,12);
        return nearest!=0 && Math.Abs(nearest-value)<=1e-20m ? nearest : value;
    }
    public static decimal Ratio(decimal part,decimal whole) =>
        whole>0 ? Stable(part/whole) : 0;

}

public sealed class DrinkInput
{
    public DoughSource[]? RecipeSources {get;set;}
    public bool ShouldSerializeRecipeSources()=>RecipeSources is {Length:>0};
    public string Id { get; set; } = "";
    public string Token { get; set; } = "";
    public string Kind { get; set; } = "food";
    public string Name { get; set; } = "";
    public decimal Amount { get; set; } = 1;
    public decimal Cost { get; set; }
    public int Calories { get; set; }
    public double Temperature { get; set; } = 26;
    public double Maturity { get; set; }
    public double Charring { get; set; }
    public long Yield { get; set; }
    public Dictionary<string, decimal> Tags { get; set; } = new();
    public Dictionary<string, decimal> Tastes { get; set; } = new();
    public Dictionary<string, decimal> Effects { get; set; } = new();
    public MaterialState Material { get; set; } = new();
    public long Water { get; set; }
    public long Oil { get; set; }
    public Dictionary<string,long> Solutes { get; set; } = new();
    public string[] History { get; set; } = Array.Empty<string>();

    public string ResidueName()
    {
        if (Kind is "seasoning" or "powder") return Name;
        bool Has(params string[] keys)=>keys.Any(k=>Tags.GetValueOrDefault(k)>0 || Material.SolidTags.GetValueOrDefault(k)>0);
        if (Id=="coffee_bean" || (Material.SourceAmounts.Count<=1 &&
            (Has("咖啡豆","咖啡豆糊") || Material.SourceAmounts.ContainsKey("咖啡豆")))) return "咖啡渣";
        if (Id is "cooking_green_tea" or "cooking_black_tea" ||
            (Material.SourceAmounts.Count<=1 && (Has("茶","绿茶","红茶") || Material.SourceAmounts.ContainsKey("茶")))) return "茶叶渣";
        if (Has("工业","金属","塑料","线缆")) return "工业残渣";
        if (Kind=="object" || Has("异物")) return "杂物残渣";
        if (Has("腐烂","腐败","变质")) return "腐败残渣";
        if (Has("垃圾","饲料")) return "废料残渣";
        bool meat=Has("肉","内脏","鱼肉","鱼","血制品","碎肉","人肉","动物肉");
        bool fruit=Has("水果","营养果","苹果","浆果");
        bool plant=Has("蔬菜","叶菜","豆类","谷物","淀粉","菌类","草本","块茎") && !fruit;
        if (Material.SourceAmounts.Count(p=>p.Value>0)>1 || (meat && (fruit || plant))) return "混合残渣";
        if (meat) return "肉渣";
        if (fruit) return "果渣";
        if (plant) return "植物纤维";
        if (Has("乳制品")) return "乳渣";
        return "压榨残渣";
    }

    // MincerMachine emits both identifiers, the operation, and an extensive source ledger.
    // The object's display name can be changed by the vanilla labeler.
    internal bool IsMincerOutput()
    {
        if(Id!="cooking_pulp" || Amount<=0 || Cost<0 || Calories<0 || Yield!=0 ||
            !double.IsFinite(Temperature) || !double.IsFinite(Maturity) || !double.IsFinite(Charring) ||
            Water<0 || Oil<0 || Water>long.MaxValue-Oil || Solutes==null ||
            Solutes.Any(p=>p.Value<0 || p.Key is "water" or "fat" || !NativeLiquidProfiles.All.ContainsKey(p.Key)) ||
            Solutes.Sum(p=>(decimal)p.Value)>Water ||
            History==null || !History.Contains("绞馅") || Tags?.GetValueOrDefault("绞馅") is not >0 ||
            Tastes==null || Effects==null || Material?.SolidTags==null || Material.SourceAmounts==null || Material.DrinkWeights==null ||
            Material.IngredientAmountsById==null || Material.BoundLiquids==null ||
            !Material.SourceAmounts.Values.Any(v=>v>0) || Material.SourceAmounts.Values.Any(v=>v<0))return false;
        return Kind=="mince" && PulpAppearance.MinceName(this,false) is ("肉馅" or "混合馅料" or "菜馅" or "果泥") ||
            Kind=="residue" && Tags.GetValueOrDefault("异物")>0 && Tags.GetValueOrDefault("榨汁残渣")>0;
    }

    public bool CanFillSheet => Kind=="mince" && Amount>0 &&
        !Tags.ContainsKey("工业") && !Tags.ContainsKey("异物") && !Tags.ContainsKey("榨汁残渣");

    public bool Mince(int quality)
    {
        if(Kind!="food" || Amount<=0 || Water!=0 || Oil!=0 || Solutes.Count!=0 ||
           (RequiresGrinding && Id!="cooking_toasted_grub") || Tags.ContainsKey("绞馅") || Tags.ContainsKey("榨汁残渣"))return false;
        if(Material.SourceAmounts.Count==0)Material.SourceAmounts[Name]=Amount;
        Yield=0;
        FinishMincing(Name+"馅",false,quality);
        return true;
    }

    public void FinishMincing(string label,bool junk,int quality)
    {
        if(!junk)
        {
            var prior=Material.ProcessShares??new[]{new FoodProcessShare{Source=Name,Amount=Amount}};
            Material.ProcessShares=prior.Select(s=>s.After("绞馅")).ToArray();
        }
        Kind=junk?"residue":"mince";
        Name=label;
        if(junk)Tags["榨汁残渣"]=Math.Max(Amount,.01m);
        else Tags.Remove("榨汁残渣");
        Tags["绞馅"]=Math.Max(Amount,.01m);
        if(!junk)ApplyMinceQuality(quality);
        History=History.Append("绞馅").Distinct().ToArray();
    }

    public void ApplyMinceQuality(int quality)
    {
        if(!CanFillSheet)return;
        if(quality>=20)Tags["细馅"]=Amount;
        else if(quality<=-20)Tags["粗馅"]=Amount;
    }

    public static DrinkInput FromServing(FinishedPortion serving)
    {
        if (serving.IsConsumed || serving.IsEmpty) throw new ArgumentException(nameof(serving));
        var m = serving.Contents.Material.Copy();
        m.ProcessShares=serving.ProcessShares;
        // Capture each thermal state once. Re-mincing an unchanged portion
        // must not add another serving's worth of history.
        foreach (var group in serving.Preparation.GroupBy(piece=>
            $"@熟焦/{piece.Name}/{Math.Round(piece.Maturity)}/{Math.Round(piece.Charring)}"))
            m.DrinkWeights[group.Key] = Math.Max(m.DrinkWeights.GetValueOrDefault(group.Key),group.Sum(p=>p.Amount));
        return new DrinkInput
        {
            Name = serving.Name, Amount = serving.SolidAmount, Cost = serving.Cost, Calories = serving.Calories,
            RecipeSources=DoughSource.Combine(serving.Preparation.SelectMany(DoughSource.Read)),
            Temperature = serving.TemperatureCelsius, Material = m, Tags = new(serving.Tags),
            Tastes = new(serving.RawTastes), Effects = new(serving.Effects), Water = serving.WaterMicroliters,
            Oil = serving.OilMicroliters, Solutes = new(serving.NativeSolutes), History = serving.ProcessingHistory.ToArray(),
            Maturity = serving.SolidAmount > 0
                ? Math.Clamp(serving.Preparation.Sum(p=>p.Maturity*(double)p.Amount)/(double)serving.SolidAmount, 0, 100) : 0,
            Charring = serving.Preparation.Select(p=>p.Charring).DefaultIfEmpty().Max()
        };
    }

    internal static bool IsDrySnack(string id) =>
        id is "cooking_milk_block" or "cooking_algae_sheet" or "cooking_toasted_grub";

    public bool RequiresGrinding => Kind=="object" || Kind=="food" && !Tags.ContainsKey("榨汁残渣") && Water+Oil==0 &&
        Id is not ("cooking_green_tea" or "cooking_black_tea" or "cooking_milk_powder" or "cooking_tapioca_pearl") &&
        (IsDrySnack(Id) || Id is "cooking_fish_frame" or "cooking_malt_grain" or "coffee_bean" or "cooking_hot_grain" or "cooking_snack_bean" or "cooking_synthetic_flour"
            or "wine_yeast" or "wine_superyeast" or "wine_yeast_red" or "cooking_dry_noodle" or "industrial_fish_feed" or "gutterflow_pellet"
            or "cooking_gutter_fish_feed" or "cooking_crystal_honey_ant" or "cat_bar" or "li_eat_snackbar" or "cup_noodle"
            || Tags.ContainsKey("粉末") || Tags.ContainsKey("咖啡豆"));
    internal long JuiceVolume
    {
        get
        {
            if (Kind is "mince" or "residue" or "powder" || RequiresGrinding || Tags.ContainsKey("榨汁残渣") ||
                Id is PreserveBatch.Curd or "cooking_green_tea" or "cooking_black_tea" or "cooking_milk_powder" or "cooking_tapioca_pearl" ||
                Tags.ContainsKey("茶") || Tags.ContainsKey("乳粉") || Tags.ContainsKey("小料") || Tags.ContainsKey("珍珠")) return 0;
            if (Yield>0) return Yield;
            bool Has(params string[] keys) => keys.Any(Tags.ContainsKey);
            long ul = Id switch {
                "cooking_red_tomato"=>145000, "cooking_leaf_cabbage"=>85000, "cooking_tube_onion"=>35000,
                "cooking_stone_fruit"=>30000, "cooking_sugar_pod"=>55000, "cooking_starch_root"=>60000,
                "cooking_fat_paste"=>15000, "cooking_pectin_jam"=>25000, "cooking_vat_egg"=>65000,
                _ when Has("肉","鱼","内脏","血制品","蛋","鱼卵")=>40000,
                _ when Has("菌类","草本","发酵豆腐")=>45000,
                _ when Has("糊状","营养膏","谷物","苔藓","香辛料")=>20000,
                _ when Has("蔬菜","块茎")=>75000,
                _=>DrinkTuning.DefaultYield
            };
            return (long)decimal.Floor(Amount*ul);
        }
    }

    // Halve a real grinder output. Water, fat and native solutes use integral
    // microliters; distributing cumulative counts avoids an impossible brine
    // if several solutes have odd volumes. The original keeps the remainder.
    public DrinkInput SplitPatty()
    {
        if(Kind!="mince" || !IsMincerOutput() || Amount/2<=0)
            throw new InvalidOperationException("需要一份已经绞好的馅料");
        long oil=Oil;
        var input=Material;
        var tags=new Dictionary<string,decimal>(Tags);
        var cut=Split(.5m);
        cut.Water=Water/2;
        Water-=cut.Water;
        cut.Oil=Oil/2;
        Oil-=cut.Oil;
        cut.Solutes=new();
        long total=0;
        foreach(var (key,n) in Solutes.ToArray())
        {
            long share=(total+n)/2-total/2;
            if(share>0)cut.Solutes[key]=share;
            if(n==share)Solutes.Remove(key);
            else Solutes[key]-=share;
            total+=n;
        }
        if(oil>0 && input.BoundLiquids.GetValueOrDefault("fat")==0 && IngredientOrigin.Valid(input,oil))
        {
            IngredientOrigin.SplitOil(input,cut.Material,oil,0,cut.Oil,tags,cut.Tags);
            IngredientOrigin.SplitOil(input,Material,oil,cut.Oil,Oil,tags,Tags);
        }
        return cut;
    }

    internal DrinkInput Split(decimal fraction)
    {
        // Always retain the rounding tail with the original item.
        var part = (DrinkInput)MemberwiseClone();
        part.RecipeSources=RecipeSources?.Select(s=>s.With(s.Amount*fraction)).ToArray();
        RecipeSources=RecipeSources?.Select(s=>s.With(s.Amount-s.Amount*fraction)).ToArray();
        part.Amount *= fraction;
        part.Cost *= fraction;
        part.Calories = (int)(Calories * fraction);
        part.Yield = (long)(Yield * fraction);
        part.Material = Material.Map(x => x * fraction);
        Material = Material.Map(x => x - x * fraction);
        part.Tags = Take(Tags, fraction);
        part.Tastes = Take(Tastes, fraction);
        part.Effects = Take(Effects, fraction);
        Amount -= part.Amount;
        Cost -= part.Cost;
        Calories -= part.Calories;
        Yield -= part.Yield;
        return part;
    }

    internal static Dictionary<string,decimal> Take(Dictionary<string,decimal> source, decimal fraction) =>
        Take(source,n=>n*fraction);

    internal static Dictionary<string,decimal> Take(Dictionary<string,decimal> source, Func<decimal,decimal> share)
    {
        var part = new Dictionary<string,decimal>();
        foreach (var pair in source.ToArray())
        {
            decimal n = share(pair.Value);
            if (n > 0) part[pair.Key] = n;
            if (pair.Value == n) source.Remove(pair.Key);
            else source[pair.Key] = pair.Value - n;
        }
        return part;
    }
}

public sealed partial class Pan
{
    public IngredientPortion? AddPressResidue(DrinkInput part,CutLevel cut=default)
    {
        if(ingredientCount==IngredientCapacity || part.Amount<=0 || part.Kind is not ("residue" or "powder" or "seasoning" or "mince")) return null;
        bool pulp=part.Kind=="residue";
        bool mince=part.Kind=="mince";
        var tags=new Dictionary<string,decimal>(part.Tags);
        if (mince)
        {
            tags.Remove("榨汁残渣");
            tags["绞馅"]=part.Amount;
            if (cut==default) cut=CutLevel.VeryFinelyMinced;
        }
        else if (!pulp) tags["滤出余料"]=part.Amount;
        if(pulp)
        {
            tags=tags.Where(p=>p.Key is "异物" or "工业" or "腐烂" or "变质" or "腐败" or "垃圾" or "有毒"
                or "毒性" or "放射性" or "人肉味" or "过敏原" or "梦系" or "饲料").ToDictionary(p=>p.Key,p=>p.Value);
            tags["榨汁残渣"]=part.Amount;
            tags[part.Name]=part.Amount;
        }
        var material=part.Material.Copy();
        material.SolidTags=new(tags);
        if (mince) material.BindLiquid(part);
        material.DrinkWeights = material.DrinkWeights
            .Where(p=>p.Key.StartsWith("@熟焦/",StringComparison.Ordinal)).ToDictionary(p=>p.Key,p=>p.Value);
        var contents=new PortionContents(tags,part.Effects,part.Cost,part.Calories,material.SourceAmounts.Keys,
            processingHistory:part.History,material:material);
        var inserted=InsertIngredient(part.Name,cut,CreateState(part.Temperature,0,part.Maturity,part.Charring),
            FoodThermalProfile.ForFood(part.Name),contents,
            mince && part.IsMincerOutput() && part.History.Contains("压饼"),part.Tastes);
        if (inserted!=null && mince)
        {
            inserted.ScoreAmount=part.Amount;
            // The grinder keeps the label set of each real ingredient. Preserve it
            // across plating without adding slots or changing the mixture's heat.
            if (part.RecipeSources is {Length:>0} sources &&
                sources.All(s=>s is {Amount:>0,Tags:{Length:>0}} && s.Amount<=part.Amount) &&
                sources.Sum(s=>s.Amount)==part.Amount)
            {
                var process=tags.Keys.Where(k=>k is "绞馅" or "细馅" or "粗馅");
                inserted.PreviousPreparation=Array.AsReadOnly(sources.Select(s=>
                    new CookedIngredientState(string.IsNullOrWhiteSpace(s.Ingredient)?part.Name:s.Ingredient!,cut,part.Temperature,part.Maturity,part.Charring,
                        s.Amount,s.Tags.Intersect(tags.Keys).Union(process).ToArray())).ToArray());
            }
        }
        return inserted;
    }
}

// A milk cap is a subset of the same measured drink, not another serving.
// The existing material ledger scales these four weights on every pour.
public static class CupLayer
{
    private const string VolumeKey="@咸奶盖微升",MainKey="@奶盖主料",
        DairyKey="@奶盖乳量",MixKey="@奶盖原调制";

    public static decimal Volume(IReadOnlyDictionary<string,decimal> weights)=>weights.GetValueOrDefault(VolumeKey);
    public static bool Present(FinishedPortion drink)=>Volume(drink.Contents.Material.DrinkWeights)>0;
    internal static bool Tea(IReadOnlyDictionary<string,decimal> w) =>
        w.GetValueOrDefault("茶")>0 || w.GetValueOrDefault("绿茶")>0 ||
        w.GetValueOrDefault("红茶")>0 || w.GetValueOrDefault("茶底")>0;
    internal static bool CanWhip(DrinkBatch source)
    {
        var w=source.Material.DrinkWeights;
        return source.Volume>0 && source.MainAmount>0 && Volume(w)==0 && !Tea(w) &&
            w.GetValueOrDefault("乳制品")>=source.MainAmount/2 &&
            source.Tastes.GetValueOrDefault("咸味")>0 &&
            (w.GetValueOrDefault("@调料/食盐")>0 || w.GetValueOrDefault("@调料/钾盐")>0);
    }
    internal static bool Whip(DrinkBatch source)
    {
        if(!CanWhip(source))return false;
        var w=source.Material.DrinkWeights;
        w[VolumeKey]=source.Volume;
        w[MainKey]=source.MainAmount;
        w[DairyKey]=w["乳制品"];
        if(w.TryGetValue(DrinkBatch.MixKey,out var mixed) && mixed>0)w[MixKey]=mixed;
        w.Remove(DrinkBatch.MixKey);
        return true;
    }
    internal static bool Stir(Dictionary<string,decimal> w)
    {
        if(Volume(w)<=0)return false;
        // Leave a poorly stirred tea base at its actual mixing level.
        w[DrinkBatch.MixKey]=w.GetValueOrDefault(DrinkBatch.MixKey)+w.GetValueOrDefault(MixKey);
        w.Remove(VolumeKey);w.Remove(MainKey);w.Remove(DairyKey);w.Remove(MixKey);
        return true;
    }
    internal static decimal Milk(IReadOnlyDictionary<string,decimal> w) =>
        Math.Max(0,w.GetValueOrDefault("乳制品")-w.GetValueOrDefault(DairyKey));
    internal static decimal Base(decimal main,IReadOnlyDictionary<string,decimal> w) =>
        Math.Max(0,main-w.GetValueOrDefault(MainKey));
    public static decimal MilkFraction(FinishedPortion drink)
    {
        var w=drink.Contents.Material.DrinkWeights;
        return DrinkTuning.Ratio(Milk(w),Base(drink.DrinkMainAmount,w));
    }
}

public sealed class DrinkBatch
{
    internal const string FruitKey = "@水果汁微升";
    internal const string MainKey = "@主料";
    internal const string SolventKey = "@可溶剂";
    internal const string WaterKey = "@饮用水";
    internal const string WaterCostKey = "@水基成本";
    internal const string MixKey = "@调制程度";
    public long Capacity { get; set; } = DrinkTuning.DefaultCapacity;
    private double temperature = 26;
    [System.Runtime.Serialization.IgnoreDataMember]
    public (int Min,int Max) Limits => DrinkSense.Limits(Volume,OilVolume,Parts);
    public double Temperature
    {
        get { var bounds=Limits; return Math.Clamp(temperature,bounds.Min,bounds.Max); }
        set => temperature=value; // JSON may supply Parts after Temperature.
    }
    [System.Runtime.Serialization.IgnoreDataMember]
    public IReadOnlyDictionary<string,decimal> Flavor => DrinkSense.Flavor(Tastes,Parts,Material.DrinkWeights);
    public decimal Cost { get; set; }
    public int Calories { get; set; }
    // Fraction not yet debited at the current tap position. Integer kcal
    // stay in the tank until this and the next pour form a whole unit.
    public decimal CalorieCarry { get; set; }
    public List<DrinkInput> Foods { get; set; } = new();
    public List<DrinkInput> Objects { get; set; } = new();
    public List<DrinkInput> Seasonings { get; set; } = new();
    public List<DrinkInput> Sediment { get; set; } = new();
    public Dictionary<string,long> Parts { get; set; } = new();
    public Dictionary<string,decimal> Tastes { get; set; } = new();
    public Dictionary<string,decimal> Tags { get; set; } = new();
    public Dictionary<string,decimal> Effects { get; set; } = new();
    public MaterialState Material { get; set; } = new();
    public List<string> History { get; set; } = new();
    public long Volume => Parts.Values.Sum();
    public long OilVolume => Parts.GetValueOrDefault("fat");
    public long WaterVolume => Volume - OilVolume;
    public decimal MainAmount => Material.DrinkWeights.GetValueOrDefault(MainKey);
    public decimal Strength => DrinkTuning.Ratio(MainAmount * DrinkTuning.DefaultYield,Volume);

    public bool Add(DrinkInput input)
    {
        if (input == null || string.IsNullOrWhiteSpace(input.Name) || input.Cost < 0 || input.Calories < 0 ||
            input.Amount < 0 || input.Water < 0 || input.Oil < 0 || input.Yield < 0 ||
            Foods.Contains(input) || Objects.Contains(input) || Seasonings.Contains(input) || Sediment.Contains(input)) return false;
        var list = input.Kind switch
        {
            "object" when Objects.Count < DrinkTuning.ObjectSlots => Objects,
            "seasoning" when Seasonings.Count < DrinkTuning.SeasoningSlots => Seasonings,
            "mince" or "residue" when input.IsMincerOutput() && Foods.Count < DrinkTuning.FoodSlots => Foods,
            "food" or "powder" when Foods.Count < DrinkTuning.FoodSlots => Foods,
            "residue" when Sediment.Count < DrinkTuning.MaxSediment => Sediment,
            _ => null
        };
        if (list == null) return false;
        list.Add(input);
        return true;
    }

    // A dry cup topping joins this serving without remixing the mother
    // batch, adding solvent or replacing the existing degree of dispersion.
    internal bool AddCupTopping(DrinkInput input)
    {
        if(Volume<=0 || input.Kind!="food" || input.Amount<=0 ||
            input.Water!=0 || input.Oil!=0 || input.Tags.GetValueOrDefault("小料")<=0) return false;
        Extract(input,false,0,0);
        return true;
    }

    public DrinkInput? Scoop(int index)
    {
        if (index == -1) index = Sediment.Count > 0 ? 20 : 12;
        if (index < 0) return null;
        var (list,start) = index < 6 ? (Foods,0) : index < 12 ? (Objects,6) :
            index < 20 ? (Seasonings,12) : (Sediment,20);
        int slot=index-start;
        if (slot >= list.Count) return null;
        var result=list[slot];
        if(result.Token?.StartsWith("brew/",StringComparison.Ordinal)==true)result.Token="";
        list.RemoveAt(slot);
        return result;
    }

    public bool Process(string method, int seconds=5, int quality=0) =>
        ProcessPulse(method,seconds,quality,out _);

    internal bool ProcessPulse(string method,int seconds,int quality,out decimal previous)
    {
        previous=0;
        if (method == "filter") return Sediment.Count > 0 || Seasonings.Count > 0;
        if (method is not ("juice" or "manual" or "low" or "medium" or "high")) return false;
        bool juice = method == "juice";
        var inputs = (juice ? Foods.Concat(Objects) : Foods).ToArray();
        if (inputs.Length == 0 && Seasonings.Count == 0 && Volume == 0) return false;
        if (seconds<=0 || (!juice && Volume==0 && inputs.All(i=>i.Water+i.Oil==0))) return false;
        if (inputs.Any(i=>juice ? i.Kind is "powder" or "mince" || i.Tags.ContainsKey("榨汁残渣") : i.RequiresGrinding)) return false;
        var powders = Sediment.Concat(inputs).Where(i=>!juice && CanInfuse(i)).ToArray();
        if (!juice && inputs.Any(i=>i.Kind=="powder" || IsTeaLeaf(i)) && (Parts.GetValueOrDefault("water")<=0 ||
            Material.DrinkWeights.GetValueOrDefault(SolventKey)<1)) return false;
        decimal bonus = juice ? DrinkTuning.PressBonus(quality) : 0;
        // Recover extra moisture from fibre only. Never multiply existing liquid or re-press pulp.
        long Output(DrinkInput i) => !juice || i.JuiceVolume==0 ? 0 :
            Math.Max(1L,(long)decimal.Floor(i.JuiceVolume*(1m+bonus)));
        if (inputs.Sum(i => checked(Output(i) + i.Water + i.Oil)) > Capacity - Volume ||
            Sediment.Count + (juice ? inputs.Length : inputs.Count(i=>i.Kind=="powder" || IsTeaLeaf(i))+(powders.Length>0?1:0)) > DrinkTuning.MaxSediment) return false;
        bool pressing=juice && inputs.Any(i=>Output(i)>0);
        foreach (var input in inputs)
        {
            if (input.RequiresGrinding)
            {
                if (input.Kind=="object") input.Tags["异物"]=1;
                if (input.Material.SourceAmounts.Count==0) input.Material.SourceAmounts[input.Name]=input.Amount;
                input.Name=input.Kind=="object" ? (input.ResidueName()=="工业残渣" ? "工业碎粉" : "杂物碎粉") :
                    input.Id=="coffee_bean" || input.Tags.ContainsKey("咖啡豆") ? "咖啡粉" :
                    input.Name.EndsWith("粉",StringComparison.Ordinal) ? input.Name : input.Name+"粉";
                input.Tags["粉末"]=input.Amount;
                input.Kind="powder";
                input.Yield=0;
                Sediment.Add(input);
            }
            else if (input.Kind=="powder" || (!juice && IsTeaLeaf(input))) Sediment.Add(input);
            else Extract(input,juice,Output(input),bonus);
        }
        decimal solventBefore=Material.DrinkWeights.GetValueOrDefault(SolventKey);
        if (!juice) Infuse(powders);
        Foods.Clear();
        if (juice) Objects.Clear();
        Dissolve();
        string key = juice ? "榨汁" : "调制";
        if (Volume > 0 && (!juice || pressing) && !History.Contains(key)) History.Add(key);
        if (Volume>0 && !juice)
        {
            int speed=method switch { "low"=>2,"medium"=>3,"high"=>4,_=>1 };
            CupLayer.Stir(Material.DrinkWeights);
            // Mixing disperses the current ingredients. A pulse on plain water
            // cannot pre-mix the next addition or bypass a poor quality module.
            if (inputs.Length==0 && solventBefore==Material.DrinkWeights.GetValueOrDefault(SolventKey))
                previous=Material.DrinkWeights.GetValueOrDefault(MixKey);
            Material.DrinkWeights[MixKey]=MainAmount<=0 ? 0 :
                Math.Min(Volume,previous+Volume*(decimal)seconds*speed/DrinkTuning.FullMixSeconds);
        }
        return true;
    }

    private void Extract(DrinkInput original, bool juice, long yield, decimal bonus, bool freshInfusion=false)
    {

        decimal initial = original.Amount;
        if (original.Kind=="object") original.Tags["异物"]=1;
        var raw = new Dictionary<string,long>(original.Solutes);
        raw["water"] = checked(original.Water - raw.Values.Sum() + yield);
        raw["fat"] = original.Oil;
        if (original.Material.SourceAmounts.Count == 0 && initial > 0)
            original.Material.SourceAmounts[original.Name] = initial;
        if (initial > 0 && original.Material.SolidTags.Count == 0)
            foreach (var pair in original.Tags) original.Material.SolidTags[pair.Key] = Math.Min(initial,pair.Value);
        bool minced=original.IsMincerOutput();
        if (initial>0 && !freshInfusion && !minced && IsSpent(original))
        {
            var w=original.Material.DrinkWeights;
            w[MainKey]=w.GetValueOrDefault(MainKey)+initial;
            w["榨汁残渣"]=w.GetValueOrDefault("榨汁残渣")+initial;
        }
        else if (initial > 0)
        {
            var w = original.Material.DrinkWeights;
            w[MainKey] = w.GetValueOrDefault(MainKey) + initial;
            var solids=original.Material.SolidTags;
            if(minced)
            {
                // Physical tags and the material ledger describe the same ingredient mass.
                solids=new Dictionary<string,decimal>(solids);
                foreach(var pair in original.Tags)
                    solids[pair.Key]=Math.Max(solids.GetValueOrDefault(pair.Key),pair.Value);
                string marker=original.Kind=="residue"?"绞碎杂物":PulpAppearance.MinceName(original,false);
                solids[marker]=initial;
            }
            foreach (var pair in solids)
                w[pair.Key] = w.GetValueOrDefault(pair.Key) + Math.Min(initial,pair.Value);
            if (!solids.ContainsKey(original.Name))
                w[original.Name] = w.GetValueOrDefault(original.Name) + initial;
            if (!w.Keys.Any(k=>k.StartsWith("@熟焦/",StringComparison.Ordinal)))
                w[$"@熟焦/{original.Name}/{Math.Round(original.Maturity)}/{Math.Round(original.Charring)}"] = initial;
        }
        // Keep the main-material weights independent of kcal extraction.
        // A complete fruit contributes its full juice volume, even if most dry mass stays behind.
        var fruitAmount = new[] { "水果", "营养果", "苹果", "浆果" }
            .Max(tag=>original.Material.SolidTags.GetValueOrDefault(tag));
        var liquid = original;
        if (initial > 0 && juice)
        {
            decimal fraction = yield==0 ? 0 : DrinkTuning.JuiceShare + bonus;
            liquid = original.Split(fraction);
            original.Amount = initial * (yield==0 ? 1 : 1 - DrinkTuning.JuiceMass - bonus);
            original.Name = original.ResidueName();
            original.Kind = "residue";
            original.Id = "cooking_pulp";
            original.Token = "";
            original.Tags["榨汁残渣"] = original.Amount;
            original.Material.DrinkWeights.Clear();
            original.History=original.History.Append("压榨").Distinct().ToArray();
            original.Water = original.Oil = original.Yield = 0;
            original.Solutes = new();
            Sediment.Add(original);
        }
        if (juice && yield>0 && initial>0)
        {
            var weights=liquid.Material.DrinkWeights;
            weights[FruitKey]=weights.GetValueOrDefault(FruitKey)+yield*Math.Min(1m,fruitAmount/initial);
            weights[SolventKey]=weights.GetValueOrDefault(SolventKey)+yield;
        }
        if (raw.Values.Sum() > 0 || !juice)
        {
            MixParts(raw, liquid.Temperature);
            AddContent(liquid);
        }
    }

    internal bool HasPulp() => Material.DrinkWeights.GetValueOrDefault("榨汁残渣")>
        Material.DrinkWeights.GetValueOrDefault("绞碎杂物");

    internal static bool IsSpent(DrinkInput i) => i.Kind=="residue" || i.Tags.ContainsKey("榨汁残渣") ||
        i.History.Contains("浸泡萃取") || i.History.Contains("压榨");
    internal static bool IsTeaLeaf(DrinkInput i) => i.Kind!="mince" && !IsSpent(i) &&
        (i.Id is "cooking_green_tea" or "cooking_black_tea" || i.Tags.GetValueOrDefault("茶")>0 ||
         i.Tags.GetValueOrDefault("绿茶")>0 || i.Tags.GetValueOrDefault("红茶")>0);
    internal static bool CanInfuse(DrinkInput i) => !IsSpent(i) && (i.Kind=="powder" || IsTeaLeaf(i));

    // Solvent capacity, not physical volume, is spent. Leave both unused grounds and spent solids recoverable.
    private void Infuse(DrinkInput[] powders)
    {
        foreach(var powder in powders)
        {
            long available=Math.Min(Parts.GetValueOrDefault("water"),
                (long)decimal.Floor(Material.DrinkWeights.GetValueOrDefault(SolventKey)));
            if (available<=0) break;
            if (!CanInfuse(powder)) continue;
            bool hotTea=IsTeaLeaf(powder) && Temperature>=DrinkTuning.HotMin;
            long required=(long)decimal.Ceiling(powder.Amount*DrinkTuning.DefaultYield);
            if (required<=0) continue;
            long used=Math.Min(required,available);
            Material.DrinkWeights[SolventKey]-=used;
            var spent=powder.Split((decimal)used/required);
            if(powder.Amount<=0) Sediment.Remove(powder);
            decimal amount=spent.Amount;
            var extract=spent.Split(DrinkTuning.JuiceShare);
            extract.Tags.Remove("粉末");
            if (extract.Tags.ContainsKey("咖啡豆")) extract.Name="咖啡豆";
            if (!extract.History.Contains("浸泡萃取")) extract.History=extract.History.Append("浸泡萃取").ToArray();
            if (hotTea && !extract.History.Contains("热萃"))
                extract.History=extract.History.Append("热萃").ToArray();
            extract.Material.SolidTags.Clear();
            Extract(extract,false,0,0,freshInfusion:true);
            spent.Amount=amount*(1-DrinkTuning.JuiceMass);
            spent.Kind="residue";
            spent.Name=spent.ResidueName();
            spent.Id="cooking_pulp";
            spent.Tags["榨汁残渣"]=spent.Amount;
            spent.History=extract.History;
            KeepGrounds(powder,spent);
        }
    }

    // A token only ties the unused part of this dry dose to its own wet
    // grounds. Two identical packets, or grounds already taken, stay separate.
    internal static bool SameGrounds(DrinkInput a,DrinkInput b) =>
        a.Token?.StartsWith("brew/",StringComparison.Ordinal)==true && a.Token==b.Token;

    private void KeepGrounds(DrinkInput powder,DrinkInput spent)
    {
        var prior=Sediment.FirstOrDefault(r=>r.Kind=="residue" && SameGrounds(powder,r));
        if(prior==null)
        {
            if(powder.Amount>0 && powder.Kind=="powder" && powder.Token=="" &&
                powder.Water==0 && powder.Oil==0 && powder.Solutes.Count==0)
            {
                int n=1;
                while(Sediment.Any(i=>i.Token=="brew/"+n))n++;
                powder.Token=spent.Token="brew/"+n;
            }
            Sediment.Add(spent);
            return;
        }
        prior.Amount+=spent.Amount;
        prior.Cost+=spent.Cost;
        prior.Calories+=spent.Calories;
        prior.Yield+=spent.Yield;
        prior.Material.Merge(spent.Material);
        Check.AddAmounts(prior.Tags,spent.Tags);
        Check.AddAmounts(prior.Effects,spent.Effects);
        Check.AddAmounts(prior.Tastes,spent.Tastes);
        prior.History=prior.History.Union(spent.History).ToArray();
        if(spent.RecipeSources!=null)
            prior.RecipeSources=DoughSource.Combine((prior.RecipeSources??Array.Empty<DoughSource>()).Concat(spent.RecipeSources));
    }

    private void Dissolve()
    {
        foreach (var input in Seasonings.ToArray())
        {
            long available = Math.Min(Parts.GetValueOrDefault("water"),
                (long)decimal.Floor(Material.DrinkWeights.GetValueOrDefault(SolventKey)));
            if (available <= 0 || input.Amount <= 0) break;
            long required = (long)decimal.Ceiling(DrinkTuning.Stable(input.Amount * DrinkTuning.WaterPerPowder));
            long used = Math.Min(available, required);
            var part = input.Split((decimal)used / required);
            // Bound water remains visible to native containers, but cannot dissolve a second dose.
            Material.DrinkWeights[SolventKey] -= used;
            var label="@调料/"+input.Name;
            Material.DrinkWeights[label]=Material.DrinkWeights.GetValueOrDefault(label)+part.Amount;
            AddContent(part);
            if (input.Amount == 0) Seasonings.Remove(input);
        }
    }

    private void AddContent(DrinkInput i,bool pour=false)
    {
        var offset=pour?PourOffset.Join(Material,Cost,i.Material,i.Cost):null;
        Cost += i.Cost;
        CalorieCarry = 0;
        Calories = checked(Calories + i.Calories);
        Check.AddAmounts(Tags,i.Tags);
        Check.AddAmounts(Tastes,i.Tastes);
        Check.AddAmounts(Effects,i.Effects);
        Material.Merge(i.Material.Map(v=>v,true));
        Material.Pour=offset;
        foreach (var h in i.History) if (!History.Contains(h)) History.Add(h);
    }

    private void MixParts(IReadOnlyDictionary<string,long> parts, double temp)
    {
        long before=Volume, amount=parts.Values.Sum();
        if (amount<=0) return;
        CalorieCarry = 0;
        long oil=parts.GetValueOrDefault("fat");
        var limits=DrinkSense.Limits(amount,oil,parts);
        temp=Math.Clamp(temp,limits.Min,limits.Max);
        Temperature=(Temperature*before+temp*amount)/(before+amount);
        foreach (var pair in parts)
            if(pair.Value>0) Parts[pair.Key]=Parts.GetValueOrDefault(pair.Key)+pair.Value;
        temperature=Temperature;
    }

    public bool AddServing(FinishedPortion serving)
    {
        if (!serving.IsDrink || serving.IsConsumed || serving.IsEmpty || serving.SolidAmount>0 ||
            serving.WaterMicroliters+serving.OilMicroliters>Capacity-Volume) return false;
        var item=DrinkInput.FromServing(serving);
        var parts=new Dictionary<string,long>(item.Solutes);
        parts["water"]=item.Water-parts.Values.Sum();
        parts["fat"]=item.Oil;
        MixParts(parts,item.Temperature);
        AddContent(item,pour:true);
        serving.IsConsumed=true;
        return true;
    }

    internal static long ImpurityVolume(IReadOnlyDictionary<string,long> parts)
    {
        long impurities = 0;
        foreach (var p in parts)
            if (p.Value > 0 && NativeLiquidProfiles.All.TryGetValue(p.Key, out var info) && info.Category == "杂质")
                impurities += p.Value;
        return impurities;
    }

    internal static decimal WaterPurity(IReadOnlyDictionary<string,long> parts, decimal waterAdded, long waterVolume)
    {
        long impurities = ImpurityVolume(parts);
        if (impurities <= 0) return 1m;
        decimal denominator = waterAdded > 0 ? Math.Max(waterAdded, impurities) : Math.Max(waterVolume, impurities);
        return denominator > 0 ? Math.Clamp(1m - DrinkTuning.Ratio(impurities,denominator), 0m, 1m) : 0m;
    }

    internal static decimal RawWaterCost(IReadOnlyDictionary<string,long> parts)
    {
        long water = parts.GetValueOrDefault("water");
        if (water <= 0) return 0m;
        long aqueous = water + ImpurityVolume(parts);
        decimal purity = aqueous > 0 ? (decimal)water / aqueous : 0m;
        decimal pricePerLiter = purity >= 0.999m ? 80m
            : purity >= 0.990m ? 60m
            : purity >= 0.980m ? 40m
            : purity >= 0.960m ? 27m
            : purity >= 0.900m ? 10m
            : DrinkTuning.WaterCostPerLiter;
        return aqueous * pricePerLiter / 1000000m;
    }

    internal static void AddRawProperties(MaterialState m,IReadOnlyDictionary<string,long> parts,bool recordWaterCost = true)
    {
        // Fallback recipe metadata does not establish raw sensory provenance.
        if (recordWaterCost)
            foreach (var p in parts)
                if (p.Value > 0 && NativeLiquidProfiles.All.TryGetValue(p.Key,out var profile) && profile.Units > 0)
                {
                    var native = m.NativeTasteUl ??= new();
                    native[p.Key] = native.GetValueOrDefault(p.Key) + p.Value;
                }
        var w=m.DrinkWeights;
        long water = parts.GetValueOrDefault("water");
        w[SolventKey]=w.GetValueOrDefault(SolventKey)+water;
        if (water > 0)
        {
            long aqueous = water + ImpurityVolume(parts);
            w[WaterKey] = w.GetValueOrDefault(WaterKey) + aqueous;
            if (recordWaterCost)
                w[WaterCostKey] = w.GetValueOrDefault(WaterCostKey) + RawWaterCost(parts);
        }
        foreach (var p in parts)
        {
            if (p.Value<=0 || p.Key=="water" || !NativeLiquidProfiles.All.TryGetValue(p.Key,out var info)
                || info.Category is "杂质" or "工业" or "危险" or "杂物") continue;
            decimal main=(decimal)p.Value / DrinkTuning.DefaultYield;
            string tag=info.Name;
            w[MainKey]=w.GetValueOrDefault(MainKey)+main;
            w[tag]=w.GetValueOrDefault(tag)+main;
            m.SourceAmounts[tag]=m.SourceAmounts.GetValueOrDefault(tag)+main;
        }
    }

    public bool Receive(Dictionary<string,long> parts, double temperature, LiquidPortion? fromVessel = null)
    {
        if (parts.Any(p=>p.Value<0 || !NativeLiquidProfiles.All.ContainsKey(p.Key))) return false;
        long volume=parts.Values.Sum();
        if (volume<=0 || volume>Capacity-Volume || volume>int.MaxValue ||
            fromVessel!=null && fromVessel.TotalMicroliters!=volume) return false;
        Check.Temperature(temperature,nameof(temperature));
        if (fromVessel==null)
        {
            Material.Pour=null;
            AddRawProperties(Material,parts);
            Cost+=RawWaterCost(parts);
            Check.AddAmounts(Tastes,NativeLiquidProfiles.Tastes(parts.ToDictionary(p=>p.Key,p=>(int)p.Value)));
        }
        else
        {
            var m=fromVessel.Contents.Material.Copy();
            if (m.DrinkWeights.Count==0 && !fromVessel.Tags.ContainsKey("高汤"))
                AddRawProperties(m,parts,recordWaterCost: false);
            AddContent(new DrinkInput{Cost=fromVessel.Cost,Calories=fromVessel.Calories,
                Material=m,Tags=new(fromVessel.Tags),Effects=new(fromVessel.Effects),
                Tastes=new(fromVessel.Tastes),History=fromVessel.Contents.ProcessingHistory.ToArray()},pour:true);
        }
        MixParts(parts,temperature);
        return true;
    }

    internal static IEnumerable<KeyValuePair<string,decimal>> Toppings(IReadOnlyDictionary<string,decimal> weights) =>
        new[]{"珍珠","芋圆","椰果","爆爆珠"}.Select(k=>new KeyValuePair<string,decimal>(k,weights.GetValueOrDefault(k)))
            .Where(p=>p.Value>0).OrderByDescending(p=>p.Value);

    public string SuggestName() => RecipeName(MainAmount,Material.DrinkWeights,Material.SourceAmounts,Temperature,History);

    internal static string RecipeName(decimal mainAmount,IReadOnlyDictionary<string,decimal> weights,
        IReadOnlyDictionary<string,decimal> sources,double temperature,IReadOnlyList<string> history)
    {
        bool layer=CupLayer.Volume(weights)>0;
        if(layer)mainAmount=CupLayer.Base(mainAmount,weights);
        bool Main(string key)=>DrinkTuning.Ratio(key=="乳制品"?CupLayer.Milk(weights):weights.GetValueOrDefault(key),mainAmount)>=.25m;
        bool TeaMain(string key)=>DrinkTuning.Ratio(weights.GetValueOrDefault(key),mainAmount)>=.15m;
        bool Has(params string[] keys)=>keys.Any(Main);
        string tempPrefix = temperature >= DrinkTuning.HotMin ? "热" : temperature <= DrinkTuning.ColdMax ? "冰" : "";
        bool milk = Main("乳制品"), fruit = Has("水果","营养果","苹果","浆果"),
             tea = TeaMain("茶") || TeaMain("绿茶") || TeaMain("红茶") || TeaMain("茶底"), coffee = Has("咖啡豆","咖啡豆糊"),
             topped = DrinkTuning.Ratio(Math.Max(weights.GetValueOrDefault("小料"),Toppings(weights).Sum(p=>p.Value)),mainAmount)>=.25m;
        if (weights.GetValueOrDefault("绞碎杂物")>0) return "含碎屑的混合饮";
        if (coffee)
        {
            if (milk && fruit) return tempPrefix + "果奶咖";
            if (milk) return tempPrefix.Length > 0 ? tempPrefix + "拿铁" : "奶咖";
            if (fruit) return tempPrefix + "果咖";
            return tempPrefix.Length > 0 ? tempPrefix + "美式" : "咖啡";
        }
        if (tea)
        {
            if(layer)tempPrefix+="咸奶盖";
            if (milk && topped)
            {
                var portions=Toppings(weights).ToArray();
                var main=portions.Where(p=>Main(p.Key)).Select(p=>p.Key).ToArray();
                string topping=main.Length>0 ? string.Concat(main) : portions.Length switch
                {
                    2 => "双拼", >=3 => "多拼", _ => "小料"
                };
                return tempPrefix+topping+"奶茶";
            }
            if (milk) return tempPrefix + (TeaMain("红茶") ? "红茶奶茶" : TeaMain("绿茶") ? "绿茶奶茶" : "奶茶");
            if (fruit) return tempPrefix + "鲜果茶";
            return tempPrefix + (TeaMain("红茶") ? "红茶" : TeaMain("绿茶") ? "绿茶" : "茶饮");
        }
        if (Main("菜馅") && !fruit) return tempPrefix+"菜泥稠饮";
        string primary=string.Join("·",sources.Where(p=>p.Value>0 && Main(p.Key))
            .OrderByDescending(p=>p.Value).ThenBy(p=>p.Key,StringComparer.Ordinal).Take(2).Select(p=>p.Key));
        if(primary.Length==0) primary=mainAmount>0 ? "混合" : "调味";
        return tempPrefix+primary+(history.Contains("榨汁")?"汁":weights.ContainsKey("乳制品")?"奶饮":"饮料");
    }

    // Score one composition, once. Identical liquid has the same value after returning
    // through a mixer; operation history remains available to the label only.
    private (int Points,string[] Notes) SpecialtyBlend()
    {
        if(Volume<=0 || MainAmount<=0 || Fault.Penalty>0) return (0,Array.Empty<string>());
        var w=Material.DrinkWeights;
        decimal Share(params string[] keys)=>Math.Min(1,DrinkTuning.Ratio(keys.Max(k=>w.GetValueOrDefault(k)),MainAmount));
        decimal tea=Share("茶","绿茶","红茶","茶底"), milk=Share("乳制品"), coffee=Share("咖啡豆","咖啡豆糊");
        decimal fruit=Math.Min(1,DrinkTuning.Ratio(w.GetValueOrDefault(FruitKey),Volume));
        var flavor=Flavor;
        decimal Taste(string k)=>DrinkTuning.Ratio(flavor.GetValueOrDefault(k)*Pan.TasteWeightUnitMicroliters,Volume);
        decimal sweet=Taste("甜味"), sour=Taste("酸味"), aroma=Taste("果香"), cream=Taste("奶味");
        var notes=new List<string>();
        int points=0;
        void Award(string reason,int delta)
        {
            if(delta==0)return;
            points+=delta;
            notes.Add(reason+" "+(delta>0 ? "+" : "")+delta);
        }
        decimal off=Taste("下层区水味");
        decimal waterAdded=w.GetValueOrDefault(WaterKey);
        decimal waterPurity=WaterPurity(Parts,waterAdded,WaterVolume);
        if (waterPurity < 0.980m)
        {
            int waterPenalty = Math.Min(60, Math.Max(1,
                (int)decimal.Round((0.980m - waterPurity) * 600m, 0, MidpointRounding.AwayFromZero)));
            Award("水质杂味", -waterPenalty);
        }
        else if (off > 0.70m)
        {
            int waterPenalty = (int)Math.Min(60, decimal.Round((off - 0.70m) * 40m, 0, MidpointRounding.AwayFromZero));
            if (waterPenalty > 0) Award("水质杂味", -waterPenalty);
        }
        if (Strength<=DrinkTuning.Dilute || Share("榨汁残渣","菌类","脂肪","主食","糊状","蛋","葱","鱼卵")>0 ||
            flavor.Values.Any(n=>DrinkTuning.Ratio(n*Pan.TasteWeightUnitMicroliters,Volume)>DrinkTuning.MaxTaste))
            return (points,notes.ToArray());
        bool coffeeBase=coffee>=.2m, teaBase=tea>=.15m, fruitBase=fruit>=.2m;
        if (!coffeeBase && !teaBase && !fruitBase && milk<.15m) return (points,notes.ToArray());
        // A suspension or a blend of distinct bases needs dispersion. Water,
        // a plain infusion and a single pressed fruit require no mixing step.
        bool suspension=Share("乳粉","小料","芋圆","珍珠","椰果","爆爆珠")>0;
        int bases=(coffeeBase?1:0)+(teaBase?1:0)+(fruitBase?1:0)+(milk>=.15m?1:0);
        if(suspension || bases>1 || (fruitBase && Share("苹果")>=.2m && Share("营养果")>=.2m))
        {
            decimal mixed=Math.Clamp(DrinkTuning.Ratio(w.GetValueOrDefault(MixKey),Volume),0m,1m);
            Award("未调匀",-(int)decimal.Round((1-mixed)*(suspension||milk>=.15m?20:10),0,MidpointRounding.AwayFromZero));
        }
        bool servesHot=coffeeBase || teaBase || !fruitBase;
        decimal lower=Math.Min(sour,sweet), higher=Math.Max(sour,sweet);
        bool balanced=lower>=DrinkTuning.TasteMin && higher<=DrinkTuning.TasteMax &&
            lower>=higher*DrinkTuning.TasteRatio && off<.05m;
        bool premium=balanced && fruit>=DrinkTuning.FruitMinimum && !teaBase && !coffeeBase;
        // Only the serving temperature varies continuously. The finished
        // price still uses the same discrete reward table as every other dish.
        int Lerp(double from,double to,int a,int b) =>
            (int)Math.Round(a+(b-a)*Math.Clamp((Temperature-from)/(to-from),0,1),MidpointRounding.AwayFromZero);
        if(Temperature<DrinkTuning.ColdMin)
            Award("冷饮",Lerp(-7,DrinkTuning.ColdMin,0,premium ? DrinkTuning.ChillBonus : 8));
        else if(Temperature<26)
            Award("适温冷饮",Lerp(DrinkTuning.ColdMax,26,premium ? DrinkTuning.ChillBonus : 8,0));
        else if(Temperature>DrinkTuning.HotMax)
        {
            int heat=Lerp(DrinkTuning.HotMax,95,servesHot?10:-15,-28);
            Award(heat>0?"适温热饮":"入口过烫",heat);
        }
        else if(servesHot)
            Award("适温热饮",Lerp(35,DrinkTuning.HotMin,0,10));
        else Award("果香受热",Lerp(30,45,0,-15));

        if (waterPurity < 0.960m || off >= 1.50m) return (points,notes.ToArray());
        if (!premium && DrinkTuning.Ratio(waterAdded,Volume) >= .20m)
        {
            if (waterPurity >= 0.999m) Award("纯水甘冽", 12);
            else if (waterPurity >= 0.990m) Award("净水提鲜", 6);
        }
        bool topping=Share("小料","珍珠","芋圆","椰果","爆爆珠")>=.10m;
        if (coffeeBase || teaBase)
        {
            Award(coffeeBase?"咖啡香醇":"茶底醇香",coffeeBase?12:10);
            if (milk>=.2m) Award(coffeeBase?"奶咖顺滑":"茶乳均衡",9);
            else if(fruitBase) Award(coffeeBase?"果咖撞香":"果茶清韵",10);
            if (topping) Award("加料嚼劲",4);
            if(sweet>=.2m && sweet<=1.75m && cream>=.2m && cream<=1.75m &&
                Math.Min(cream,sweet)>=Math.Max(cream,sweet)*.4m) Award("乳甜协调",12);
        }
        else if(fruitBase)
        {
            if(fruit>=DrinkTuning.FullFruit) Award("原汁至少一半",premium ? DrinkTuning.FruitBonus : 6);
            decimal pair=Math.Max(Math.Min(Share("苹果"),Share("营养果")),Math.Min(Share("水果","营养果","苹果","浆果"),milk));
            if (pair>=.20m) Award("双主料均衡",premium && pair>=.30m ? DrinkTuning.PairBonus : 4);
            if(topping && milk>=.15m) Award("果乳小料",2);
            if(aroma>=.2m && cream>=.2m && sweet>=.2m &&
                Math.Min(aroma,cream)>=Math.Max(aroma,cream)*.4m && sweet<=1.75m)
                Award("果香奶甜协调",7);
            if (balanced) Award("酸甜协调",premium ? DrinkTuning.BalanceBonus : 8);
            if (premium && pair>=.25m && off==0) Award("果味清澈",DrinkTuning.BlendBonus);
        }
        if (sweet>2.5m || cream>2.5m) Award("甜腻",-18);
        return (points,notes.ToArray());
    }

    public int Score => BaseScore + SpecialtyBlend().Points;
    private (string Reason,int Penalty,string Comment) Fault => Review(Tags,Material.DrinkWeights,Effects,Parts);
    // One dominant defect. Actual meat in a beverage counts; a strained broth's 肉味 does not.
    internal static (string Reason,int Penalty,string Comment) Review(
        IReadOnlyDictionary<string,decimal> tags,IReadOnlyDictionary<string,decimal> weights,
        IReadOnlyDictionary<string,decimal> effects,IReadOnlyDictionary<string,long> parts)
    {
        bool Has(params string[] keys)=>keys.Any(k=>tags.GetValueOrDefault(k)>0 || weights.GetValueOrDefault(k)>0);
        if (Has("有毒","毒性","放射性","放射性调味盐") || effects.GetValueOrDefault("有毒")>0 ||
            effects.GetValueOrDefault("毒性")>0 || parts.Any(p=>p.Value>0 &&
                NativeLiquidProfiles.All.TryGetValue(p.Key,out var info) && info.Category is "工业" or "危险"))
            return ("有害成分",DrinkTuning.UnsafePenalty,"黑暗料理 · 这杯得贴危险品标签，吸管就免了。");
        if (Has("异物","工业","金属","塑料"))
            return ("异物入饮",DrinkTuning.ObjectPenalty,"黑暗料理 · 回收站按斤收，你倒好，按杯卖。");
        if (Has("腐烂","腐败","变质","垃圾","饲料"))
            return ("腐败或废料",DrinkTuning.RotPenalty,"黑暗料理 · 杯盖按紧点。里面有东西想出来。");
        if (Has("肉","内脏","鱼肉","鱼","血制品","碎肉","人肉","动物肉","水产","鱼卵"))
            return ("肉浆入饮",DrinkTuning.MeatPenalty,"黑暗料理 · 要的是一杯喝的，怎么还得给我配牙签？");
        return ("",0,"");
    }
    private int BaseScore => 100+ScoreParts(Volume,Strength,
        Material.SourceAmounts.Count(p=>p.Value>0),Material.DrinkWeights,Flavor,Fault).Sum(p=>p.Points);

    internal static IEnumerable<(string Reason,int Points)> ScoreParts(long volume,decimal strength,
        int sources,IReadOnlyDictionary<string,decimal> weights,IReadOnlyDictionary<string,decimal> tastes,(string Reason,int Penalty,string Comment) fault)
    {
        if (fault.Penalty>0) yield return (fault.Reason,-fault.Penalty);
        else if (strength>0 && volume>0)
        {
            bool Has(params string[] keys)=>keys.Any(k=>weights.GetValueOrDefault(k)>0);
            bool fruit=Has("水果","苹果","营养果","浆果"), milk=Has("乳制品"), coffee=Has("咖啡豆","咖啡豆糊"),
                 tea=Has("茶","绿茶","红茶");
            bool vegetables=Has("叶菜","蔬菜","草本"), savoury=Has("菌类","脂肪","主食","糊状","蛋","葱","鱼卵");
            bool clash=(savoury && (fruit || milk || coffee || tea)) ||
                tastes.GetValueOrDefault("鲜味")>0 && tastes.GetValueOrDefault("甜味")>0 && sources>=3;
            if (Has("榨汁残渣")) yield return ("残渣卡嗓",-55);
            else if (clash) yield return ("浓腻杂味压住主料",-38);
            else
            {
                if (DrinkTuning.Ratio(weights.GetValueOrDefault(FruitKey),volume)>=.2m || vegetables && strength>=.2m)
                    yield return ("原汁浓度",DrinkTuning.JuiceScore);
                if (sources>1 && strength>=.2m && (fruit || coffee || milk || tea || vegetables))
                    yield return ("主料充足",DrinkTuning.MainBonus);
                if (fruit || coffee || milk || tea || vegetables)
                    yield return (coffee ? "咖啡香" : tea && milk ? (CupLayer.Milk(weights)>0?"茶乳融合":"咸奶盖配茶") : tea && fruit ? "果茶清香" :
                        tea ? "茶香" : fruit && milk ? "果乳搭配" : fruit && vegetables ? "果蔬搭配" :
                        fruit ? "果香" : milk ? "乳香" : "草木清香",Math.Min(3,sources)*DrinkTuning.DiversityPerSource);
            }
            if(sources>4) yield return ("配料喧宾夺主",-Math.Min(30,(sources-4)*6));
        }
        yield return ("稀释",-(strength==0 ? DrinkTuning.PlainPenalty : strength<=DrinkTuning.SevereDilution ?
            DrinkTuning.TracePenalty : strength<=DrinkTuning.Dilute ? DrinkTuning.DilutePenalty : 0));
        yield return ("过重",volume>0 && tastes.Values.Any(n=>DrinkTuning.Ratio(n*Pan.TasteWeightUnitMicroliters,volume)>DrinkTuning.MaxTaste)
            ? -DrinkTuning.HeavyPenalty : 0);
    }

    public LiquidPortion? Withdraw(long amount)
    {
        long total=Volume;
        if (amount<=0 || amount>total) return null;
        double degrees=Temperature;
        decimal Share(decimal value)=>amount==total ? value : value*amount/total;
        var moved=new Dictionary<string,long>();
        long cumulative=0, drawn=0;
        foreach (var key in Parts.Keys.OrderBy(k=>k,StringComparer.Ordinal).ToArray())
        {
            cumulative+=Parts[key];
            long target=(long)decimal.Round((decimal)cumulative*amount/total,0,MidpointRounding.AwayFromZero);
            long n=target-drawn;
            drawn=target;
            if(n>0) moved[key]=n;
            Parts[key]-=n;
            if(Parts[key]==0) Parts.Remove(key);
        }
        long oil=moved.GetValueOrDefault("fat");
        moved.Remove("water");
        moved.Remove("fat");
        // Split once, carry the same lot through containers and the final
        // pour. Emptying the tank installs a fresh, unnumbered MaterialState.
        if(amount<total)Material.ServingLot??=Guid.NewGuid().ToString("N");
        var part=Material.Map(Share);
        var left=amount==total?new MaterialState():Material.Map(x=>x-Share(x));
        long fat=oil+Parts.GetValueOrDefault("fat");
        var originalTags=fat>0?new Dictionary<string,decimal>(Tags):null;
        var tags=DrinkInput.Take(Tags,Share);
        if(originalTags!=null)
        {
            IngredientOrigin.SplitOil(Material,part,fat,0,oil,originalTags,tags);
            if(amount!=total)IngredientOrigin.SplitOil(Material,left,fat,oil,fat-oil,originalTags,Tags);
        }
        var cost=fat>0?Share(Cost-Material.OilCost)+part.OilCost:Share(Cost);
        if(amount<total)(part.Pour,left.Pour)=PourOffset.Split(Material,Cost,part,cost);
        else part.Pour=Material.Pour;
        decimal carry=CalorieCarry is >=0 and <1 && Calories>0 ? CalorieCarry : 0;
        decimal exact=amount==total ? Calories : DrinkTuning.Stable(carry+Share(Calories-carry));
        var contents=new PortionContents(tags,DrinkInput.Take(Effects,Share),
            cost,(int)exact,part.SourceAmounts.Where(p=>p.Value>0).Select(p=>p.Key),
            part.IrradiationCount>0,History,part);
        Cost-=contents.Cost;
        Calories-=contents.Calories;
        CalorieCarry=exact-contents.Calories;
        Material=left;
        if(amount==total) History.Clear();
        return new LiquidPortion(amount-oil,oil,degrees,degrees,DrinkInput.Take(Tastes,Share),contents)
            {NativeSolutes=moved};
    }

    internal static long QuoteDrink(decimal cost,decimal waterCost,decimal multiplier,decimal juiceBonus,
        PourOffset? offset=null,int seal=0)
    {
        decimal waterMultiplier=multiplier<1 ? multiplier : 1+Math.Min(.15m,(multiplier-1)*.15m);
        decimal Raw(decimal ingredients,decimal water)=>ingredients*multiplier*juiceBonus+water*waterMultiplier;
        decimal Round(decimal value)=>decimal.Round(DrinkTuning.Stable(value),0,MidpointRounding.AwayFromZero);
        var value=Raw(cost-waterCost,waterCost);
        if(offset is not {Valid:true} start || Math.Abs(start.Ranges.Sum(r=>r.Cost)-cost)>1e-18m)
            return checked((long)ServingDivision.Seal(Round(value),seal));
        // The packager grades the contents once. Prorate the integer total
        // at this seal quality, never the price of the receiving bottle.
        var whole=Raw(start.BatchIngredients,start.BatchWater);
        if(whole<=0)return checked((long)ServingDivision.Seal(Round(value),seal));
        var sealedTotal=ServingDivision.Seal(Round(whole),seal);
        decimal At(decimal n)=>Round(seal==0?n:n/whole*sealedTotal);
        decimal price=0;
        foreach(var range in start.Ranges)
            price+=At(Raw(range.To,range.WaterTo))-At(Raw(range.From,range.WaterFrom));
        return checked((long)price);
    }

    public FinishedPortion? Fill(long microliters,string name="调制饮料")=>FillForSeal(microliters,name,0);

    internal FinishedPortion? FillForSeal(long microliters,string name,int seal)
    {
        if (string.IsNullOrWhiteSpace(name)) name=SuggestName();
        var blend=SpecialtyBlend();
        int score=BaseScore+blend.Points;
        decimal bonus=History.Contains("榨汁") && Fault.Penalty==0 && Strength>0 && score>=100 ? 1+DrinkTuning.JuiceBonus : 1;
        var result=Withdraw(microliters);
        if(result==null) return null;
        decimal mult=CookingScore.Reward(score).Multiplier;
        decimal waterCost=Math.Min(result.Contents.PricedCost,result.Contents.Material.DrinkWeights.GetValueOrDefault(WaterCostKey));
        long value=QuoteDrink(result.Contents.PricedCost,waterCost,mult,bonus,result.Contents.Material.Pour,seal);
        return new FinishedPortion(name,score,value,result.MixedTemperatureCelsius,result.Contents,result.Tastes,result.Contents.Sources,
            Array.Empty<CookedIngredientState>(),result.WaterMicroliters,result.OilMicroliters,false,false)
            {IsDrink=true,NativeSolutes=result.NativeSolutes,ScoreNotes=blend.Notes};
    }
}
