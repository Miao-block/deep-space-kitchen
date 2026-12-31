namespace ProbablyStolenCooking.Core;

public sealed class PanState
{
    public int[] OreSlots { get; set; } = Array.Empty<int>();
    public bool? ForeignTrace { get; set; }
    public Dictionary<int,string> LooseItems { get; set; } = new();
    public string[] Residues { get; set; } = Array.Empty<string>();
    public double? LayerWaterMilliliters { get; set; }
    public int? BoilingPotCapacityMilliliters { get; set; }
    public ThermalProfile? Thermal { get; set; }
    public decimal[]? NightFractions { get; set; }
    public long[]? NightMinimums { get; set; }
    public double BodyTemperature { get; set; }
    public double WaterTemperature { get; set; }
    public double OilTemperature { get; set; }
    public Dictionary<string,long> NativeSolutes { get; set; } = new();
    public long WaterMicroliters { get; set; }
    public long OilMicroliters { get; set; }
    public double PendingEvaporation { get; set; }
    public HeatLevel Heat { get; set; }
    public bool IsCovered { get; set; }
    public bool SolidTasteOnly { get; set; }
    public long? LastSettledNight { get; set; }
    public Dictionary<string, decimal> Tastes { get; set; } = new();
    public Dictionary<string, decimal> BrothTags { get; set; } = new();
    public Dictionary<string, decimal> BrothEffects { get; set; } = new();
    public decimal BrothCost { get; set; }
    public int BrothCalories { get; set; }
    public string[] BrothSources { get; set; } = Array.Empty<string>();
    public string[] BrothProcessing { get; set; } = Array.Empty<string>();
    public MaterialState? BrothMaterial { get; set; }
    public bool BrothIrradiated { get; set; }
    public string[] Processing { get; set; } = Array.Empty<string>();
    public FoodState?[] Positions { get; set; } = Array.Empty<FoodState?>();
    public int StarterSlots {get;set;}
    public bool ShouldSerializeStarterSlots()=>StarterSlots>0;
    public FoodState[] Seasonings { get; set; } = Array.Empty<FoodState>();
}

public sealed class FoodState
{
    public decimal[]? Distribution { get; set; }
    public bool ShouldSerializeDistribution()=>Distribution!=null;
    public FishFrame? Frame {get;set;}
    public CookingMethods? Methods { get; set; }
    public int Slot { get; set; }
    public string Name { get; set; } = "";
    public int Cut { get; set; }
    public double Temperature { get; set; }
    public double PeakTemperature { get; set; }
    public double Maturity { get; set; }
    public double Charring { get; set; }
    public decimal Cost { get; set; }
    public int Calories { get; set; }
    public MaterialState? Material { get; set; }
    public bool Irradiated { get; set; }
    public bool Transferable { get; set; }
    public bool TracksDoneness { get; set; }
    public double CharcoalSeconds { get; set; }
    public bool CharcoalReady { get; set; }
    public long ReleasableWater { get; set; }
    public long ReleasedWater { get; set; }
    public int ReleasedCalories { get; set; }
    public long ReleasableFat { get; set; }
    public long ReleasedFat { get; set; }
    public bool IsPrepared { get; set; }
    public bool IsLiquidCarrier { get; set; }
    // 旧档兼容。回锅只继承物料与实际加工状态。
    public int? PreviousScore { get; set; }
    public long? PreviousValue { get; set; }
    public CookedIngredientState[] PreviousPreparation { get; set; } = Array.Empty<CookedIngredientState>();
    public double? ReheatMaturity { get; set; }
    public double? ReheatCharring { get; set; }
    public double[] FoodThermal { get; set; } = Array.Empty<double>();
    public Dictionary<string, decimal> Tags { get; set; } = new();
    public Dictionary<string, decimal> Effects { get; set; } = new();
    public string[] Sources { get; set; } = Array.Empty<string>();
    public string[] Processing { get; set; } = Array.Empty<string>();
}

public sealed partial class Pan
{
    // Public snapshots can be stored, staged, or changed independently.
    public PanState CaptureState() => BuildState(false);

    // Only for the synchronous, converter-free pot tag writer. This state
    // borrows live material dictionaries until write returns. Never retain
    // it in a snapshot, deferred serializer or custom converter.
    internal void WriteImmediateState(Action<PanState> write) => write(BuildState(true));

