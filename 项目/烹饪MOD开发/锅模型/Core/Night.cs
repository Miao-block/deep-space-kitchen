namespace ProbablyStolenCooking.Core;

public enum NightOutcome { AlreadySettled, Unchanged, Carbonized, Broth, SoupBase }

public sealed class NightProfile
{
    public NightProfile(decimal lowFraction = 0.2m, decimal mediumFraction = 0.4m, decimal highFraction = 0.6m,
        long lowMinimumMicroliters = 50000, long mediumMinimumMicroliters = 100000, long highMinimumMicroliters = 150000)
    {
        fractions = new[] { lowFraction, mediumFraction, highFraction };
        minimums = new[] { lowMinimumMicroliters, mediumMinimumMicroliters, highMinimumMicroliters };
        if (fractions.Any(value => value < 0 || value > 1))
            throw new ArgumentOutOfRangeException(nameof(lowFraction));
        if (minimums.Any(value => value < 0))
            throw new ArgumentOutOfRangeException(nameof(lowMinimumMicroliters));
    }

    private readonly decimal[] fractions;
    private readonly long[] minimums;

    internal long WaterLoss(long before, HeatLevel heat) => Math.Min(before,
        Math.Max(minimums[(int)heat - 1], (long)decimal.Ceiling(before * fractions[(int)heat - 1])));

    internal decimal[] CaptureFractions() => fractions.ToArray();
    internal long[] CaptureMinimums() => minimums.ToArray();
}

public sealed partial class Pan
{
    private bool solidTasteOnly;
    public long? LastSettledNight { get; private set; }

    public NightOutcome SettleNight(long nightId)
    {
        if (LastSettledNight.HasValue && nightId <= LastSettledNight.Value)
            return NightOutcome.AlreadySettled;
        var previousHeat = IsOnStove ? Heat : HeatLevel.Off;
        if(previousHeat!=HeatLevel.Off) foreach(var part in Ingredients) HeatDough(part,serve:true);
        var result = SettleOpenOrCovered(previousHeat);
        Heat = HeatLevel.Off;
        // Night is a single settlement, not hours of daytime ticks. Resolve
        // broth, evaporation and burnt food first, then cool the remaining
        // materials. An empty, off-stove pot takes this path too.
        double ambient = thermal.AmbientCelsius;
        BodyTemperatureCelsius = WaterTemperatureCelsius = OilTemperatureCelsius = ambient;
        foreach (var ingredient in positions) ingredient?.Thermal.RestAt(ambient);
        foreach(var part in Ingredients) HeatDough(part,cooling:true);
        foreach (var seasoning in seasonings) seasoning.Thermal.RestAt(ambient);
        Changed(order:true);
        LastSettledNight = nightId;
        return result;
    }

    private NightOutcome SettleOpenOrCovered(HeatLevel previousHeat)
    {
        if (previousHeat == HeatLevel.Off || (ingredientCount == 0 && !HasBroth))
            return NightOutcome.Unchanged;
        if (!IsCovered && ingredientCount > 0)
        {
            CarbonizeIngredients();
            return NightOutcome.Carbonized;
        }

        var frames=Ingredients.Where(p=>p.Frame!=null).ToArray();
        foreach(var frame in frames)
            ExtractFishFrame(frame,GetCoverage(FindPosition(frame.Slot)).WaterContact,12);
        var contents = BrothContents();
        long evaporated = Math.Min(FreeWater, night.WaterLoss(WaterMicroliters, previousHeat));
        Soup.Evaporate(contents, WaterMicroliters, evaporated);
        DeductWater(evaporated);
        // The aqueous phase also contains integer microliters of native
        // solutes. They survive evaporation, but cannot keep stock simmering.
        if (FreeWater > 0)
        {
            Array.Clear(positions, 0, positions.Length);
            ingredientCount = frames.Length;
            for(int i=0;i<frames.Length;i++) positions[i]=frames[i];
            seasonings.Clear();
            process.Clear();
            solidTasteOnly = false;
            broth = contents;
            return NightOutcome.Broth;
        }
        if (ingredientCount > 0)
        {
            CarbonizeIngredients();
            solidTasteOnly = true;
            return NightOutcome.Carbonized;
        }

        CreateSoupBase(contents, thermal.AmbientCelsius);
        return NightOutcome.SoupBase;
    }

