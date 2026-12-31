#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Recipes opt in with a stable key and actual food data. Without a
    // registration even a full fridge has no overnight candidates.
    private const int FridgeCelsius = 4;
    private const int ColdServingLimit = 10;
    internal delegate string? OvernightMatch(BowlSoup? bowl, FinishedPortion dish);
    static partial void RegisterOvernight(ref OvernightMatch? match);
    static partial void RefreshOvernightProduct(GameItem item, string recipe);

    private static OvernightMatch? BuildOvernightMatch()
    {
        OvernightMatch? match = null;
        RegisterOvernight(ref match);
        return match;
    }

    private static readonly OvernightMatch? overnightMatch = BuildOvernightMatch();
    internal static string? OvernightRecipe(GameItem item)
    {
        if (overnightMatch == null || item.unitCount != 1 || item.IsTag(PartTag)) return null;
        if (item.identifier == BowlId && TryReadSoup(item, out var bowl))
            return overnightMatch(bowl, bowl.Portion);
        if (item.identifier == PlatedFoodId && ReadServing(item) is { IsEmpty:false, IsConsumed:false } dish)
            return overnightMatch(null, dish);
        return null;
    }

    internal static string OvernightLedger(GameItem item) => item.identifier switch
    {
        BowlId => item.ReadTagString(VesselStateTag),
        PlatedFoodId => item.ReadTagString(FinishedTag),
        _ => ""
    };

    internal static OvernightStamp ReadOvernight(GameItem item) =>
        item.IsTag(OvernightDayTag) && item.IsTag(OvernightKindTag)
            ? new OvernightStamp(item.ReadTagInt(OvernightDayTag), item.ReadTagString(OvernightKindTag)) : default;

    internal static void WriteOvernight(GameItem item, OvernightStamp stamp)
    {
        if (stamp == ReadOvernight(item)) return;
        if (stamp.Kind == null)
        {
            item.DisableTag(OvernightDayTag, false);
            item.DisableTag(OvernightKindTag, false);
            return;
        }
        item.ModifyTag(OvernightDayTag, t => t.Enable().SetInt(stamp.Day), false);
        item.ModifyTag(OvernightKindTag, t => t.Enable().SetString(stamp.Kind), false);
    }

    private static void CheckOvernightLedger(GameItem item)
    {
        var stamp = ReadOvernight(item);
        if (stamp.Kind != null && stamp.Recipe(OvernightLedger(item)) == null) WriteOvernight(item, default);
    }

    // Keep this independent of TryReadSoup and ReadServing. Either can use
    // this result to present the finished product without recursing.
    internal static string? OvernightProduct(GameItem item)
    {
        var stamp = ReadOvernight(item);
        if (overnightMatch == null || stamp.Pending || stamp.Kind == null) return null;
        if (item.identifier == BowlId && NativeLiquidTemperature(item) > ColdServingLimit) return null;
        return stamp.Recipe(OvernightLedger(item));
    }

    // Pending soup is normally warm. Only a completed jelly loses its credit
    // on warming, and a cold target must not revive an already thawed bowl.
    private static void ThawJelly(GameItem bowl, double warmest)
    {
        if (warmest <= ColdServingLimit) return;
        var stamp = ReadOvernight(bowl);
        if (stamp.Kind == null || stamp.Pending) return;
        WriteOvernight(bowl, default);
        RefreshBowl(bowl);
    }

    internal static void RegisterColdNight(GameItem item, int day, KitchenPower power)
    {
        if (OvernightRecipe(item) is not { } key) return;
        var stamp = ReadOvernight(item);
        // Older saves can contain a completed stamp on already warm soup.
        if (key == FishJelly && stamp.Kind != null && !stamp.Pending && NativeLiquidTemperature(item) > ColdServingLimit)
            stamp = default;
        WriteOvernight(item, stamp.Leave(day, true, power, key, OvernightLedger(item)));
    }

    internal static void TakeOvernight(GameItem item, int day)
    {
        var before = ReadOvernight(item);
        if (!before.Pending) return;
        string? key = OvernightRecipe(item);
        var after = before.Take(day, true, key, OvernightLedger(item));
        WriteOvernight(item, after);
        if (after.Kind != null) RefreshOvernightProduct(item, key!);
    }
}