    private PanState BuildState(bool immediate) => new()
    {
        LayerWaterMilliliters = LayerWaterMilliliters,
        BoilingPotCapacityMilliliters = Kind == PanKind.BoilingPot ? WaterCapacityMilliliters : null,
        Thermal = thermal.CopyValidated(),
        NightFractions = night.CaptureFractions(),
        NightMinimums = night.CaptureMinimums(),
        OreSlots = oreSlots.OrderBy(slot => slot).ToArray(), ForeignTrace = foreignTrace,
        LooseItems = new(looseItems), Residues = Residues.ToArray(),
        BodyTemperature = BodyTemperatureCelsius,
        WaterTemperature = WaterTemperatureCelsius,
        OilTemperature = OilTemperatureCelsius,
        NativeSolutes = new(solutes), WaterMicroliters = WaterMicroliters,
        OilMicroliters = OilMicroliters,
        PendingEvaporation = pendingEvaporationMicroliters,
        Heat = Heat,
        IsCovered = IsCovered,
        SolidTasteOnly = solidTasteOnly,
        LastSettledNight = LastSettledNight,
        Tastes = new(Tastes),
        BrothTags = new(broth.Tags),
        BrothEffects = new(broth.Effects),
        BrothCost = broth.Cost,
        BrothCalories = broth.Calories,
        BrothSources = broth.Sources.ToArray(),
        BrothProcessing = broth.ProcessingHistory.ToArray(),
        BrothIrradiated = broth.WasIrradiated, BrothMaterial = broth.Material.Copy(),
        Processing = ProcessingHistory.ToArray(),
        Positions = Positions.Select(item => item == null ? null : CaptureFood((int)item.Slot, item.Name,
            (int)item.Cut, item.Thermal, item.Contents, item.IsTransferable, true, item.FoodThermal,
            item.IsPrepared, item.PreviousPreparation,
            item.IsPrepared ? item.ReheatMaturity : null, item.IsPrepared ? item.ReheatCharring : null,
            item.CharcoalSeconds, item.CharcoalReady, item.IsLiquidCarrier,
            item.ReleasableWaterMicroliters, item.ReleasedWaterMicroliters,
            item.ReleasableFatMicroliters, item.ReleasedFatMicroliters, item.ReleasedCalories,item.Methods,item.Frame,immediate)).ToArray(),
        StarterSlots = StarterSlots,
        Seasonings = Seasonings.Select(item => {
            var food=CaptureFood(item.Slot, item.Name, 0, item.Thermal,item.Contents,false,item.TracksDoneness,immediate:immediate);
            food.Distribution=item.Distribution?.ToArray();
            return food;
        }).ToArray()
    };