    private void CreateSoupBase(PortionContents contents, double temperature)
    {
        broth = PortionContents.Empty;
        seasonings.Clear();
        process.Clear();
        InsertIngredient("汤底", CutLevel.Whole, CreateState(temperature, 6),
            FoodThermalProfile.ForFood("汤底"), contents, false, PortionContents.Empty.Tags);
        solidTasteOnly = true;
    }

    private void CarbonizeIngredients()
    {
        process.Add("过夜烧干");
        foreach (var portion in Ingredients)
            portion.Carbonize();
    }

    private PortionContents BrothContents()
    {
        if (FreeWater > 0)
            foreach (var seasoning in seasonings)
                seasoning.Thermal.ObserveHeat(100);
        var current = CurrentContents();
        foreach(var frame in Ingredients.Where(x=>x.Frame!=null)) current=SubtractContents(current,frame.Contents);
        // Food identities and container shapes are lost. Provenance and transferable hazards are retained.
        var tags = new Dictionary<string, decimal> { ["高汤"] = 1 };
        StarterBroth.Capture(tags,current.Tags,Ingredients,current.Material.BoneTaste);
        foreach (var tag in current.Tags)
        {
            if (Soup.IsRiskTag(tag.Key) || IsResidue(tag.Key) || tag.Key is "人类来源" or "鼠类来源" or "动物来源" or "肉源不明"
                or "放射性" or "放射性调味盐" or "肉味")
                tags[tag.Key] = tag.Value;
        }
        // Existing stock already carries meat flavour. Only fresh solids contribute again.
        if (current.Tags.TryGetValue("肉", out var meat))
            tags["肉味"] = (tags.TryGetValue("肉味", out var stock) ? stock : 0m) + meat;
        if (tags.ContainsKey("人类来源"))
            tags.Add("人肉味", tags["人类来源"]);
        if (tags.ContainsKey("鼠类来源"))
            tags.Add("鼠肉味", tags["鼠类来源"]);
        return new PortionContents(tags, current.Effects, current.Cost, current.Calories,
            current.Sources, current.WasIrradiated, current.ProcessingHistory.Append("过夜熬汤"),
            current.Material.Map(value => value, dissolve: true));
    }
}

public enum CookedFoodLegalStatus { Legal, MildViolation }

public static class CookedFoodLaw
{
    // Station policy. Provenance alone is legal unless a scenario opts in.
    public static bool RestrictHumanOrigin { get; set; } = false;

    public static CookedFoodLegalStatus EvaluatePrototype(FinishedPortion portion)
    {
        if (portion == null)
            throw new ArgumentNullException(nameof(portion));
        return EvaluatePrototype(portion.Tags, portion.Effects);
    }

    public static CookedFoodLegalStatus EvaluatePrototype(IReadOnlyDictionary<string, decimal> tags,
        IReadOnlyDictionary<string, decimal> effects) =>
        (RestrictHumanOrigin && Positive(tags, "人类来源")) || Positive(tags, "放射性") || Positive(tags, "放射性调味盐")
        || Positive(tags, "未登记异星原料")
        || Positive(effects, "成瘾") || Positive(effects, "成瘾性") || Positive(effects, "生理性成瘾")
            ? CookedFoodLegalStatus.MildViolation
            : CookedFoodLegalStatus.Legal;

    private static bool Positive(IReadOnlyDictionary<string, decimal> amounts, string tag) =>
        amounts.TryGetValue(tag, out decimal value) && value > 0;
}

