namespace ProbablyStolenCooking.Core;

public enum LiquidKind { Water, Oil }
public enum LiquidTool { Pour, Ladle }

public readonly struct LayerCoverage
{
    internal LayerCoverage(double water, double oil)
    {
        Water = water;
        Oil = oil;
        double total = water + oil;
        Air = Math.Max(0, 1 - total);
        double scale = total == 0 ? 0 : Math.Min(2, 1 / total);
        WaterContact = water * scale;
        OilContact = oil * scale;
    }

    public double Water { get; }
    public double Oil { get; }
    public double Air { get; }
    public double WaterContact { get; }
    public double OilContact { get; }
}

public sealed class LiquidPortion
{
    public IReadOnlyDictionary<string,long> NativeSolutes { get; internal set; } = new Dictionary<string,long>();
    internal LiquidPortion(long water, long oil, double waterTemperature, double oilTemperature,
        IReadOnlyDictionary<string, decimal> tastes, PortionContents contents)
    {
        WaterMicroliters = water;
        OilMicroliters = oil;
        WaterTemperatureCelsius = waterTemperature;
        OilTemperatureCelsius = oilTemperature;
        Tastes = Check.Amounts(tastes);
        Contents = contents;
    }

    public long WaterMicroliters { get; }
    public long OilMicroliters { get; }
    public long TotalMicroliters => WaterMicroliters + OilMicroliters;
    public double WaterTemperatureCelsius { get; }
    public double OilTemperatureCelsius { get; }
    public double MixedTemperatureCelsius =>
        (WaterMicroliters * WaterTemperatureCelsius + OilMicroliters * OilTemperatureCelsius) / TotalMicroliters;
    public IReadOnlyDictionary<string, decimal> Tastes { get; }
    public IReadOnlyDictionary<string, decimal> Tags => Contents.Tags;
    public IReadOnlyDictionary<string, decimal> Effects => Contents.Effects;
    public decimal Cost => Contents.Cost;
    public MaterialState CaptureMaterial() => Contents.Material.Copy();
    public int Calories => Contents.Calories;
    internal PortionContents Contents { get; }
    internal bool IsConsumed { get; set; }
}

public sealed partial class Pan
{
    private double pendingEvaporationMicroliters;
    private PortionContents broth = PortionContents.Empty;

    public long WaterMicroliters { get; private set; }
    public long OilMicroliters { get; private set; }
    public long LiquidMicroliters => WaterMicroliters + OilMicroliters;
    public int WaterMilliliters => (int)(WaterMicroliters / 1000);
    public double WaterTemperatureCelsius { get; private set; }
    public double OilTemperatureCelsius { get; private set; }
    public double WaterWallWeight => WallWeight(LiquidKind.Water);
    public double OilWallWeight => WallWeight(LiquidKind.Oil);
    public IReadOnlyDictionary<string, decimal> BrothTags => broth.Tags;
    public IReadOnlyDictionary<string, decimal> BrothEffects => broth.Effects;
    public int SubmergedLayerCount => Enumerable.Range(0, PositionCount)
        .Count(index => positions[index] != null && GetCoverage(index).Water >= 1);

    /// <summary>True when water geometrically covers the entire occupied layer.</summary>
    public bool IsSubmerged(IngredientSlot slot)
    {
        int index = FindPosition(slot);
        return index >= 0 && GetCoverage(index).Water >= 1;
    }

    /// <summary>True when the water heat-transfer weight reaches one.</summary>
    public bool HasFullWaterContact(IngredientSlot slot)
    {
        int index = FindPosition(slot);
        return index >= 0 && GetCoverage(index).WaterContact >= 1;
    }

    public LayerCoverage GetCoverage(int position)
    {
        Check.InRange(position, 0, IngredientCapacity - 1, nameof(position));
        return new LayerCoverage(Coverage(position, 0, WaterMicroliters), Coverage(position, WaterMicroliters, LiquidMicroliters));
    }

    private double Coverage(int position, long lowMicroliters, long highMicroliters)
    {
        // Convert the liquid boundaries to layer heights without rounding individual layer volumes to whole microliters.
        double low = lowMicroliters / layerMicroliters;
        double high = highMicroliters / layerMicroliters;
        return Math.Max(0, Math.Min(position + 1, high) - Math.Max(position, low));
    }

