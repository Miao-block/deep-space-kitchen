using System.Collections.ObjectModel;

namespace ProbablyStolenCooking.Core;

public enum IngredientSlot { A, B, C, D, E, F }
public enum CutLevel { Whole, Quartered, RoughChopped, Chopped, FinelyChopped, Minced, VeryFinelyMinced }
public enum Doneness
{
    Raw, OneTenth, ThreeTenths, FiveTenths, SevenTenths, NineTenths,
    FullyCooked, PartlyCharred, Charred, Carbonized
}
public enum CharLevel { None, Light, Toasted, PartlyCharred, Charred, Carbonized }

public sealed class ThermalState
{
    internal ThermalState(double temperature, double maturity, double charring)
    {
        TemperatureCelsius = Check.Temperature(temperature, nameof(temperature));
        Maturity = Check.InRange(maturity, 0, 100, nameof(maturity));
        Charring = Check.InRange(charring, 0, 100, nameof(charring));
        PeakTemperatureCelsius = temperature;
    }

    public double TemperatureCelsius { get; private set; }
    public double PeakTemperatureCelsius { get; private set; }
    public double Maturity { get; private set; }
    public double Charring { get; private set; }

    public Doneness MaturityLevel => Maturity switch
    {
        >= 100 => Doneness.FullyCooked, >= 80 => Doneness.NineTenths,
        >= 60 => Doneness.SevenTenths, >= 40 => Doneness.FiveTenths,
        >= 20 => Doneness.ThreeTenths, > 0 => Doneness.OneTenth, _ => Doneness.Raw
    };

    public CharLevel CharLevel => Charring switch
    {
        >= 85 => CharLevel.Carbonized, >= 50 => CharLevel.Charred,
        >= 25 => CharLevel.PartlyCharred, >= 10 => CharLevel.Toasted,
        > 0 => CharLevel.Light, _ => CharLevel.None
    };

    public Doneness Doneness => CharLevel switch
    {
        CharLevel.Carbonized => Doneness.Carbonized, CharLevel.Charred => Doneness.Charred,
        CharLevel.PartlyCharred => Doneness.PartlyCharred, _ => MaturityLevel
    };

    public double DonenessProgress => Doneness switch
    {
        Doneness.Carbonized => 9, Doneness.Charred => 8 + (Charring - 50) / 35,
        Doneness.PartlyCharred => 7 + (Charring - 25) / 25,
        Doneness.FullyCooked => 6, Doneness.Raw => 0,
        _ => 1 + Maturity / 20
    };

    internal (double Maturity, double Charring) Advance(double target, double response, double seconds,
        FoodThermalProfile? food)
    {
        double previous = TemperatureCelsius;
        TemperatureCelsius = ThermalProfile.Approach(previous, target, response, seconds);
        PeakTemperatureCelsius = Math.Max(PeakTemperatureCelsius, TemperatureCelsius);
        if (food == null)
            return (0, 0);
        double midpoint = (previous + TemperatureCelsius) / 2;
        double maturity = food.MaturityPerSecond(midpoint) * seconds;
        double charring = food.CharringPerSecond(midpoint) * seconds;
        Maturity = Math.Min(100, Maturity + maturity);
        Charring = Math.Min(100, Charring + charring);
        return (maturity, charring);
    }

    // Overnight equilibration changes current temperature only. Keep the
    // highest temperature ever reached, as well as maturity and charring.
    internal void FromGrill(GrillFace a,GrillFace b)
    {
        TemperatureCelsius=(a.Temperature+b.Temperature)/2;
        ObserveHeat(Math.Max(a.Temperature,b.Temperature));
        Maturity=(a.Cook+b.Cook)/2;
        Charring=Math.Max(a.Char,b.Char);
    }

    internal void RestAt(double ambient)
    {
        TemperatureCelsius = ambient;
        ObserveHeat(ambient);
    }

