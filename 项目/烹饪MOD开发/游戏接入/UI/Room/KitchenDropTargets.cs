namespace ProbablyStolenCooking.Integration;

// Being installed on a burner is normal. Only explicit player locks, a
// non-player target or a locked source prevent interacting with its contents.
internal static class KitchenDropTargets
{
    internal static bool Pinned(GameItem item) =>
        ItemPinHelper.BlocksClicks || ItemPinHelper.IsPinMode || ItemPinHelper.IsPinned(item);

    internal static bool CanTake(GameItem item) =>
        item != null && !(item is GameItemElement element && element.IsDestroyed()) &&
        item.parentInventory is { } grid && !grid.IsRemoveLocked() &&
        !Pinned(item) && item.unitCount > 0 && item.MayRemove() && item.MaxNumRemove() > 0 &&
        GeneralHelper.IsItemEffectivelyOwned(item);

    internal static bool LockedPan(GameItem item) =>
        Pinned(item) || (CookingGameplay.Basket(item) is { } basket && Pinned(basket));
}

#if COOKING_WALL
internal static partial class WallPreview
{
    private static bool RackPair(GameItem held, GameItem? rack) =>
        rack is GameItemElement r && !r.IsDestroyed() && r.parentInventory is { } grid &&
        EmporiumEntry.Instance is { } shop && PlayerGrid(grid,shop) && GeneralHelper.IsItemEffectivelyOwned(r) &&
        (r.identifier switch
        {
            CookingGameplay.PlateRackId => held.identifier is CookingGameplay.PlateId or CookingGameplay.PlateRackId,
            CookingGameplay.CupRackId => held.identifier is CookingGameplay.DrinkCupId or CookingGameplay.CupRackId,
            CookingGameplay.BottleRackId => held.identifier is CookingGameplay.DrinkBottleId or CookingGameplay.BottleRackId,
            _ => false
        });

    internal static bool BlockedRackGroup(GameItemElement first, GameItem? rack, List<GameItemElement> batch)
    {
        if (rack == null || rack.identifier is not (CookingGameplay.PlateRackId or CookingGameplay.CupRackId or CookingGameplay.BottleRackId) ||
            !ready || movingParts.Count!=0 || !ReferenceEquals(owner,PlayerStore.Instance)) return false;
        if (!batch.Any(item => item!=null && !item.IsDestroyed() && RackPair(item,rack))) return false;
        if (!InKitchen) RoomDrop.Resolve(KitchenInput.Position,first);
        return !ReferenceEquals(ReleaseNode(first)?.FindParentElement(),rack) || !KitchenDropTargets.CanTake(rack);
    }

    private static bool ReadyReceiver(GameItemElement held,GameItemElement item,bool pan,bool same=false) =>
        !ReferenceEquals(held,item) && item.unitCount==1 && KitchenDropTargets.CanTake(item) &&
        (!pan || (!KitchenDropTargets.LockedPan(item) && CookingGameplay.TryGetPan(item,out _))) &&
        (same || item.mayItemTargetThisFunc?.Invoke(held,item)==true);

    private static bool StillAt(GameItemElement held,GameItemElement receiver,UnityEngine.Vector2 point)=>
        !KitchenRelease.Blocked && UnityEngine.EventSystems.EventSystem.current!=null &&
        RoomDrop.Resolve(point,held)==null && ReferenceEquals(ReleaseNode(held)?.FindParentElement(),receiver);

    // Threshold passed on MouseUp, but the native handler has not yet created
    // a drag ghost. Only perform an accepted use, never move an inventory slot.
    private static Action? QuickUse(GameItemElement held)
    {
        if (ReleaseNode(held)?.FindParentElement() is not GameItemElement item ||
            ReferenceEquals(item,held) || held.parentInventory is not { } from ||
            item.parentInventory is not { } to) return null;
        bool pan=LoosePan(item);
        if (!pan && !RackPair(held,item)) return null;
        var shop=EmporiumEntry.Instance;
        bool kitchen=InKitchen;
        UnityEngine.Vector2 point=KitchenInput.Position;
        return () =>
        {
            if (!ready || InKitchen!=kitchen || movingParts.Count!=0 || !ReferenceEquals(owner,PlayerStore.Instance) ||
                !ReferenceEquals(shop,EmporiumEntry.Instance) || !ReferenceEquals(held.parentInventory,from) ||
                !ReferenceEquals(item.parentInventory,to) || !StillAt(held,item,point) || !KitchenDropTargets.CanTake(held) ||
                !ReadyReceiver(held,item,pan) || !held.MayTarget(item) || !held.CanTarget(item)) return;
            held.Target(item);
        };
    }

    // A native mount may still be live before its visual holder is created.
    // Constrain this fallback to our two burners and the first visible result.
    private static int BurnerAt(GameInventory? slot)
    {
        if (slot is GameSlotInventory)
            for (int i=0;i<mounts.Length;i++)
                if (Stove(i) is { } stove && ReferenceEquals(CookingGameplay.NativeMount(stove),slot)) return i;
        return -1;
    }
}
#endif