internal static partial class WallPreview
{
    internal static bool CurrentKitchen => ready && PlayerStore.HasInstance && owner != null &&
        ReferenceEquals(owner, PlayerStore.Instance);

    // The native Instance getter constructs a new station when none exists.
    // During a store switch even a read must not create a day-zero station.
    private static readonly System.Reflection.FieldInfo? stationField = typeof(StoreStation).GetField("instance",
        System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);

    internal static int PearDay => stationField?.GetValue(null) is StoreStation ? StoreStation.GetDayCounter() : -1;
    private static bool HasStation => CurrentKitchen && stationField?.GetValue(null) is StoreStation;
    private static int KitchenDay() => HasStation ? StoreStation.GetDayCounter() : -1;

    // IsPlayerAffectedByBlackout means "no exemption" even on normal days.
    // Share this distinction with other appliances without charging the player.
    internal static KitchenPower ReadKitchenPower()
    {
        try
        {
            if (!HasStation || StoreStation.Instance?.storeEventManager is not { } events) return default;
            // EndNight updates the shop supply before the late hook. A blackout
            // exemption alone does not keep a damaged reactor running.
            return new KitchenPower(events.IsBlackoutEventActive(), events.IsPlayerAffectedByBlackout(),
                PlayerStore.Instance.isPowerOn);
        }
        catch (Exception) { return default; }
    }

    private static void PrepareFridge(GameGridInventory grid)
    {
        grid.mayInventoryAddItemFunc = (i, _) => GeneralHelper.IsItemEffectivelyOwned(i)
            && !CookingGameplay.IsPantryPack(i)
            && (i.identifier == CookingGameplay.BowlId ? CookingGameplay.OvernightRecipe(i) != null :
                i.IsGameItemType(TypeHelper.FOOD) || i.IsTag(FoodItemHelper.CALORIE_VALUE_TAG)
                || CookingGameplay.IsFinishedFood(i) || CookingGameplay.CanRefrigerateDrink(i));
        grid.onSlotRemoveItemLateFunc += LeavingFridge;
    }

    private static bool DirectlyStored(GameItem item) =>
        CurrentKitchen && item?.parentInventory is { } grid && ColdStorage(grid) &&
        grid.childItems.Contains(item) && GeneralHelper.IsItemEffectivelyOwned(item);

    private static IEnumerable<GameGridInventory> ColdGrids()
    {
        if (HasKitchenFridge) yield return fridge!.Grid;
        if (!HasColdWarehouse) yield break;
        foreach (var shelf in marketShelves)
            if (shelf != null) yield return shelf.Grid;
    }

    internal static void LeaveOvernight()
    {
        int day = KitchenDay();
        if (day < 0 || !(HasKitchenFridge || HasColdWarehouse)) return;
        var power = ReadKitchenPower();
        if (!power.Powered) return;
        // The native getter already copies the whole grid. Each item below
        // comes from that snapshot; recheck its actual parent and ownership.
        foreach (var grid in ColdGrids())
        foreach (var item in grid.childItems)
        {
            try
            {
                if (item.identifier is not (CookingGameplay.PearShipment.Fruit or CookingGameplay.BowlId or
                    CookingGameplay.PlatedFoodId) || !ReferenceEquals(item.parentInventory,grid) ||
                    !GeneralHelper.IsItemEffectivelyOwned(item)) continue;
                CookingGameplay.PearShipment.Leave(item, day);
                CookingGameplay.RegisterColdNight(item, day, power);
            }
            catch (Exception error) { UnityEngine.Debug.LogWarning("[Kitchen overnight] " + error.Message); }
        }
    }