    private double WallWeight(LiquidKind kind)
    {
        double sum = 0;
        long start = kind == LiquidKind.Water ? 0 : WaterMicroliters;
        long end = kind == LiquidKind.Water ? WaterMicroliters : LiquidMicroliters;
        for (int index = 0; index < wallWeights.Count; index++)
            sum += wallWeights[index] * Coverage(index, start, end);
        return sum;
    }

    public bool TryPourWater(int milliliters, double? temperatureCelsius = null) =>
        TryPourLiquid(LiquidKind.Water, milliliters * 1000L, temperatureCelsius);

    public bool TryPourLiquid(LiquidKind kind, long microliters, double? temperatureCelsius = null,
        IReadOnlyDictionary<string, decimal>? tastes = null)
    {
        Check.InRange((int)kind, 0, 1, nameof(kind));
        ValidateLiquidAmount(microliters);
        double temperature = Check.Temperature(temperatureCelsius ?? thermal.AmbientCelsius, nameof(temperatureCelsius));
        if (microliters > LiquidCapacityMicroliters - LiquidMicroliters)
            return false;
        var incomingTastes = Check.Amounts(tastes);
        MixLiquid(kind, microliters, temperature);
        if(kind==LiquidKind.Oil && temperature>=120)BloomChili(poured:true);
        solidTasteOnly = false;
        Check.AddAmounts(this.tastes, incomingTastes);
        return true;
    }

    public bool TryRemoveWater(int milliliters, out double temperatureCelsius)
    {
        long amount = milliliters * 1000L;
        ValidateLiquidAmount(amount);
        temperatureCelsius = default;
        if (amount > WaterMicroliters)
            return false;
        temperatureCelsius = Withdraw(amount, 0).WaterTemperatureCelsius;
        return true;
    }

    public bool TryTakeLiquid(long microliters, LiquidTool tool, out LiquidPortion? portion)
    {
        ValidateLiquidAmount(microliters);
        Check.InRange((int)tool, 0, 1, nameof(tool));
        portion = null;
        if (microliters > LiquidMicroliters)
            return false;
        long oil = tool == LiquidTool.Pour ? Math.Min(OilMicroliters, microliters)
            : (long)((decimal)microliters * OilMicroliters / LiquidMicroliters);
        portion = Withdraw(microliters - oil, oil);
        return true;
    }

