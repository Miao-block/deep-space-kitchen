using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static class PreparationRules
{
    internal const string FlourId = "cooking_synthetic_flour";
    internal const int BatterWater = 50_000;
    internal static bool NonSolid(string id, string[] tags) =>
        id is FlourId or "cooking_pulp" or "cooking_vat_egg" or "cooking_space_yogurt" or "cooking_stolen_paste" or
            "beis_icecream" or "cooking_rot" or "cooking_gutter_fish_feed" or "industrial_fish_feed" ||
        tags.Any(t => t is "粉末" or "粉状" or "糊状" or "膏状" or "液体" or "液态" or
            "半固体" or "黏稠" or "营养膏" or "饮料" or "辣酱" or "鱼子酱");

    internal static bool AddBatterWater(string json, Pan staged)
    {
        try
        {
            var state = JsonConvert.DeserializeObject<PanState>(json);
            if (state == null) return false;
            var source = Pan.RestoreState(PanKind.Wok,state);
            return source.WaterMicroliters == BatterWater && source.OilMicroliters == 0 &&
                source.TryTransferLiquid(staged,BatterWater,LiquidTool.Pour);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or OverflowException)
        {
            return false;
        }
    }
}