    // Read-only forecast for the next day's customers. Opening or hovering
    // never applies a recipe. A fresh arrival without a closing day cannot count.
    internal static string? OvernightAvailable(GameItem item)
    {
        if (!DirectlyStored(item)) return null;
        string? key = CookingGameplay.OvernightRecipe(item);
        return key != null && CookingGameplay.ReadOvernight(item).Ready(KitchenDay(), key, CookingGameplay.OvernightLedger(item))
            ? key : null;
    }

    internal static IEnumerable<GameItem> OvernightStockItems()
    {
        if (!CurrentKitchen || !(HasKitchenFridge || HasColdWarehouse)) yield break;
        var seen = new HashSet<GameItem>();
        foreach (var grid in ColdGrids())
            foreach (var item in grid.childItems)
                if (ReferenceEquals(item.parentInventory,grid) && seen.Add(item)) yield return item;
        foreach (var bay in new[] { bench, pass, wall.Has(Fixture.Shelf) ? rack : null })
            if (bay != null)
                foreach (var item in bay.Grid.childItems)
                    if (ReferenceEquals(item.parentInventory,bay.Grid) && seen.Add(item)) yield return item;
        if (EmporiumEntry.Instance is { } shop)
            foreach (var item in shop.GetAllItems())
                if (item.parentInventory != null && !ReferenceEquals(item.parentInventory,shop.soldElement) && seen.Add(item))
                    yield return item;
    }

    internal static string? OvernightHint(GameItem item)
    {
        if (!CurrentKitchen || !GeneralHelper.IsItemEffectivelyOwned(item)) return null;
        if (CookingGameplay.OvernightProduct(item) != null) return "已隔夜";
        if (!DirectlyStored(item))
        {
            if (item.identifier != CookingGameplay.PlatedFoodId) return null;
            return CookingGameplay.OvernightRecipe(item) switch
            {
                ColdRecipe.Pudding => "冷藏到明早，布丁就定型了。",
                ColdRecipe.Root => "冷藏到明早，淀粉根会更酸。",
                _ => null
            };
        }
        if (CookingGameplay.OvernightRecipe(item) is not { } key) return null;
        int day = KitchenDay();
        if (day < 0) return null;
        if (CookingGameplay.ReadOvernight(item).Ready(day, key, CookingGameplay.OvernightLedger(item))) return "已隔夜";
        if (ReadKitchenPower().Powered) return "冷藏到明早";
        string appliance = ColdShelf(item.parentInventory) ? "冷链仓" : "冰箱";
        return appliance + (key==ColdRecipe.Pudding ? "没电，布丁无法定型" : "没电，无法冷藏");
    }

    private static void LeavingFridge(GameItem item, GameInventory source, SlotMarker unused)
    {
        if (!CurrentKitchen || !CookingGameplay.ReadOvernight(item).Pending || !ColdStorage(source)) return;
        int day = KitchenDay();
        if (day < 0) return;
        // Expel has detached the item. In all three native inventories its
        // own add callback comes only after the destination has accepted the
        // item, attached the parent and populated its child list. An aborted
        // move may restore the source instead, which must keep the credit.
        var origin = new WeakReference<GameInventory>(source);
        item.onSlotAddItemFunc += Arrived;
        void Arrived(GameItem moved, GameInventory target, SlotMarker slot)
        {
            moved.onSlotAddItemFunc -= Arrived;
            // Moving between two chilled pages, or directly into a fridge,
            // leaves the same pending stamp on the original portion.
            if (day != KitchenDay() || !origin.TryGetTarget(out var original) ||
                !ColdStorage(original) || ColdStorage(target) ||
                !ReferenceEquals(moved.parentInventory, target) || !target.childItems.Contains(moved) ||
                !GeneralHelper.IsItemEffectivelyOwned(moved)) return;
            try { CookingGameplay.TakeOvernight(moved, day); }
            catch (Exception error) { UnityEngine.Debug.LogWarning("[Kitchen overnight] " + error.Message); }
        }
    }
}
#endif