    public static Pan RestoreState(PanKind kind, PanState state, ThermalProfile? thermal = null)
    {
        if (state == null)
            throw new ArgumentNullException(nameof(state));
        var pan = new Pan(kind, state.LayerWaterMilliliters, state.BoilingPotCapacityMilliliters,
            thermal ?? state.Thermal, RestoreNightProfile(state), state.LastSettledNight)
        {
            BodyTemperatureCelsius = Check.Temperature(state.BodyTemperature, nameof(state.BodyTemperature)),
            IsCovered = state.IsCovered,
            IsOnStove = false,
            Heat = state.Heat
        };
        if (state.WaterMicroliters < 0 || state.OilMicroliters < 0 ||
            state.WaterMicroliters > pan.LiquidCapacityMicroliters ||
            state.OilMicroliters > pan.LiquidCapacityMicroliters - state.WaterMicroliters ||
            state.StarterSlots<0 || state.StarterSlots>SeasoningCapacity-state.Seasonings.Length ||
            state.Positions.Length > IngredientCapacity || state.Seasonings.Length > SeasoningCapacity)
            throw new ArgumentException("Pan state exceeds its capacity.", nameof(state));
        pan.StarterSlots=state.StarterSlots;
        pan.solutes = ValidateSolutes(state.NativeSolutes, state.WaterMicroliters);
        pan.WaterMicroliters = state.WaterMicroliters;
        pan.OilMicroliters = state.OilMicroliters;
        pan.WaterTemperatureCelsius = Check.InRange(state.WaterTemperature, -273.15, 100, nameof(state.WaterTemperature));
        pan.OilTemperatureCelsius = Check.Temperature(state.OilTemperature, nameof(state.OilTemperature));
        pan.pendingEvaporationMicroliters = Check.InRange(state.PendingEvaporation, 0, 1, nameof(state.PendingEvaporation));
        pan.solidTasteOnly = state.SolidTasteOnly;
        Check.AddAmounts(pan.tastes, Check.Amounts(state.Tastes));
        pan.broth = new PortionContents(state.BrothTags, state.BrothEffects, state.BrothCost, state.BrothCalories,
            state.BrothSources, state.BrothIrradiated, state.BrothProcessing, state.BrothMaterial);
        pan.process.UnionWith(state.Processing.Select(Check.Name));
        for (int index = 0; index < state.Positions.Length; index++)
        {
            var food = state.Positions[index];
            if (food == null)
                continue;
            Check.InRange(food.Slot, 0, IngredientCapacity - 1, nameof(food.Slot));
            Check.InRange(food.Cut, 0, (int)CutLevel.VeryFinelyMinced, nameof(food.Cut));
            var slot = (IngredientSlot)food.Slot;
            if (pan.FindPosition(slot) >= 0)
                throw new ArgumentException("Duplicate ingredient slot.", nameof(state));
            pan.positions[index] = new IngredientPortion(slot, food.Name, (CutLevel)food.Cut,
                RestoreThermal(food), RestoreFoodThermal(food), RestoreContents(food), food.Transferable &&
                (!food.IsPrepared || SinglePreparedPiece(food.PreviousPreparation)))
            {
                IsPrepared = food.IsPrepared, IsLiquidCarrier = food.IsLiquidCarrier,
                PreviousPreparation = Array.AsReadOnly(food.PreviousPreparation.ToArray()),
                ReheatMaturity = RestoreReheatProgress(food.IsPrepared, food.ReheatMaturity, food.Maturity),
                ReheatCharring = RestoreReheatProgress(food.IsPrepared, food.ReheatCharring, food.Charring),
                ReleasableWaterMicroliters = Math.Max(0, food.ReleasableWater),
                Frame=food.Frame?.Copy(), Methods=food.Methods?.Copy()??new(),
                ReleasedCalories = Math.Max(0, food.ReleasedCalories),
                ReleasedWaterMicroliters = Math.Clamp(food.ReleasedWater, 0, Math.Max(0, food.ReleasableWater)),
                ReleasableFatMicroliters = Math.Max(0, food.ReleasableFat),
                ReleasedFatMicroliters = Math.Clamp(food.ReleasedFat, 0, Math.Max(0, food.ReleasableFat))
            };
            var restored = pan.positions[index]!;
            if (restored.IsLiquidCarrier && (!restored.IsPrepared || restored.SolidAmount != 0 ||
                restored.Cost != 0 || restored.Calories != 0 || restored.TagAmounts.Count != 0 || restored.Effects.Count != 0))
                throw new ArgumentException("Invalid carrier slot.", nameof(state));
            double elapsed = Check.InRange(food.CharcoalSeconds, 0, 86400, nameof(food.CharcoalSeconds));
            if (restored.CanCarbonize && restored.Thermal.Maturity == 100 && restored.Thermal.Charring == 100)
            {
                restored.CharcoalSeconds = Math.Min(elapsed, pan.thermal.CharcoalSeconds);
                restored.CharcoalReady = food.CharcoalReady && restored.CharcoalSeconds >= pan.thermal.CharcoalSeconds;
            }
            pan.ingredientCount++;
        }
        if (pan.positions.Skip(pan.PositionCount).Any(item => item != null))
            throw new ArgumentException("Ingredient outside active positions.", nameof(state));
        foreach (var seasoning in state.Seasonings)
        {
            if (seasoning.Slot is <1 or >SeasoningCapacity || pan.seasonings.Any(s=>s.Slot==seasoning.Slot))
                throw new ArgumentException("Invalid seasoning slot.", nameof(state));
            var part=new SeasoningPortion(seasoning.Slot,seasoning.Name,RestoreThermal(seasoning),
                seasoning.TracksDoneness,RestoreContents(seasoning,true)){Distribution=seasoning.Distribution?.ToArray()};
            if(part.Distribution is { } shares && (shares.Length!=IngredientCapacity+1 ||
                part.Contents.Material.AppliedTaste==null || part.Doses<=0 || part.TracksDoneness ||
                shares.Any(n=>n<0) || shares.Sum()>part.Doses+.000000000001m ||
                shares.Skip(1).Where((n,i)=>n>0 && pan.FindPosition((IngredientSlot)i)<0).Any()))
                throw new ArgumentException("Invalid seasoning distribution.",nameof(state));
            pan.seasonings.Add(part);
        }
        pan.RestoreLooseItems(state);
        return pan;
    }

    private static NightProfile? RestoreNightProfile(PanState state)
    {
        if (state.NightFractions == null && state.NightMinimums == null)
            return null;
        if (state.NightFractions?.Length != 3 || state.NightMinimums?.Length != 3)
            throw new ArgumentException("Night profile requires three heat settings.", nameof(state));
        return new NightProfile(state.NightFractions[0], state.NightFractions[1], state.NightFractions[2],
            state.NightMinimums[0], state.NightMinimums[1], state.NightMinimums[2]);
    }