    internal void Carbonize() => Charring = 100;
    internal void ObserveHeat(double temperature) => PeakTemperatureCelsius = Math.Max(PeakTemperatureCelsius, temperature);
}

// Older kitchen snapshots carry a redundant emoji selector after the trade mark.
// Leave other names, item identifiers and unrelated tags unchanged.
internal static class IngredientDisplay
{
    internal const string LegacyApple = "Earth™\uFE0F苹果";
    internal const string Apple = "Earth™苹果";
    internal static string Canonical(string name) => name == LegacyApple ? Apple : name;
    internal static string Checked(string name) => Canonical(Check.Name(name));
}

public sealed class FoodProcessShare
{
    public string Source { get; set; } = "";
    public decimal Amount { get; set; }
    public string[] Steps { get; set; } = Array.Empty<string>();
    internal string Key => Source.Length + ":" + Source + string.Join("/", Steps);
    internal FoodProcessShare Scale(decimal factor,decimal unit=1m) =>
        new(){Source=Source,Amount=Amount*factor/unit,Steps=Steps.ToArray()};
    internal FoodProcessShare After(string step) => new(){Source=Source,Amount=Amount,
        Steps=Steps.LastOrDefault()==step ? Steps.ToArray() : Steps.Append(step).ToArray()};
    internal static FoodProcessShare[] Combine(IEnumerable<FoodProcessShare> shares) =>
        shares.Where(s=>s.Amount>0).GroupBy(s=>s.Key,StringComparer.Ordinal).Select(g=>new FoodProcessShare {
            Source=g.First().Source,Amount=g.Sum(s=>s.Amount),Steps=g.First().Steps.ToArray()
        }).OrderBy(s=>s.Key,StringComparer.Ordinal).ToArray();
    internal static IEnumerable<FoodProcessShare> Read(CookedIngredientState piece)
    {
        if(piece.Dough?.ProcessPerUnit is {Length:>0} process)
        {
            // A new dough unit is the original recipe, not a rounded 1 / weight.
            // Older plates already store rates per single portion.
            decimal unit=piece.Dough.RecipeAmount>0 ? piece.Dough.RecipeAmount : 1m;
            return process.Select(s=>s.Scale(piece.Amount,unit));
        }
        return new[]{new FoodProcessShare {Source=piece.Name,Amount=piece.Amount,
            Steps=piece.Methods?.Order.ToArray()??Array.Empty<string>()}};
    }
}

public sealed class CookedIngredientState
{
    public CookedIngredientState(string name, CutLevel cut, double temperatureCelsius, double maturity, double charring, decimal amount,
        IReadOnlyList<string>? identityTags = null, DoughHeat? dough=null, GrillPiece? faces=null, CookingMethods? methods=null)
    {
        Name = IngredientDisplay.Checked(name);
        Check.InRange((int)cut, 0, (int)CutLevel.VeryFinelyMinced, nameof(cut));
        Cut = cut;
        TemperatureCelsius = Check.Temperature(temperatureCelsius, nameof(temperatureCelsius));
        Maturity = Check.InRange(maturity, 0, 100, nameof(maturity));
        Charring = Check.InRange(charring, 0, 100, nameof(charring));
        // Per-unit identity only. Flavours, effects and liquid remain in their shared pools.
        Dough=dough; Faces=faces; Methods=methods?.Copy();
        IdentityTags = identityTags == null ? null :
            Array.AsReadOnly(identityTags.Select(Check.Name).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Amount = amount >= 0 ? amount : throw new ArgumentOutOfRangeException(nameof(amount));
    }

    public string Name { get; }
    public CutLevel Cut { get; }
    public double TemperatureCelsius { get; }
    public double Maturity { get; }
    public double Charring { get; }
    public decimal Amount { get; }
    public DoughHeat? Dough {get;}
    public GrillPiece? Faces {get;}
    public CookingMethods? Methods {get;}
    public IReadOnlyList<string>? IdentityTags { get; }
    internal static IReadOnlyDictionary<string, string[]>? LegacyCatalog { get; set; }
    internal string? TagKey => IdentityTags == null ? null : string.Concat(IdentityTags.Select(x => x.Length + ":" + x));
}

public sealed class IngredientPortion
{
    internal IngredientPortion(IngredientSlot slot, string name, CutLevel cut, ThermalState thermal,
        FoodThermalProfile foodThermal, PortionContents contents, bool canTransfer)
    {
        Slot = slot;
        Name = IngredientDisplay.Checked(name);
        Cut = cut;
        Thermal = thermal;
        FoodThermal = foodThermal;
        Contents = contents;
        IsTransferable = canTransfer;
    }

