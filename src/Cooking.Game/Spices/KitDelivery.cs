namespace ProbablyStolenCooking.Integration;

#if COOKING_WALL
internal static partial class WallPreview
{
    internal static bool ReceivingInKitchen => ready && !failed && InKitchen &&
        ReferenceEquals(owner, PlayerStore.Instance) && bench != null && pass != null;

    internal static bool ReceiveKitItem(GameItem item) =>
        CookingGameplay.RoomMove(item, bench!.Grid) || CookingGameplay.RoomMove(item, pass!.Grid);

#if COOKING_PLAYTEST
    internal static void KitResult(int placed, int pending)
    {
        if (!ReceivingInKitchen) return;
        UnityEngine.Debug.Log($"[CookingWall] kit received={placed} pending={pending}");
    }
#endif
}
#endif

internal static partial class CookingGameplay
{
    private static bool TryPlaceKitItem(GameItem item)
    {
        ModHelper.SetItemOwnerShip(item, true);
#if COOKING_WALL
        if (WallPreview.ReceivingInKitchen)
        {
            if (WallPreview.ReceiveKitItem(item)) return true;
        }
        else
#endif
            ModHelper.MoveItemToBackCounter(item);
        if (item.parentInventory == null && item.unitCount > 0)
            ModHelper.MoveItemToInventory(item);
        // Stacking may consume the entire incoming unit without giving it a parent.
        if (item.parentInventory != null || item.unitCount == 0) return true;
        item.Destroy();
        return false;
    }
}

