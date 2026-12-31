#if COOKING_WALL && COOKING_DINER && COOKING_PLAYTEST
using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

// Only the next normal selection changes. No queue insertion, save field or cooldown override.
internal static partial class CookingGameplay
{
    private static PlayerStore? previewStore;
    private static int previewDay, nextDiner = -1, nextRoute = -1;
    private static bool PreviewCurrent => ReferenceEquals(previewStore, PlayerStore.Instance)
        && previewDay == StoreStation.GetDayCounter();

    private static int TakePreview(ref int selected, int fallback)
    {
        int value = selected;
        selected = -1;
        return value >= 0 && PreviewCurrent ? value : fallback;
    }

    internal static string SelectPreview(int key)
    {
        if (!PreviewCurrent || key == 4)
        {
            previewStore = PlayerStore.Instance;
            previewDay = StoreStation.GetDayCounter();
            nextRoute = nextDiner = -1;
        }
        if (key == 2)
        {
            // First trial is the simple plated meat from the F8 bench. Preserve
            // stable save IDs and every remaining position except these two.
            int first=1+Array.FindIndex(Dining.Meal.All,m=>m.Id=="porter");
            int Swap(int n)=>n==0?first:n==first?0:n;
            do nextDiner=Swap((Swap(nextDiner)+1)%(Dining.Meal.All.Length+1));
            while (nextDiner>0 && Dining.Meal.All[nextDiner-1].Drink?.Charter==true);
        }
        if (key == 3) nextRoute = (nextRoute + 1) % (Routes.Length * 2);
        string guest = nextDiner < 0 ? "正常到店" : nextDiner == 0 ? "退休流水线工人"
            : Dining.Meal.All[nextDiner - 1].Name + "　" + Dining.Meal.All[nextDiner - 1].Request;
        string seller = nextRoute < 0 ? "正常到店" : Routes[nextRoute % Routes.Length].Name + " 第" + (nextRoute / Routes.Length + 1) + "批";
        string message = $"今日开门试验　食客 {guest}\n商人 {seller}　Ctrl+Shift+F4 恢复正常";
        log?.Log("[COOKING_PREVIEW] " + message);
        return message;
    }
}

internal static partial class WallPreview
{
    [HarmonyPatch(typeof(EmporiumEntry), "Update")]
    private static class CustomerPreviewKeys
    {
        private static int processed=-1;
        private static bool Held(KeyCode key) => Input.GetKey(key) || Input.GetKeyDown(key);
        private static void Postfix()
        {
            if (processed==Time.frameCount) return;
            processed=Time.frameCount;
            if (!InKitchen || !AtShop() || !Application.isFocused || movingParts.Count!=0 ||
                !DoughCapture.HandFree || DoughCapture.Busy || CameraOverlayBlocking() ||
                KeyBindHelper.SuppressHotkeys || StoreUIManager.IsAnyTyping() ||
                !(Held(KeyCode.LeftControl) || Held(KeyCode.RightControl)) ||
                !(Held(KeyCode.LeftShift) || Held(KeyCode.RightShift))) return;
            int key = Input.GetKeyDown(KeyCode.F2) ? 2 : Input.GetKeyDown(KeyCode.F3) ? 3 : Input.GetKeyDown(KeyCode.F4) ? 4 : 0;
            if (key != 0) CookingGameplay.SelectPreview(key);
        }
    }
}
#endif
