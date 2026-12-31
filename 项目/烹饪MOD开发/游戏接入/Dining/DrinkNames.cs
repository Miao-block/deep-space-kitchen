#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // SetName is just the base label. Native GetDisplayName consults the blue
    // labeler's custom-name tag independently, including after loading a save.
    internal static void ApplyDrinkName(GameItem vessel, FinishedPortion drink)
    {
        if(ReadSeal(vessel) is { Grain:{} receipt } seal)
        {
            if(!TryVerifyGrainSpirit(vessel,out string issue,out _))
            {
                vessel.SetName("粮食酒（封签待核）");
                vessel.shortDescription=issue;
                return;
            }
            vessel.SetName("高度粮食酒");
            string brew=receipt.BrewedDay>0?$"第 {receipt.BrewedDay} 天":"酿成日未登记";
            vessel.shortDescription=$"发芽麦粒（产地未登记）· {receipt.Vintage} 年酿成（{brew}）· 陈放 {receipt.Age} 天 · 第 {seal.Day} 天换领 · 500 mL，45%。";
            return;
        }
        if (vessel.identifier == EarthColaId)
        {
            vessel.SetName(EarthColaName);
            vessel.shortDescription = TryVerifyEarthCola(vessel,out string why) ? ColaHint : why;
            return;
        }
        vessel.SetName(DrinkBatch.RecipeName(drink.DrinkMainAmount,drink.Contents.Material.DrinkWeights,drink.SourceAmounts,
            drink.TemperatureCelsius,drink.ProcessingHistory));
    }

    internal static void ResetDrinkName(GameItem vessel)
    {
        if (GeneralHelper.HasCustomName(vessel)) GeneralHelper.RemoveCustomName(vessel);
    }
}
#endif