    private static FoodState CaptureFood(int slot, string name, int cut, ThermalState thermal, PortionContents contents,
        bool transferable, bool tracks, FoodThermalProfile? food = null, bool isPrepared = false,
        IReadOnlyList<CookedIngredientState>? previousPreparation = null,
        double? reheatMaturity = null, double? reheatCharring = null,
        double charcoalSeconds = 0, bool charcoalReady = false, bool liquidCarrier = false,
        long releasableWater = 0, long releasedWater = 0, long releasableFat = 0, long releasedFat = 0, int releasedCalories = 0, CookingMethods? methods=null,FishFrame? frame=null,bool immediate=false) => new()
    {
        Frame=frame?.Copy(), Methods=methods?.Copy(), Slot = slot, Name = name, Cut = cut, Temperature = thermal.TemperatureCelsius,
        PeakTemperature = thermal.PeakTemperatureCelsius, Maturity = thermal.Maturity, Charring = thermal.Charring,
        Cost = contents.Cost, Calories = contents.Calories, Irradiated = contents.WasIrradiated,
        // Mapped shares, process metadata and monetary offsets retain their normal copy semantics.
        Material = immediate &&
            contents.Material is {ProcessShares:null, Infusion:null, Division:null, Pour:null, ReheatedCost:0, ValueLimit:0}
            ? contents.Material : contents.Material.Copy(),
        Transferable = transferable, TracksDoneness = tracks, Tags = new(contents.Tags), Effects = new(contents.Effects),
        Sources = contents.Sources.ToArray(), Processing = contents.ProcessingHistory.ToArray(),
        CharcoalSeconds = charcoalSeconds, CharcoalReady = charcoalReady, IsLiquidCarrier = liquidCarrier,
        ReleasableWater = releasableWater, ReleasedWater = releasedWater,
        ReleasableFat = releasableFat, ReleasedFat = releasedFat, ReleasedCalories = releasedCalories,
        IsPrepared = isPrepared,
        ReheatMaturity = reheatMaturity, ReheatCharring = reheatCharring,
        PreviousPreparation = previousPreparation?.ToArray() ?? Array.Empty<CookedIngredientState>(),
        FoodThermal = food == null ? Array.Empty<double>() : new[] { food.StartCelsius, food.StandardCelsius,
            food.StandardSeconds, food.CharStartCelsius, food.CharPointsPerDegreeSecond, food.MaxMaturityMultiplier }
    };

    private static FoodThermalProfile RestoreFoodThermal(FoodState food)
    {
        double[] profile = food.FoodThermal;
        return profile.Length == 6
            ? new FoodThermalProfile(profile[0], profile[1], profile[2], profile[3], profile[4], profile[5])
            : FoodThermalProfile.ForFood(food.Name);
    }

    private static ThermalState RestoreThermal(FoodState food)
    {
        var original = new ThermalState(food.Temperature, food.Maturity, food.Charring);
        var thermal = original;
        if (food.IsPrepared && (!food.ReheatMaturity.HasValue || !food.ReheatCharring.HasValue))
        {
            var (maturity, charring) = IngredientPortion.InheritedProgress(food.PreviousPreparation);
            // Older snapshots stored only the progress accumulated after re-entry.
            thermal = new ThermalState(food.Temperature,
                food.ReheatMaturity.HasValue ? original.Maturity : Math.Min(100, maturity + original.Maturity),
                food.ReheatCharring.HasValue ? original.Charring : Math.Min(100, charring + original.Charring));
        }
        thermal.ObserveHeat(Check.Temperature(food.PeakTemperature, nameof(food.PeakTemperature)));
        return thermal;
    }

    private static double RestoreReheatProgress(bool isPrepared, double? stored, double legacy) =>
        isPrepared ? Check.InRange(stored ?? legacy, 0, 100, nameof(stored)) : 0;

    private static PortionContents RestoreContents(FoodState food, bool seasoning = false)
    {
        var material = food.Material ?? (food.IsPrepared
            ? MaterialState.Legacy(food.PreviousPreparation, food.Tags)
            : new MaterialState { SourceAmounts = new() { [food.Name] = 1 }, SolidTags = seasoning ? new() : new(food.Tags) });
        if (food.IsPrepared && food.Material == null)
            material.ReheatCount = 1;
        return new(food.Tags, food.Effects, food.Cost, food.Calories, food.Sources,
            food.Irradiated, food.Processing, material);
    }
}

