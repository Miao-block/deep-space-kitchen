using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static class UtensilRules
{
    internal const int BowlMilliliters = 400;
    internal static bool CanFitLid(Pan pan,bool onStove) =>
        onStove && !pan.IsCovered;
    internal static bool CanTransfer(Pan pan,bool attached, LiquidTool tool,bool ladleInUse,bool emptyBowl) =>
        !pan.IsCovered && pan.LiquidMicroliters > 0 &&
        (tool == LiquidTool.Pour ? !attached : tool == LiquidTool.Ladle && ladleInUse && emptyBowl);
    internal static long Amount(Pan pan,long free, LiquidTool tool) =>
        Math.Min(Math.Min(free,pan.LiquidMicroliters),tool == LiquidTool.Ladle ? BowlMilliliters*1000L : long.MaxValue);
}
