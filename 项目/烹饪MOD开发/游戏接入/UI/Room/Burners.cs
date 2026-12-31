#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // Each burner has its own inaccessible native grid. The stove is the same
    // game item as a standalone stove, including its single native pot slot.
    private static readonly Bay?[] mounts = new Bay?[2];
    private static GameItem? Stove(int n) => mounts[n]?.Grid.childItems.SingleOrDefault();
    private static GameItem? Wok(int n) => Stove(n) is { } s ? CookingGameplay.FindMountedWok(s) : null;
    private static bool PrepareBurner(int n)
    {
        var seat = mounts[n]!;
        if (seat.Grid.childItems.Count > 0)
            return Stove(n) is { } existing && existing.identifier == CookingGameplay.StoveId &&
                CookingGameplay.BindBurner(existing);
        var stove = ModHelper.SpawnItem(CookingGameplay.StoveId);
        if (stove == null) return false;
        ModHelper.SetItemOwnerShip(stove,true);
        if (CookingGameplay.RoomMove(stove,seat.Grid)) return CookingGameplay.BindBurner(stove);
        stove.Destroy();
        return false;
    }

    internal static bool Powered(GameItem item)
    {
        if (!ready || !ReferenceEquals(owner,PlayerStore.Instance)) return false;
#if COOKING_PLAYTEST
        if (CookingGameplay.IsProbeStove(item)) return true;
#endif
        if (item.identifier is CookingGameplay.GrillId or CookingGameplay.PackagerId or CookingGameplay.JuicerId or CookingGameplay.MixerId or CookingGameplay.MincerId or CookingGameplay.TemperId) return ReferenceEquals(item.parentInventory,bench!.Grid);
        return ReferenceEquals(Stove(0),item) || wall.CanHeat(1) && ReferenceEquals(Stove(1),item);
    }

    internal static bool TryPlaceOnBench(GameItem wok, GameItem item) =>
        ready && ReferenceEquals(owner,PlayerStore.Instance) &&
        (ReferenceEquals(Wok(0),wok) || ReferenceEquals(Wok(1),wok) ||
         ReferenceEquals(wok.parentInventory,bench!.Grid) ||
         wok.parentInventory?.GetParentItem() is { } machine && machine.identifier == CookingGameplay.PackagerId && Powered(machine)) &&
        CookingGameplay.RoomMove(item,bench!.Grid);

    private static readonly KitchenTimer clock = new();
    // A change of view should keep the last reading. Sleep, like reloading
    // the morning save, clears both rings and yesterday's manual alarm.
    internal static void ResetKitchenTimer() => clock.Reset();

    // Track the stove, not the room view. Animation, opening the front
    // counter and rebuilding its canvas must not create another timer.
    internal static void HeatChanged(GameItem stove, bool lit)
    {
        if (!ready || !ReferenceEquals(owner,PlayerStore.Instance)) return;
        for (int n=0;n<2;n++)
            if (ReferenceEquals(Stove(n),stove)) clock.Observe(n,lit);
    }

    internal static void TickBurners()
    {
        if (!ready || !ReferenceEquals(owner,PlayerStore.Instance)) return;
        for (int n=0;n<2;n++)
        {
            if (!wall.CanHeat(n) || Wok(n) is not { } wok)
            {
                clock.Observe(n,false);
                continue;
            }
            CookingGameplay.StepMounted(wok);
            // CompleteSecond is called once even when vanilla has already ticked the item.
            if (ChemicalHelper.IsNightSimulationRunning || CookingGameplay.HasPendingServings(wok)) continue;
            bool lit=CookingGameplay.TryGetPan(wok,out var pan) && pan.IsOnStove && pan.Heat!=HeatLevel.Off;
            clock.Observe(n,lit,step:true);
        }
    }

}

internal static partial class CookingGameplay
{
    internal static bool RoomMove(GameItem item,GameInventory target) => MoveItem(item,target);

    // Called once per newly created/restored room stove. Do not hook standalone stoves.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameSlotInventory,object> roomSlots=new();
    internal static bool BindBurner(GameItem stove)
    {
        if (!stoves.TryGetValue(stove,out var slot)) return false;
        if (roomSlots.TryGetValue(slot,out _)) return true;
        // RoomStorage binds restored stoves before setting ready. During decode
        // FindInstalledStove cannot see a powered room yet; restore from the actual seat.
        if (slot.childItem is { } restored)
        {
            if (!IsWok(restored) || !TryGetPan(restored,out var savedPan)) return false;
            savedPan.IsOnStove=true;
            RefreshPanCover(restored,savedPan);
            if (HasPendingServings(restored))
            {
                savedPan.Heat=HeatLevel.Off;
                WriteBurnerHeat(stove,HeatLevel.Off);
            }
            else savedPan.Heat=(HeatLevel)Math.Clamp(stove.ReadTagInt(HeatTag),0,3);
        }
        roomSlots.Add(slot,new object());
        PreserveHobRenderTransform(slot);
        slot.onSlotRemoveItemLateFunc += (pot,_,_) =>
        {
            stove.ModifyTag(HeatTag,t=>t.Enable().SetInt(0),false);
            if (!TryGetPan(pot,out var pan)) return;
            pan.Heat=HeatLevel.Off;
            pan.IsOnStove=false;
            Save(pot,pan);
        };
        return true;
    }

    internal static bool Mount(GameItem stove,GameItem wok)
    {
        if (!WallPreview.Powered(stove) || wok.identifier==SteamerId || !IsWok(wok) || !GeneralHelper.IsItemEffectivelyOwned(wok)
            || !stoves.TryGetValue(stove,out var slot) || slot.childItem != null ||
            !TryGetPan(wok,out _) || wok.parentInventory == null || wok.parentInventory.IsRemoveLocked()) return false;
        if (!MoveItem(wok,slot)) return false;
        stove.ModifyTag(HeatTag, tag=>tag.Enable().SetInt(0),false);
        if (wok.contentWindow?.IsVisible() == true) wok.contentWindow.Hide();
        SyncStove(wok);
        WallPreview.HeatChanged(stove,false);
        return true;
    }

    internal static void StepMounted(GameItem wok)
    {
        if (woks.TryGetValue(wok,out var binding)) Tick(wok,binding);
    }
}
#endif

