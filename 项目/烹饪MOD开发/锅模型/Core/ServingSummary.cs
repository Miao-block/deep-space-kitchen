namespace ProbablyStolenCooking.Core;

// This is a projection of a serving, not saved state. Never enumerate arbitrary
// ingredient properties here. Opt in per product and keep hazards unconditional.
public static class ServingSummary
{
    // A rounded-up reading must never announce a finished centre or char stage.
    internal static int WholePercent(double value) => (int)Math.Floor(value);
    internal static double Doneness(CookedIngredientState part) =>
        part.Dough is { } dough ? Math.Min(part.Maturity,dough.Cook) : part.Maturity;
    internal static bool FillingNeedsHeat(CookedIngredientState part) =>
        part.Amount > 0 && part.Dough is { Filled:true, FillCook:<100 };
    public enum Kind { Plate, Bag, LooseDrink, SealedDrink }
    // Layout describes this plating. ReheatCount also includes earlier dishes.
    internal static string PlateLabel(FinishedPortion food) =>
        food.ColdLayout is { Length: 6 } ? "盘装冷拼" : "盘装热菜";

    public static IEnumerable<DrinkDetails.Span> Describe(FinishedPortion food, Kind kind, long price) =>
        Describe(food, kind, price, diners: true);

    public static IEnumerable<DrinkDetails.Span> Describe(FinishedPortion food, Kind kind, long price, bool diners) =>
        Describe(food,kind,price,diners,null);

    internal static IEnumerable<DrinkDetails.Span> Describe(FinishedPortion food, Kind kind, long price,
        bool diners, string? coldStatus)
    {
        bool loose = kind == Kind.LooseDrink;
        bool drink = loose || kind == Kind.SealedDrink;
        string rating = $"{(loose ? "预估 " : "")}{food.Score} 分";
        yield return new DrinkDetails.Span(rating, DrinkDetails.Ink.Rating);
        if (drink)
        {
            decimal ml = (food.WaterMicroliters + food.OilMicroliters) / 1000m;
            yield return Line($" · {ml:0.###} mL · {DrinkDetails.TemperatureText(food.TemperatureCelsius)}°C · {DrinkDetails.JuiceLabel(food)}");
            yield return Line(loose
                ? $"散装 {food.Value}₵ · {(diners ? "灌装后交单" : "可灌装")}"
                : $"连容器 {price}₵ · {food.Calories} 千卡");
            var fault = DrinkBatch.Review(food.Tags, food.Contents.Material.DrinkWeights, food.Effects, food.NativeSolutes);
            if (fault.Penalty > 0) yield return Line(fault.Comment, DrinkDetails.Ink.Negative);
        }
        else
        {
            string channel = kind == Kind.Plate
                ? PlateLabel(food) + (diners ? " · 仅供点餐" : " · 不可零售")
                : "袋装 · 可零售";
            yield return Line($" · ×{CookingScore.Reward(food.Score).Multiplier:0.##} · {channel}");
            if (kind == Kind.Plate && coldStatus != null) yield return Line(coldStatus);
            else if (food.Preparation.Count > 0)
            {
                double low = food.Preparation.Min(Doneness);
                double high = food.Preparation.Max(p => p.Charring);
                string shell = food.Preparation.Any(p => p.Dough?.Broken == true) ? " · 破皮" : "";
                yield return Line($"最低熟度 {WholePercent(low)}% · 最高焦度 {WholePercent(high)}%{shell}",
                    high >= 50 ? DrinkDetails.Ink.Negative : DrinkDetails.Ink.Plain);
            }
        }
        foreach (var warning in Warnings(food)) yield return warning;
        yield return Line("按住 Alt 再悬停查看明细");
    }

    public static IEnumerable<DrinkDetails.Span> Warnings(FinishedPortion food)
    {
        var hazards = food.Tags.Concat(food.Effects);
        if (food.IsDrink) hazards = hazards.Concat(food.DrinkTags);
        var flags = hazards.Where(p=>p.Value>0 && IntermediateSummary.Hazard(p.Key))
            .Select(p=>p.Key).Distinct().ToList();
        if (food.LooseItems.Count>0) flags.Add($"含杂物 ×{food.LooseItems.Count}");
        if (!food.IsDrink && food.Preparation.Any(FillingNeedsHeat)) flags.Add("馅心未熟");
        if (flags.Count>0) yield return Line("警示 · "+string.Join("、",flags), DrinkDetails.Ink.Negative);
    }
    private static DrinkDetails.Span Line(string text, DrinkDetails.Ink color=DrinkDetails.Ink.Plain) => new(text,color,true);
}
