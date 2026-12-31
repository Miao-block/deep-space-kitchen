namespace ProbablyStolenCooking.Core;

// Only the measured liquid contribution of a mixed dish. Pure soup uses the whole serving.
public sealed class LiquidShareState
{
    public Dictionary<string, decimal> Tags { get; set; } = new();
    public Dictionary<string, decimal> Effects { get; set; } = new();
    public decimal Cost { get; set; }
    public int Calories { get; set; }
    public string[] Sources { get; set; } = Array.Empty<string>();
    public MaterialState Material { get; set; } = new();

    internal static LiquidShareState Capture(PortionContents contents) => new()
    {
        Tags = new(contents.Tags), Effects = new(contents.Effects),
        Cost = contents.Cost, Calories = contents.Calories,
        Sources = contents.Sources.ToArray(), Material = contents.Material.Copy()
    };

    internal PortionContents Restore() => new(Tags, Effects, Cost, Calories, Sources, material: Material);
}

public sealed partial class Pan
{
    internal static void ValidateShare(PortionContents total, PortionContents part)
    {
        static bool Within(IReadOnlyDictionary<string, decimal> whole, IReadOnlyDictionary<string, decimal> share) =>
            share.All(pair => whole.TryGetValue(pair.Key, out decimal available) && pair.Value <= available);
        if (part.Cost > total.Cost || part.Calories > total.Calories || part.PricedCost > total.PricedCost ||
            part.Material.CharcoalCost > total.Material.CharcoalCost ||
            part.Material.OilCost > total.Material.OilCost ||
            part.Material.FishWaterUl > total.Material.FishWaterUl ||
            part.Material.FineFishWaterUl > total.Material.FineFishWaterUl ||
            part.Material.FishWaterUl - part.Material.FineFishWaterUl >
                total.Material.FishWaterUl - total.Material.FineFishWaterUl ||
            !Within(total.Tags, part.Tags) || !Within(total.Effects, part.Effects) ||
            !Within(total.Material.IngredientAmountsById, part.Material.IngredientAmountsById) ||
            !Within(total.Material.SourceAmounts, part.Material.SourceAmounts))
            throw new ArgumentException("A liquid share cannot exceed its serving.");
    }
}