    public IngredientSlot Slot { get; internal set; }
    public string Name { get; }
    public IReadOnlyList<string> Tags => Contents.Tags.Keys.ToArray();
    public IReadOnlyDictionary<string, decimal> TagAmounts => Contents.Tags;
    public IReadOnlyDictionary<string, decimal> Effects => Contents.Effects;
    public IReadOnlyList<string> Sources => Contents.Sources;
    public IReadOnlyList<string> ProcessingHistory => Contents.ProcessingHistory;
    public decimal Cost => Contents.Cost;
    public int Calories => Contents.Calories;
    public bool WasIrradiated => Contents.WasIrradiated;
    public bool IsTransferable { get; internal set; }
    public CutLevel Cut { get; internal set; }
    public ThermalState Thermal { get; }
    public FoodThermalProfile FoodThermal { get; }
    public bool IsPrepared { get; internal set; }
    public bool IsLiquidCarrier { get; internal set; }
    // Solid identity stays with the food even when some juice or aromatic
    // extract has already entered the liquid. The tag is persisted and split.
    public decimal SolidAmount => IsPrepared ? PreviousPreparation.Sum(p => p.Amount) :
        TagAmounts.TryGetValue("榨汁残渣",out var mass) ? mass :
        TagAmounts.TryGetValue("绞馅",out var mince) ? mince :
        TagAmounts.TryGetValue("滤出余料",out var rest) ? rest :
        Name=="管葱" && TagAmounts.TryGetValue("葱",out var onion) && onion is >0 and <1 ? onion : ScoreAmount;
    public FishFrame? Frame {get;set;}
    public CookingMethods Methods { get; internal set; } = new();
    public double CharcoalSeconds { get; internal set; }
    public bool CharcoalReady { get; internal set; }
    public long ReleasableWaterMicroliters { get; internal set; }
    public long ReleasedWaterMicroliters { get; internal set; }
    internal int ReleasedCalories { get; set; }
    public long ReleasableFatMicroliters { get; internal set; }
    public long ReleasedFatMicroliters { get; internal set; }
    internal bool CanCarbonize => !IsPrepared && !TagAmounts.ContainsKey("高汤") && Name != "汤底";
    internal decimal ScoreAmount { get; set; } = 1m;
    // Only the transient scoring view sets this. A compacted filling can
    // contain more ingredient units than its measured physical volume.
    internal decimal? PairingAmount { get; set; }
    public IReadOnlyList<CookedIngredientState> PreviousPreparation { get; internal set; } = Array.Empty<CookedIngredientState>();
    internal GrillPiece? PlatedFaces {get;set;}
    internal double ReheatMaturity { get; set; }
    internal double ReheatCharring { get; set; }
    internal PortionContents Contents { get; set; }

    internal static (double Maturity, double Charring) InheritedProgress(IReadOnlyList<CookedIngredientState> preparation)
    {
        // One prepared portion occupies one slot. Its indicator includes its least-cooked and most-charred components.
        var components = preparation.Where(piece => piece.Amount > 0).ToArray();
        return components.Length == 0 ? (0, 0) : (components.Min(piece => piece.Maturity), components.Max(piece => piece.Charring));
    }

