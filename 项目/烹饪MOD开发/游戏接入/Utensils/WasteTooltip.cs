using HarmonyLib;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // OnCreateTooltipLate still precedes the saved description. Both item tooltip
    // modes call this final builder step even with the mod-source label disabled.
    [HarmonyPatch(typeof(ModSourceHelper), nameof(ModSourceHelper.CreateTooltip))]
    private static class WasteTooltip
    {
        [HarmonyPostfix, HarmonyPriority(Priority.Last)]
        internal static void Postfix(RichTextBuilder __0, GameItem __1)
        {
            if (__0 == null || __1?.identifier != WasteId) return;
            int left = DosesRemaining(__1);
            if (left < 0 || left > WasteDoses)
            {
                __0.AddLine("取样余量异常。");
                return;
            }
            __0.AddLine($"取样余量 {left}/{WasteDoses} 份。");
            __0.AddLine(left == 0 ? "已取完。可把样品拖回桶里。" : "把桶拖到空搪瓷碗上取一份。");
        }
    }
}
