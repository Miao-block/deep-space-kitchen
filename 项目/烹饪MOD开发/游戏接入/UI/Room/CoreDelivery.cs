#if COOKING_WALL
using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static GameItem? purchasedCore, deliveringCore;
    private static Bay? pickup;
    private const string PickupKey = RoomBays.Pickup;

    // DrJacksonLocation.Leave restores the parked home counter, then calls
    // EmporiumTryAdd(backInvWindow, item) for paid goods and loose floor items.
    // Its last resorts include the floor and front counter, both temporary.
    // Intervene only for this purchase while that exact transfer is running.
    [HarmonyPatch(typeof(GraphUtils), nameof(GraphUtils.EmporiumTryAdd), typeof(GraphNodeStorage), typeof(GameItem))]
    private static class CoreOverflow
    {
        private static bool Prefix(GraphNodeStorage __0, GameItem __1)
        {
            if (deliveringCore == null || !ReferenceEquals(deliveringCore,__1) ||
                !ready || owner == null || !ReferenceEquals(owner,PlayerStore.Instance) ||
                wall.CanHeat(1) || !GeneralHelper.IsItemOwned(__1) ||
                __1.identifier != CookingGameplay.StoveId || __1.unitCount != 1 ||
                EmporiumEntry.Instance is not { } shop || __0==null || !ReferenceEquals(__0,shop.backInvWindow) ||
                GraphUtils.CanAccept(__0,__1)) return true;

            // Keep a normal receipt on the counter entirely vanilla. If full,
            // transfer the paid original only. Never create or mark a second one.
            bool Place(GameGridInventory? target, string location)
            {
                if (target == null || !CookingGameplay.RoomMove(__1,target)) return false;
                deliveringCore=null;
                dirty=true;
                Debug.Log($"[KitchenK02] overflow destination={location} {CoreDetails(__1)}");
                return true;
            }
            if (Place(bench?.Grid,"bench") || Place(shop.invElement,"inventory") ||
                Place(pass?.Grid,"pass") || wall.Has(Fixture.Shelf) && Place(rack?.Grid,"rack") ||
                Place(shop.showcaseElement,"showcase")) return false;

            pickup ??= new Bay(PickupKey,4,3);
            if (pickup.Grid.childItems.Count != 0 || !Place(pickup.Grid,"pickup")) return true;
            pickup.Grid.overrideLockInsert=true;
            return false;
        }
    }

    // A distinct take-only grid. Never attach a stored core to a burner,
    // infer installation from delivery, or switch on the power here.
    private static bool AwaitingPickup => pickup?.Grid.childItems.Count == 1;

    private static void RestorePickup(PlayerStore store)
    {
        if (!store.ModData().ContainsKey(PrefixKey+PickupKey)) return;
        pickup=new Bay(PickupKey,4,3);
        pickup.Restore(store);
        if (wall.CanHeat(1) || !AwaitingPickup ||
            pickup.Grid.childItems[0] is not { identifier: CookingGameplay.StoveId, unitCount: 1 } item ||
            !GeneralHelper.IsItemOwned(item) || CookingGameplay.NativeMount(item) is not { childItem:null })
            throw new InvalidOperationException("Invalid K02 delivery");
        pickup.Grid.overrideLockInsert=true;
    }
}
#endif