    internal void Advance(double target, double response, double seconds)
    {
        var progress = Thermal.Advance(target, response, seconds, FoodThermal);
        if (IsPrepared)
        {
            ReheatMaturity = Math.Min(100, ReheatMaturity + progress.Maturity);
            ReheatCharring = Math.Min(100, ReheatCharring + progress.Charring);
        }
    }

    internal void Carbonize()
    {
        Thermal.Carbonize();
        if (IsPrepared)
            ReheatCharring = 100;
    }

    internal bool HasMincedSources=>!IsPrepared && PreviousPreparation.Count>0 && TagAmounts.ContainsKey("绞馅");

    internal IEnumerable<CookedIngredientState> CurrentPreparation()
    {
        if(HasMincedSources)
        {
            // One physical mass, so all of its stored ingredient identities acquire the
            // current cut, temperature, browning and cooking methods together.
            foreach(var piece in PreviousPreparation)
                yield return new CookedIngredientState(piece.Name,Cut,Thermal.TemperatureCelsius,Thermal.Maturity,
                    Thermal.Charring,piece.Amount,piece.IdentityTags,faces:PlatedFaces,methods:Methods);
            yield break;
        }
        if (!IsPrepared)
        {
            yield return new CookedIngredientState(Name, Cut, Thermal.TemperatureCelsius, Thermal.Maturity, Thermal.Charring, SolidAmount, Tags,faces:PlatedFaces, methods:Methods);
            yield break;
        }
        foreach (var piece in PreviousPreparation)
            yield return new CookedIngredientState(piece.Name, piece.Cut, Thermal.TemperatureCelsius,
                piece.Dough?.Cook ?? Math.Min(100, piece.Maturity + ReheatMaturity), Math.Min(100, piece.Charring + ReheatCharring), piece.Amount,
                piece.IdentityTags ?? LegacyTags(piece),piece.Dough,PlatedFaces??piece.Faces,piece.Methods);

        // Older saves stored tags on the whole dish. Only attribute unambiguous tags.
        IReadOnlyList<string> LegacyTags(CookedIngredientState part)
        {
            decimal total = SolidAmount;
            var catalog = CookedIngredientState.LegacyCatalog;
            bool Has(CookedIngredientState p, string tag) =>
                catalog != null && catalog.TryGetValue(p.Name, out var known)
                    ? known.Contains(tag) : p.Name.Contains(tag);
            return Contents.Material.SolidTags.Where(kv => kv.Value >= total || kv.Key == part.Name ||
                (Has(part, kv.Key) && PreviousPreparation.Where(p => Has(p, kv.Key))
                    .Sum(p => p.Amount) == kv.Value)).Select(kv => kv.Key).ToArray();
        }
    }
}

public sealed class SeasoningPortion
{
    internal SeasoningPortion(int slot, string name, ThermalState thermal, bool trackDoneness, PortionContents contents)
    {
        Slot = slot;
        Name = Check.Name(name);
        Thermal = thermal;
        TracksDoneness = trackDoneness;
        Contents = contents;
    }