    public bool TryTransferLiquid(Pan destination, long microliters, LiquidTool tool)
    {
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));
        ValidateLiquidAmount(microliters);
        Check.InRange((int)tool, 0, 1, nameof(tool));
        return !ReferenceEquals(this, destination)
            && microliters <= destination.LiquidCapacityMicroliters - destination.LiquidMicroliters
            && TryTakeLiquid(microliters, tool, out var liquid)
            && destination.TryReceiveLiquid(liquid!);
    }

    public bool TryReceiveLiquid(LiquidPortion portion)
    {
        if (portion == null)
            throw new ArgumentNullException(nameof(portion));
        if (portion.IsConsumed || portion.TotalMicroliters > LiquidCapacityMicroliters - LiquidMicroliters)
            return false;
        MixLiquid(LiquidKind.Water, portion.WaterMicroliters, portion.WaterTemperatureCelsius);
        MixLiquid(LiquidKind.Oil, portion.OilMicroliters, portion.OilTemperatureCelsius);
        if(portion.OilMicroliters>0 && portion.OilTemperatureCelsius>=120)BloomChili(poured:true);
        MergeSolutes(portion.NativeSolutes);
        Check.AddAmounts(tastes, portion.Tastes);
        broth = CombineContents(new[] { broth, portion.Contents });
        residues.UnionWith(portion.Tags.Keys.Where(IsResidue));
        solidTasteOnly = false;
        portion.IsConsumed = true;
        return true;
    }

    private static void ValidateLiquidAmount(long amount)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
    }

    private LiquidPortion Withdraw(long water, long oil)
    {
        Changed();
        long total = water + oil;
        var moved = solidTasteOnly ? new Dictionary<string, decimal>()
            : TakeTasteShare((decimal)total / TasteWeightUnitMicroliters / TotalTasteWeight);
        var movedBroth = Soup.Share(broth, WaterMicroliters, OilMicroliters, water, oil);
        if(movedBroth.Material.BoneTaste>0)
        {
            decimal fresh=Math.Min(movedBroth.Material.BoneTaste,tastes.GetValueOrDefault("鲜味"));
            moved["鲜味"]=moved.GetValueOrDefault("鲜味")+fresh;
            tastes["鲜味"]-=fresh;
        }
        broth = total == LiquidMicroliters ? PortionContents.Empty : SubtractContents(broth, movedBroth);
        if (water > 0) movedBroth = WithTraces(WithDissolvedIngredients(movedBroth, water));
        movedBroth=MoveDoses(movedBroth,null,water,oil);
        DebitFlavor(moved,movedBroth.Material);
        var portion = new LiquidPortion(water, oil, WaterTemperatureCelsius, OilTemperatureCelsius, moved, movedBroth)
            { NativeSolutes = DrawSolutes(solutes, WaterMicroliters, water) };
        DeductWater(water);
        OilMicroliters -= oil;
        if (OilMicroliters == 0)
            OilTemperatureCelsius = thermal.AmbientCelsius;
        if (LiquidMicroliters == 0)
        {
            int before = ingredientCount;
            for (int index = 0; index < positions.Length; index++)
            {
                if (positions[index]?.IsLiquidCarrier != true)
                    continue;
                positions[index] = null;
                ingredientCount--;
            }
            if (ingredientCount != before)
                PackDown();
            if (!CanFinish)
                process.Clear();
        }
        ClearTracesIfEmpty();
        return portion;
    }

    private void MixLiquid(LiquidKind kind, long amount, double incoming)
    {
        Changed();
        if (amount == 0)
            return;
        if (kind == LiquidKind.Water)
        {
            WaterTemperatureCelsius = WeightedTemperature(WaterMicroliters, WaterTemperatureCelsius, amount, Math.Min(100, incoming));
            WaterMicroliters += amount;
        }
        else
        {
            OilTemperatureCelsius = WeightedTemperature(OilMicroliters, OilTemperatureCelsius, amount, incoming);
            OilMicroliters += amount;
        }
    }

    private static double WeightedTemperature(long currentVolume, double current, long incomingVolume, double incoming) =>
        (current * currentVolume + incoming * incomingVolume) / (currentVolume + incomingVolume);

    private void DeductWater(long amount)
    {
        WaterMicroliters -= amount;
        if (WaterMicroliters == 0)
        {
            WaterTemperatureCelsius = thermal.AmbientCelsius;
            pendingEvaporationMicroliters = 0;
        }
    }

    // Only the vessel losing its final free water gets this event. A basket
    // has no water to begin with; draining liquid by hand is not boiling dry.
    internal bool BoiledDry => FreeWater==0 && OilMicroliters==0 &&
        (process.Contains("沸干") || process.Contains("过夜烧干"));

    private void ApplyEvaporation(double excessEnergy)
    {
        if (excessEnergy <= 0 || WaterMicroliters == 0)
            return;
        double escapes = IsCovered && !ventedBasket ? 1 - thermal.LidCondensationFraction : 1;
        pendingEvaporationMicroliters += excessEnergy * 1000 / thermal.WaterLatentHeatPerMilliliter * escapes;
        long amount = (long)Math.Min(FreeWater, Math.Floor(pendingEvaporationMicroliters));
        pendingEvaporationMicroliters = amount == FreeWater ? 0 : pendingEvaporationMicroliters - amount;
        Soup.Evaporate(broth, WaterMicroliters, amount);
        DeductWater(amount);
        if (amount>0 && FreeWater==0 && OilMicroliters==0 && ingredientCount>0 &&
            Kind is PanKind.StewPot or PanKind.BoilingPot) process.Add("沸干");
        if (FreeWater == 0 && ingredientCount == 0 && HasBroth)
            CreateSoupBase(BrothContents(), 100);
        ClearTracesIfEmpty();
    }
}

