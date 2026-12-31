#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static void TakeCover(int n)
    {
        if (Dragging || movingParts.Count!=0 || !InKitchen || Wok(n) is not { } wok ||
            !CookingGameplay.TryGetPan(wok,out var pan) || !pan.IsCovered) return;
        var basket=CookingGameplay.Basket(wok);
        string part=basket!=null && !CookingGameplay.CanTakeLid(basket) ? "蒸笼" : "锅盖";
        bool ok=CookingGameplay.TryTakeLid(wok);
        ReportAt(n,ok ? part+"已取下" : "请腾出放"+part+"的位置");
        hobs[n]?.Align(pan.IsCovered);
    }

    private static void ReportAt(int n,string text)
    {
        stations[n]?.Report(text);
        nextRead=0;
    }
}
#endif