    public int Slot { get; }
    public string Name { get; }
    public ThermalState Thermal { get; }
    public bool TracksDoneness { get; }
    internal decimal[]? Distribution { get; set; }
    public decimal Doses => Distribution==null?1:Contents.Material.SourceAmounts.GetValueOrDefault(Name);
    public decimal Attached => Distribution?.Skip(1).Sum()??0;
    // Each loose serving or split pack contributes only the quantity actually put in.
    public void RecordSalt(string itemId, decimal units)
    {
        if (units > 0 && itemId is "cooking_test_salt" or "cooking_potassium_salt")
            Contents.Material.AddedSaltUnits = units;
    }
    public bool IsDreamDust => Name is "梦尘" or "梦魇尘";
    public bool HasOverheated => IsDreamDust && Thermal.PeakTemperatureCelsius > 60;
    public IReadOnlyDictionary<string, decimal> ActiveEffects => HasOverheated ? PortionContents.Empty.Effects : Contents.Effects;
    internal PortionContents Contents { get; set; }
}

// Serializable data only. Live portions own a copy and snapshots cannot mutate them.
public sealed class MaterialState
{
    public FoodProcessShare[]? ProcessShares {get;set;}
    public bool ShouldSerializeProcessShares()=>ProcessShares is { Length:>0 };
    public decimal BoneTaste {get;set;}
    // Part of the pan's existing taste totals that belongs to this material.
    public OilInfusion? Infusion {get;set;}
    public bool ShouldSerializeInfusion()=>Infusion!=null;
    public Dictionary<string,decimal>? AppliedTaste {get;set;}
    public bool ShouldSerializeAppliedTaste()=>AppliedTaste is {Count:>0};
    public Dictionary<string, decimal> IngredientAmountsById { get; set; } = new();
    public Dictionary<string, decimal> SourceAmounts { get; set; } = new();
    public Dictionary<string, decimal> SolidTags { get; set; } = new();
    // Liquid trapped inside a filling, in µL by constituent. This is part
    // of the solid already, never additional pot liquid or a price multiplier.
    public Dictionary<string, decimal> BoundLiquids { get; set; } = new();

    internal void BindLiquid(DrinkInput input)
    {
        void Add(string key, long volume)
        {
            if (volume > 0) BoundLiquids[key] = BoundLiquids.GetValueOrDefault(key) + volume;
        }
        Add("water", input.Water - input.Solutes.Values.Sum());
        Add("fat", input.Oil);
        foreach (var pair in input.Solutes) Add(pair.Key, pair.Value);
    }

    // Amounts follow every split, including bottle transfers and soup.
    public Dictionary<string, decimal> DrinkWeights { get; set; } = new();
    // A short-lived provenance key for promotion credit when the tank is
    // split. Neither an ingredient nor part of a recipe / price signature.
    public string? ServingLot { get; set; }
    public bool ShouldSerializeServingLot()=>ServingLot!=null;
    // Only an identified drink pour has an offset. Ordinary processing and
    // arbitrary maps begin fresh; the liquid ledgers handle known transfers.
    public PourOffset? Pour {get;set;}
    public bool ShouldSerializePour()=>Pour.HasValue;
    public decimal CharcoalCost { get; set; }
    public decimal OreWaterUl { get; set; }
    public decimal FoodWaterUl { get; set; }
    // Nested subsets of FoodWaterUl. These figures never increase volume.
    public decimal FishWaterUl { get; set; }
    public decimal FineFishWaterUl { get; set; }
    public bool ShouldSerializeFishWaterUl()=>FishWaterUl>0;
    public bool ShouldSerializeFineFishWaterUl()=>FineFishWaterUl>0;
    // Already included in IngredientAmountsById, never additional mass or cost.
    public decimal FishExtract { get; set; }
    public decimal BoiledFishExtract { get; set; }
    public decimal RestedAcidity { get; set; }
    public bool ShouldSerializeRestedAcidity() => RestedAcidity > 0;
    public bool ShouldSerializeFishExtract() => FishExtract > 0;
    public bool ShouldSerializeBoiledFishExtract() => BoiledFishExtract > 0;
    public decimal DustUnits { get; set; }
    public decimal AddedSaltUnits { get; set; }
    public decimal OilCost { get; set; }
    public bool ForeignTrace { get; set; }

    // Microliters whose native sensory profile was actually added at intake.
    public Dictionary<string,decimal>? NativeTasteUl { get; set; }
    public bool ShouldSerializeNativeTasteUl() => NativeTasteUl is { Count: >0 };

