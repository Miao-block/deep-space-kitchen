namespace ProbablyStolenCooking.Core;

public sealed partial class Pan
{
    public double CharcoalRequiredSeconds => thermal.CharcoalSeconds;

    private void InterruptCarbonization()
    {
        foreach (var portion in positions)
            if (portion != null && !portion.CharcoalReady)
                portion.CharcoalSeconds = 0;
    }

    public bool CanExtractCharcoal(IngredientSlot slot) =>
        FindPosition(slot) is var index && index >= 0 && positions[index] is { CanCarbonize: true, CharcoalReady: true };

    // Explicit extraction keeps the native solid in its original slot until the player commits.
    // An ordinary finish still scores a burnt solid. Only separated charcoal becomes a seasoning.
    public bool TryExtractCharcoal(IngredientSlot slot, out FinishedPortion? charcoal)
    {
        charcoal = null;
        if (!CanExtractCharcoal(slot))
            return false;

        int index = FindPosition(slot);
        var source = positions[index]!;
        var flavor = TakeTasteShare(1m / TotalTasteWeight);
        source.Contents=MoveDoses(source.Contents,slot);
        DebitFlavor(flavor,source.Contents.Material);
        var material = source.Contents.Material.Map(amount => amount, dissolve: true);
        material.CharcoalCost = source.Cost;
        var tags = new Dictionary<string, decimal>(source.TagAmounts) { ["焦炭"] = 1 };
        tags.Remove("可取出");
        var history = source.ProcessingHistory.Concat(ProcessingHistory)
            .Append($"制炭原料 {source.Name} · 切工 {(int)source.Cut} · 成熟 100 · 焦化 100")
            .Append("提取焦炭");
        var contents = new PortionContents(tags, source.Effects, source.Cost, source.Calories, source.Sources,
            source.WasIrradiated, history, material);
        flavor["苦味"] = flavor.GetValueOrDefault("苦味") + thermal.CharcoalBitterness;
        charcoal = new FinishedPortion("焦炭", 0, 0, source.Thermal.TemperatureCelsius, contents,
            flavor, source.Sources, Array.Empty<CookedIngredientState>(), 0, 0, false, true) { IsCharcoal = true };

        positions[index] = null;
        ingredientCount--;
        PackDown();
        if (ingredientCount == 0)
            solidTasteOnly = false;
        if (!CanFinish && LiquidMicroliters == 0)
            process.Clear();
        ClearTracesIfEmpty();
        return true;
    }

    public bool CanAddCharcoalSeasoning(FinishedPortion charcoal) =>
        charcoal is { IsCharcoal: true, IsConsumed: false } && UsedSeasoningSlots < SeasoningCapacity;

    public SeasoningPortion? AddCharcoalSeasoning(FinishedPortion charcoal, double? temperatureCelsius = null)
    {
        if (!CanAddCharcoalSeasoning(charcoal))
            return null;
        var material = charcoal.Contents.Material.Copy();
        material.ReheatCount = checked(material.ReheatCount + 1);
        var portion = new SeasoningPortion(NextSeasoningSlot(), "焦炭",
            CreateState(temperatureCelsius ?? charcoal.TemperatureCelsius, 0), false,
            charcoal.Contents.WithMaterial(material, "焦炭调味"));
        var combined = new Dictionary<string, decimal>(tastes);
        Check.AddAmounts(combined, charcoal.Tastes);
        foreach (var pair in combined)
            tastes[pair.Key] = pair.Value;
        Changed();
        seasonings.Add(portion);
        solidTasteOnly = false;
        charcoal.IsConsumed = true;
        return portion;
    }
}
