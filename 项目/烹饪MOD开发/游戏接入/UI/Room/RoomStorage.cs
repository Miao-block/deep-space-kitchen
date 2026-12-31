#if COOKING_WALL
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string PrefixKey = ModEntry.Id + ".kitchen.v1.";
    private static PlayerStore? owner;
    private static bool awaitingInventory;
    private static Bay? bench, rack, fridge, pass, waste, hoodRail;
    private static bool ready;
    private static RoomRestoreGuard<ItemFeature>? recovery;
    private static KitchenWall wall = new();

    private sealed class Bay
    {
        internal readonly GameGridInventory Grid;
        internal readonly PixelWindow Window;
        private readonly string key;
        internal Bay(string name, int columns, int rows)
        {
            key = PrefixKey + name;
            if (name=="waste" || RoomBays.IsStoreShelf(name))
            {
                // Same movable window and grid style as MiscItemDirectory.Trashcan.
                (Window,Grid)=DirectoryUtils.CreateGridWindow(columns,rows);
                Grid.identifier=key;
                Grid.mayInventoryAddItemFunc=(item,_)=>GeneralHelper.IsItemEffectivelyOwned(item);
                Window.Hide();
                return;
            }
            Grid = new GameGridInventory(columns, rows) { identifier = key };
            Grid.mayInventoryAddItemFunc = (item, _) => GeneralHelper.IsItemEffectivelyOwned(item);
            Window = new PixelWindow(false);
            bool onCounter = name is "bench" or "pass" or "rack" or "hood_rail" or "fridge";
            if (onCounter)
            {
                // Same background controls as EmporiumEntry.Start's rear counter.
                // Deliberately leave item renderers and the parent canvas at full alpha.
                float transparency = name is "hood_rail" or "fridge" or "rack" ? 1f : .85f;
                Window.SetTransparency(transparency);
                Grid.SetTransparency(transparency);
            }
            Window.Attach(Grid);
            Window.HideBorder();
            if (onCounter)
            {
                Grid.HideBorder();
                Window.Validate();
            }
            Window.Hide();
        }

        internal void Restore(PlayerStore store)
        {
            if (!store.ModData().TryGetValue(key, out var json)) return;
            var nodes = (JArray)JObject.Parse(json)["saveItems"]!;
            var bag = nodes.Single(n => (string?)n["identifier"] == "save_bag");
            int expected = ((JArray)bag["childItems"]!).Count;
            store.DecodeSaveItem(json, Grid);
            var items=new List<GameItem>();
            Collect(items);
            recovery!.Verify(key,items.Select(i=>(i.uniqueId,i.identifier,i.unitCount)));
            foreach (var item in items)
                if (CookingGameplay.IsWok(item) && !CookingGameplay.TryGetPan(item,out _))
                    throw new InvalidOperationException("Cannot restore pan contents in "+key);
            if (Grid.childItems.Count != expected)
                throw new InvalidOperationException($"{key} restored {Grid.childItems.Count}/{expected}");
        }

        internal string Encode(PlayerStore store)
        {
            try { return store.EncodeSaveItem("save_bag", Grid, Window); }
            finally { if (!ReferenceEquals(Window.childElement, Grid)) Window.Attach(Grid); }
        }

        internal void Collect(List<GameItem> items) => GraphUtils.CollectAllChildrenType<GameItem>(Grid, items);
    }

    // Resolve each time. The pickup grid can be created after opening, or be
    // absent entirely. Never keep an old character's grids in a static list.
    private static Bay? RoomBay(string name)
    {
        if (name == RoomBays.Pickup) return pickup;
        if (RoomBays.IsStoreShelf(name)) return marketShelves[Array.IndexOf(RoomBays.StoreShelves,name)];
        var bay = name switch
        {
            RoomBays.Bench => bench,
            RoomBays.Rack => rack,
            RoomBays.Rail => hoodRail,
            RoomBays.Cold => fridge,
            RoomBays.Waste => waste,
            RoomBays.Pass => pass,
            RoomBays.FirstMount => mounts[0],
            RoomBays.SecondMount => mounts[1],
            _ => throw new ArgumentException("Unknown kitchen inventory "+name)
        };
        return bay ?? throw new InvalidOperationException("Missing kitchen inventory "+name);
    }

    // 101-Rev5 calls LoadGame (and OnGameLoadedNormal) only for existing saves.
    // New games take a separate branch: starting items, skip-intro, perks,
    // then InitialSave. Wait for the run ID and the new inventory to exist.
    [HarmonyPatch(typeof(PlayerStore), "InitialSave")]
    private static class FreshKitchen
    {
        private static void Postfix(PlayerStore __instance)
        {
            if (!PlayerStore.HasInstance || !ReferenceEquals(__instance, PlayerStore.Instance)
                || (ready && ReferenceEquals(owner, __instance))) return;
            Debug.Log("[CookingWall] opening new shop after InitialSave");
            Load();
            CompleteLoad();
        }
    }

    internal static void Load()
    {
        Close(reloading:true);
        try
        {
            awaitingInventory = true;
            owner = PlayerStore.Instance;
            recovery=new RoomRestoreGuard<ItemFeature>(f=>f.parentItemUniqueId);
            recovery.Capture(owner.ModData(),PrefixKey,owner.savedItemFeatureList ?? new List<ItemFeature>(),
                (name,character)=>character ? DirectoryMaster.GetFactory<GameCharacterItem>(name)!=null :
                    DirectoryMaster.GetFactory<GameItem>(name)!=null);
            RememberStore();
            clock.Reset();
            var data = owner.ModData();
            Fixture flags = Fixture.None;
            if (data.TryGetValue(PrefixKey + RoomBays.Installed, out var raw))
                flags = (Fixture)int.Parse(raw);
            if ((flags & ~Repairs.Known) != 0) throw new InvalidOperationException("Unknown kitchen version");
            wall = new KitchenWall(flags);
            EnsureKitchenNetworkUpgradesRegistered();
            NetworkUpgrade.AddMissingAfterLoad();
            if (!IsKitchenUnlocked(owner) && flags == Fixture.None &&
                !recovery.HasKitchenContents(PrefixKey, CookingGameplay.StoveId))
            {
                // Ordinary stores can still purchase the network upgrade. Do not
                // manufacture a hidden stove, add it to GetAllItems or save empty bays.
                RegisterPhone(owner);
                failed = false;
                return;
            }
            bench = new Bay(RoomBays.Bench, wall.Has(Fixture.Worktop) ? 28 : 14, 9);
            rack = new Bay(RoomBays.Rack, 26, 5);
            // Retain both rows and the old origin. Saved columns 0..9 remain valid.
            hoodRail = new Bay(RoomBays.Rail, RoomGeometry.RailColumns, RoomGeometry.RailRows);
            pass = new Bay(RoomBays.Pass,9,3);
            fridge = new Bay(RoomBays.Cold,RoomGeometry.FridgeColumns,RoomGeometry.FridgeRows);
            waste = new Bay(RoomBays.Waste,10,10);
            mounts[0] = new Bay(RoomBays.FirstMount,8,8);
            mounts[1] = new Bay(RoomBays.SecondMount,8,8);
            LoadMarket(owner);
            foreach (var name in RoomBays.Names)
            {
                if (name == RoomBays.Pickup) RestorePickup(owner);
                else if (RoomBays.IsStoreShelf(name)) RoomBay(name)?.Restore(owner);
                else RoomBay(name)!.Restore(owner);
            }
            hoodRail.Grid.mayInventoryAddItemFunc = (i, _) => wall.Has(Fixture.Hood) && GeneralHelper.IsItemEffectivelyOwned(i)
                && CookingGameplay.IsHoodRailItem(i);
            PrepareWaste(waste);
            if (!wall.Has(Fixture.Fridge) && fridge.Grid.childItems.Count > 0)
                throw new InvalidOperationException("Locked fridge has contents");
            PrepareFridge(fridge.Grid);
            for (int i=0;i<2;i++)
            {
                var mount = mounts[i]!;
                if (wall.CanHeat(i) ? !PrepareBurner(i) : mount.Grid.childItems.Count > 0)
                    throw new InvalidOperationException("Invalid stove mount " + i);
            }
            if (!wall.Has(Fixture.Shelf) && rack.Grid.childItems.Count != 0)
                throw new InvalidOperationException("Locked kitchen rack has contents");
            SyncLegacyKitchenUnlock(owner);
            RegisterPhone(owner);
            recovery=null;
            ready = true;
            failed = false;
            Debug.Log($"[CookingWall] loaded {flags} bench={bench.Grid.childItems.Count} rack={rack.Grid.childItems.Count}");
        }
        catch (Exception error) { Fail(error); }
    }

    // Normal runs before the two native inventories are decoded. Room grids must
    // exist then for native feature binding, but physical grants have to wait.
    internal static void CompleteLoad()
    {
        if (!awaitingInventory || !PlayerStore.HasInstance || owner == null ||
            !ReferenceEquals(owner, PlayerStore.Instance)) return;
        awaitingInventory = false;
        if (!ready || failed)
        {
            if (recovery?.HasSavedFeatures == true && EmporiumEntry.Instance is { } shop)
                recovery.ExcludeRestoredItems(shop.GetAllItems().Concat(HiddenStashHelper.GetParkedItems())
                    .Select(i => i.uniqueId));
            return;
        }
        if (IsKitchenUnlocked(owner)) DeliverPendingCareerItems(owner);
    }

    [HarmonyPatch(typeof(PlayerStore), "WriteSlotFile")]
    private static class SaveRoom
    {
        private static void Prefix(PlayerStore __instance)
        {
            if (!ReferenceEquals(__instance, owner) || !PlayerStore.HasInstance ||
                !ReferenceEquals(__instance, PlayerStore.Instance)) return;
            if (!ready)
            {
                // A failed load must leave the original room blobs and their feature records together.
                recovery?.Preserve(__instance.ModData(),__instance.savedItemFeatureList);
                return;
            }
            var items = new List<GameItem>();
            IEnumerable<(int Id,string Name,int Count)> Collect(string name)
            {
                items.Clear();
                RoomBay(name)?.Collect(items);
                return items.Select(i=>(i.uniqueId,i.identifier,i.unitCount));
            }
            string? Encode(string name)
            {
                var bay = RoomBay(name);
                if (RoomBays.IsStoreShelf(name) && (bay==null || bay.Grid.childItems.Count==0)) return null;
                if (name == RoomBays.Pickup)
                {
                    var stock = bay?.Grid.childItems;
                    if (stock == null || stock.Count == 0) return null;
                    if (wall.CanHeat(1) || stock.Count != 1 ||
                        stock[0] is not { identifier: CookingGameplay.StoveId, unitCount: 1 } core ||
                        !GeneralHelper.IsItemOwned(core) || CookingGameplay.NativeMount(core) is not { childItem:null })
                        throw new InvalidOperationException("Invalid K02 pickup contents");
                }
                string raw = bay!.Encode(__instance);
                if (!ready || !ReferenceEquals(owner,__instance) || !PlayerStore.HasInstance ||
                    !ReferenceEquals(__instance,PlayerStore.Instance))
                    throw new InvalidOperationException("Kitchen store changed while encoding "+name);
                return raw;
            }
            try
            {
                RoomRestoreGuard<ItemFeature>.Write(__instance.ModData(),PrefixKey,__instance.savedItemFeatureList,
                    f=>f.parentItemUniqueId,Collect,Encode);
            }
            catch (Exception ex)
            {
                Debug.LogError("[CookingWall] kitchen encode failed " + ex);
                throw;
            }
        }
    }

    [HarmonyPatch(typeof(EmporiumEntry), nameof(EmporiumEntry.GetAllItems))]
    private static class IncludeKitchen
    {
        private static void Postfix(List<GameItem> __result)
        {
            if (!ready || !PlayerStore.HasInstance || !ReferenceEquals(owner, PlayerStore.Instance)) return;
            for (int i=0; i<RoomBays.Names.Count; i++)
                RoomBay(RoomBays.Names[i])?.Collect(__result);
        }
    }
}
#endif