    internal void DebitSoup(MaterialState moved)
    {
        if (NativeTasteUl != null && moved.NativeTasteUl != null)
            foreach (var p in moved.NativeTasteUl)
            {
                decimal left = NativeTasteUl.GetValueOrDefault(p.Key) - p.Value;
                if (left > 0) NativeTasteUl[p.Key] = left;
                else NativeTasteUl.Remove(p.Key);
            }
        if(moved.Infusion!=null)Infusion?.Debit(moved.Infusion);
        if(AppliedTaste!=null && moved.AppliedTaste!=null)
            foreach(var pair in moved.AppliedTaste)
            {
                decimal value=AppliedTaste.GetValueOrDefault(pair.Key)-pair.Value;
                if(value>0)AppliedTaste[pair.Key]=value;
                else AppliedTaste.Remove(pair.Key);
            }
        BoneTaste-=moved.BoneTaste;
        OreWaterUl -= moved.OreWaterUl;
        FoodWaterUl -= moved.FoodWaterUl;
        FishWaterUl -= moved.FishWaterUl;
        FineFishWaterUl -= moved.FineFishWaterUl;
        FishExtract -= moved.FishExtract;
        BoiledFishExtract -= moved.BoiledFishExtract;
        RestedAcidity -= moved.RestedAcidity;
        DustUnits -= moved.DustUnits;
        AddedSaltUnits -= moved.AddedSaltUnits;
        OilCost -= moved.OilCost;
    }
    // Copies retain the split position. Mapping or merging ingredients starts
    // a fresh batch. Never include a previous score, price or multiplier here.
    public ServingDivision? Division { get; set; }
    // 保留旧档字段，后续物料分配与定价均忽略旧的回锅限价。
    public decimal ReheatedCost { get; set; }
    public decimal ValueLimit { get; set; }
    public bool ReleasedFood { get; set; }
    public int IrradiationCount { get; set; }
    public int FreezeCount { get; set; }
    public int ReheatCount { get; set; }

    internal MaterialState Map(Func<decimal,decimal> convert, bool dissolve = false) => new()
    {
        ProcessShares=dissolve?null:ProcessShares?.Select(s=>new FoodProcessShare {
            Source=s.Source,Steps=s.Steps.ToArray(),Amount=convert(s.Amount)
        }).Where(s=>s.Amount>0).ToArray(),
        BoneTaste=convert(BoneTaste),
        Infusion=Infusion?.Map(convert),
        AppliedTaste=AppliedTaste?.ToDictionary(p=>p.Key,p=>convert(p.Value)),
        NativeTasteUl = NativeTasteUl?.ToDictionary(p => p.Key, p => convert(p.Value)),
        IngredientAmountsById = IngredientAmountsById.ToDictionary(x => x.Key, x => convert(x.Value)),
        SourceAmounts = SourceAmounts.ToDictionary(x => x.Key, x => convert(x.Value)),
        SolidTags = dissolve ? new() : SolidTags.ToDictionary(x => x.Key, x => convert(x.Value)),
        BoundLiquids = BoundLiquids.ToDictionary(x => x.Key, x => convert(x.Value)),
        DrinkWeights = DrinkWeights.ToDictionary(x => x.Key, x => convert(x.Value)),
        ServingLot = ServingLot,
        OreWaterUl = convert(OreWaterUl), FoodWaterUl = convert(FoodWaterUl),
        FishWaterUl = convert(FishWaterUl), FineFishWaterUl = convert(FineFishWaterUl),
        FishExtract = convert(FishExtract), BoiledFishExtract = convert(BoiledFishExtract),
        RestedAcidity = convert(RestedAcidity),
        DustUnits = convert(DustUnits), AddedSaltUnits = convert(AddedSaltUnits),
        OilCost = convert(OilCost), ForeignTrace = ForeignTrace,
        CharcoalCost = convert(CharcoalCost), ReleasedFood = ReleasedFood,
        IrradiationCount = IrradiationCount, FreezeCount = FreezeCount, ReheatCount = ReheatCount
    };

    internal MaterialState Copy()
    {
        var copy = Map(value => value);
        copy.Pour=Pour?.Copy();
        copy.Division = Division?.Copy();
        return copy;
    }

