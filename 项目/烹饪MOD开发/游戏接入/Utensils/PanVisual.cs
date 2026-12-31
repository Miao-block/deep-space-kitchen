using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static class PanVisual
{
    private static bool Spoiled(IReadOnlyDictionary<string,decimal> tags) =>
        tags.ContainsKey("腐败") || tags.ContainsKey("变质") || tags.ContainsKey("腐烂");

    internal static string Special(int junk, IReadOnlyDictionary<string,decimal> tags,
        IReadOnlyList<CookedIngredientState> preparation) =>
        junk > 0 ? "_junk" : Spoiled(tags) ? "_rot" :
        preparation.Any(p => p.Charring >= 25) ? "_char" : "";

    internal static string Suffix(Pan pan, IReadOnlyList<FinishedPortionState>? queued)
    {
        if (pan.IsCovered) return "_covered";
        if (queued is { Count: > 0 })
        {
            var serving = queued[0];
            return Layers(queued.Count, serving.WaterMicroliters, serving.OilMicroliters,
                Special(serving.LooseItems.Count, serving.Tags, serving.Preparation));
        }
        var food = pan.Ingredients;
        string special = pan.LooseItems.Count > 0 ? "_junk" :
            Spoiled(pan.BrothTags) || food.Any(i => Spoiled(i.TagAmounts)) ||
            pan.Seasonings.Any(s => Spoiled(s.Contents.Tags)) ? "_rot" :
            food.Any(i => i.Thermal.Charring >= 25 || i.PreviousPreparation.Any(p => p.Charring >= 25)) ||
            pan.Seasonings.Any(s => s.TracksDoneness && s.Thermal.Charring >= 25) ? "_char" : "";
        return Layers(food.Count == 0 && pan.Seasonings.Count > 0 ? 1 : food.Count,
            pan.WaterMicroliters, pan.OilMicroliters, special);
    }

    private static string Layers(int count, long water, long oil, string special)
    {
        string liquid = oil > water ? "_oil" : water > 0 ? "_water" : "";
        return liquid + (special.Length > 0 ? special : count >= 5 ? "_high" :
            count >= 3 ? "_mid" : count > 0 ? "_low" : "");
    }
}