    internal void Merge(MaterialState incoming)
    {
        Division = null;
        Pour = null;
        if(incoming.ProcessShares is {Length:>0} shares)
            ProcessShares=FoodProcessShare.Combine((ProcessShares??Array.Empty<FoodProcessShare>()).Concat(shares));
        if (incoming.NativeTasteUl is { Count: >0 } native)
            Check.AddAmounts(NativeTasteUl ??= new(), native);
        Check.AddAmounts(BoundLiquids, incoming.BoundLiquids);
        Check.AddAmounts(DrinkWeights, incoming.DrinkWeights);
        ServingLot ??= incoming.ServingLot;
        CharcoalCost += incoming.CharcoalCost;
        OreWaterUl += incoming.OreWaterUl;
        FoodWaterUl += incoming.FoodWaterUl;
        FishWaterUl += incoming.FishWaterUl;
        FineFishWaterUl += incoming.FineFishWaterUl;
        FishExtract += incoming.FishExtract;
        BoiledFishExtract += incoming.BoiledFishExtract;
        RestedAcidity += incoming.RestedAcidity;
        DustUnits += incoming.DustUnits;
        AddedSaltUnits += incoming.AddedSaltUnits;
        OilCost += incoming.OilCost;
        ForeignTrace |= incoming.ForeignTrace;
        ReleasedFood |= incoming.ReleasedFood;
        BoneTaste+=incoming.BoneTaste;
        if(incoming.Infusion!=null)(Infusion??=new OilInfusion()).Add(incoming.Infusion);
        if(incoming.AppliedTaste is {Count:>0} carried)Check.AddAmounts(AppliedTaste??=new(),carried);
        Check.AddAmounts(IngredientAmountsById, incoming.IngredientAmountsById);
        Check.AddAmounts(SourceAmounts, incoming.SourceAmounts);
        Check.AddAmounts(SolidTags, incoming.SolidTags);
        IrradiationCount = Math.Max(IrradiationCount, incoming.IrradiationCount);
        FreezeCount = Math.Max(FreezeCount, incoming.FreezeCount);
        ReheatCount = Math.Max(ReheatCount, incoming.ReheatCount);
    }

    internal static MaterialState Legacy(IEnumerable<CookedIngredientState> preparation,
        IReadOnlyDictionary<string,decimal> tags)
    {
        var result = new MaterialState();
        foreach (var piece in preparation)
            result.SourceAmounts[piece.Name] = result.SourceAmounts.GetValueOrDefault(piece.Name) + piece.Amount;
        decimal amount = result.SourceAmounts.Values.Sum();
        if (amount > 0)
            result.SolidTags = tags.ToDictionary(x => x.Key, x => Math.Min(x.Value, amount));
        return result;
    }
}

internal sealed class PortionContents
{
    internal static PortionContents Empty { get; } = new();
    internal PortionContents(IReadOnlyDictionary<string, decimal>? tags = null,
        IReadOnlyDictionary<string, decimal>? effects = null, decimal cost = 0, int calories = 0,
        IEnumerable<string>? sources = null, bool wasIrradiated = false, IEnumerable<string>? processingHistory = null, MaterialState? material = null)
    {
        if (cost < 0)
            throw new ArgumentOutOfRangeException(nameof(cost));
        if (calories < 0)
            throw new ArgumentOutOfRangeException(nameof(calories));
        Tags = Check.Amounts(tags);
        Effects = Check.Amounts(effects);
        Cost = cost;
        Calories = calories;
        Sources = Array.AsReadOnly(sources?.Select(IngredientDisplay.Checked).Distinct().ToArray() ?? Array.Empty<string>());
        Material = material?.Copy() ?? new MaterialState();
        if (Material.OreWaterUl < 0 || Material.FoodWaterUl < 0 || Material.AddedSaltUnits < 0 ||
            Material.FishWaterUl < 0 || Material.FineFishWaterUl < 0 ||
            Material.FineFishWaterUl > Material.FishWaterUl || Material.FishWaterUl > Material.FoodWaterUl ||
            Material.FishExtract < 0 || Material.BoiledFishExtract < 0 || Material.RestedAcidity < 0 ||
            Material.DustUnits < 0 || Material.OilCost < 0 || Material.CharcoalCost < 0 || Material.ReheatedCost < 0 || Material.ValueLimit < 0)
            throw new ArgumentOutOfRangeException(nameof(material));
        if (Material.IrradiationCount < 0 || Material.ReheatCount < 0 || Material.FreezeCount < 0)
            throw new ArgumentOutOfRangeException(nameof(material));
        Material.SourceAmounts = new(Check.Amounts(Material.SourceAmounts));
        // A re-cooked dish can contain both spellings. Keep the whole amount.
        if (Material.SourceAmounts.TryGetValue(IngredientDisplay.LegacyApple, out var legacyAmount))
        {
            Material.SourceAmounts.Remove(IngredientDisplay.LegacyApple);
            Material.SourceAmounts[IngredientDisplay.Apple] =
                Material.SourceAmounts.GetValueOrDefault(IngredientDisplay.Apple) + legacyAmount;
        }
        if(Material.AppliedTaste!=null)Material.AppliedTaste=new(Check.Amounts(Material.AppliedTaste));
        Material.SolidTags = new(Check.Amounts(Material.SolidTags));
        Material.BoundLiquids = new(Check.Amounts(Material.BoundLiquids));
        Material.DrinkWeights = new(Check.Amounts(Material.DrinkWeights));
        if (wasIrradiated)
            Material.IrradiationCount = Math.Max(1, Material.IrradiationCount);
        WasIrradiated = Material.IrradiationCount > 0;
        ProcessingHistory = Array.AsReadOnly(processingHistory?.Select(Check.Name).Distinct().ToArray() ?? Array.Empty<string>());
    }

    internal IReadOnlyDictionary<string, decimal> Tags { get; }
    internal IReadOnlyDictionary<string, decimal> Effects { get; }
    internal decimal Cost { get; }
    internal decimal PricedCost => Math.Max(0, Cost - Material.CharcoalCost);
    internal int Calories { get; }
    internal IReadOnlyList<string> Sources { get; }
    internal MaterialState Material { get; }
    internal PortionContents WithMaterial(MaterialState material, string step) =>
        new(Tags, Effects, Cost, Calories, Sources, WasIrradiated, ProcessingHistory.Append(step), material);
    internal bool WasIrradiated { get; }
    internal IReadOnlyList<string> ProcessingHistory { get; }
}

internal static class Check
{
    internal static string Name(string value) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("A name is required.", nameof(value)) : value;

    internal static double Temperature(double value, string name) => InRange(value, -273.15, 1000, name);

    internal static double InRange(double value, double minimum, double maximum, string name) =>
        double.IsNaN(value) || double.IsInfinity(value) || value < minimum || value > maximum
            ? throw new ArgumentOutOfRangeException(name)
            : value;

    internal static IReadOnlyDictionary<string, decimal> Amounts(IReadOnlyDictionary<string, decimal>? source)
    {
        var copy = new Dictionary<string, decimal>();
        if (source != null)
            foreach (var pair in source)
            {
                if (pair.Value < 0)
                    throw new ArgumentOutOfRangeException(nameof(source));
                if (pair.Value > 0)
                    copy.Add(Name(pair.Key), pair.Value);
            }
        return new ReadOnlyDictionary<string, decimal>(copy);
    }

    internal static void AddAmounts(Dictionary<string, decimal> target, IReadOnlyDictionary<string, decimal> incoming)
    {
        foreach (var pair in incoming)
            target[pair.Key] = target.TryGetValue(pair.Key, out decimal prior) ? prior + pair.Value : pair.Value;
    }
}

