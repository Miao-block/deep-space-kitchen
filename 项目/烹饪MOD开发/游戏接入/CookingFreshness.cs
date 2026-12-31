using ProbablyStolenCooking.Preservation;
using FreshRules = ProbablyStolenCooking.Preservation.Rules;
using FreshStorage = ProbablyStolenCooking.Preservation.Storage;

namespace ProbablyStolenCooking.Integration;

// Build with -p:CookingFreshness=true only for a separate, disposable test save.
// No Harmony stack patch is compiled into the default build.
internal static partial class CookingGameplay
{
#if COOKING_FRESHNESS
    internal static bool FreshnessEnabled => true;
#else
    internal static bool FreshnessEnabled => false;
#endif
    private const string ExpiredTag = ModEntry.Id + ".expired.v1";
    private const string FreshLine = "\n【试验保鲜】";
    private static readonly FreshRules ShelfLife = new();

    // Called only by this mod's raw ingredient factory. The game sets MOD_ID_TAG later.
    private static GameItem InitializePantryFreshness(GameItem item)
    {
        if (!FreshnessEnabled || !ShelfLife.Raw(item.identifier))
            return item;
        int day = StoreStation.GetDayCounter();
        if (day >= 0 && StoreStation.Instance != null && !HasRecord(item))
            WriteFreshness(item, ShelfLife.NewRaw(item.identifier, day));
        item.onLoaded += ValidatePantryOnLoad;
        return item;
    }

    private static bool HasRecord(GameItem item) =>
        item.state.dict.ContainsKey(FreshRules.Tag) || item.state.dict.ContainsKey(ExpiredTag);

    private static bool ScopedPantry(GameItem item) =>
        item != null && item.identifier != null && ShelfLife.Raw(item.identifier) &&
        item.IsTag(ModHelper.MOD_ID_TAG) && item.ReadTagString(ModHelper.MOD_ID_TAG) == ModEntry.Id &&
        !item.IsTag("FISH_GROUP_TAG") && !item.IsTag("FISH_ROE_TAG") &&
        !item.IsTag("FISH_FERTILIZED_TAG") && !item.IsTag("ITEM_MEDICAL_TAG") &&
        !item.IsGameItemType("MEDICAL") && !item.IsTag("LIQUID_CONTAINER_TAG");

    // No inference from the display name. Reject disabled tags and modified overlays.
    private static Stamp? ReadFreshness(GameItem item, int today)
    {
        if (!item.state.TryGetTag(FreshRules.Tag, out var tag) || !tag.valueEnabled ||
            !item.IsTag(FreshRules.Tag) || item.ReadTagString(FreshRules.Tag) != tag.GetString())
            return null;
        if (ShelfLife.Restore(ModEntry.Id, item.identifier, false, today, tag.GetString(), null,
                out var stamp) != RestoreStatus.Restored || stamp == null ||
            item.IsTag(ExpiredTag) != stamp.Rotten || item.state.IsTag(ExpiredTag) != stamp.Rotten)
            return null;
        return stamp;
    }

    private static void WriteFreshness(GameItem item, Stamp state)
    {
        item.ModifyTag(FreshRules.Tag, t => t.Enable().SetString(state.Encode()), false);
        if (state.Rotten)
            item.ModifyTag(ExpiredTag, t => t.Enable(), false);
        DescribeFreshness(item, state);
    }

    private static void DescribeFreshness(GameItem item, Stamp? state)
    {
        string original = item.shortDescription ?? "";
        int start = original.IndexOf(FreshLine, StringComparison.Ordinal);
        if (start >= 0) original = original.Substring(0, start);
        string note = state == null ? "保鲜记录异常，暂停投料。" :
            state.Rotten ? "已腐烂，不能切配或投料。" :
            $"常温存放至第 {state.ExpiresOn(ShelfLife, FreshStorage.Ambient)} 日失效。";
        item.shortDescription = original + FreshLine + note;
    }

    private static void ValidatePantryOnLoad(GameItem item)
    {
        if (!FreshnessEnabled || !ScopedPantry(item) || !HasRecord(item)) return;
        var stamp = ReadFreshness(item, StoreStation.GetDayCounter());
        DescribeFreshness(item, stamp);
        if (stamp == null) log?.Log("[COOKING_FRESHNESS_INVALID] " + item.identifier);
    }

    private static bool FreshForKitchen(GameItem item)
    {
        if (!FreshnessEnabled || !ScopedPantry(item) || !HasRecord(item)) return true;
        int today = StoreStation.GetDayCounter();
        var stamp = ReadFreshness(item, today);
        return stamp != null && !stamp.Rotten && stamp.Day == today;
    }

    // EndNight fires this before BeginDay increments dayCounter. No fridge credit until
    // fridge admission and power can be verified. No conversion or inventory mutation.
    internal static void SettleFreshnessNight()
    {
        if (!FreshnessEnabled || StoreStation.Instance == null) return;
        int day = StoreStation.GetDayCounter();
        if (day < 0 || day == int.MaxValue) return;
        int target = day + 1;
        foreach (var item in OwnedItems().Where(ScopedPantry).ToArray())
        {
            try
            {
                if (!HasRecord(item) || item.IsTag(PartTag)) continue;
                var stamp = ReadFreshness(item, target);
                if (stamp == null)
                {
                    DescribeFreshness(item, null);
                    log?.Log("[COOKING_FRESHNESS_INVALID] " + item.identifier);
                    continue;
                }
                if (stamp.Rotten || stamp.Day == target) continue;
                // Older valid records missed by the inventory scan age at ambient rate.
                while (!stamp.Rotten && stamp.Day < target)
                {
                    var storage = FreshStorage.Ambient;
#if COOKING_WALL
                    if (stamp.Day + 1 == target && WallPreview.Refrigerated(item))
                        storage = FreshStorage.Chilled;
#endif
                    stamp = stamp.Overnight(ShelfLife, stamp.Day + 1, storage, false);
                }
                WriteFreshness(item, stamp);
            }
            catch (Exception error)
            {
                log?.Log("[COOKING_FRESHNESS_ERROR] " + item.identifier + " " + error.Message);
            }
        }
    }

    internal static bool FreshnessAllowsStack(GameItem left, GameItem right)
    {
        if (!FreshnessEnabled) return true;
        bool a = ScopedPantry(left) && HasRecord(left);
        bool b = ScopedPantry(right) && HasRecord(right);
        if (!a && !b) return true;
        if (!a || !b || left.identifier != right.identifier ||
            left.IsTag(PartTag) || right.IsTag(PartTag) || left.unitValue != right.unitValue ||
            left.unitBaseValue != right.unitBaseValue || left.name != right.name ||
            left.shortDescription != right.shortDescription ||
            !SameFreshTags(left.state, right.state) || !SameFreshTags(left.modifiedState, right.modifiedState))
            return false;
        int day = StoreStation.GetDayCounter();
        var first = ReadFreshness(left, day);
        var second = ReadFreshness(right, day);
        return first != null && second != null && first.Day == day && second.Day == day &&
            !first.Rotten && !second.Rotten && first.Encode() == second.Encode();
    }

    private static bool SameFreshTags(TagSystem left, TagSystem right)
    {
        if (left.dict.Count != right.dict.Count) return false;
        foreach (var pair in left.dict)
        {
            var a = pair.Value;
            if (!right.dict.TryGetValue(pair.Key, out var b) || a == null || b == null ||
                a.valueEnabled != b.valueEnabled || a.valueInt != b.valueInt || a.valueLong != b.valueLong ||
                a.valueBool != b.valueBool || a.valueFloat != b.valueFloat || a.valueDouble != b.valueDouble ||
                a.GetString() != b.GetString())
                return false;
        }
        return true;
    }
}

#if COOKING_FRESHNESS
[HarmonyLib.HarmonyPatch(typeof(GameItem), nameof(GameItem.MayStack))]
internal static class PantryStackGuard
{
    private static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
    {
        if (__result) __result = CookingGameplay.FreshnessAllowsStack(__instance, __0);
    }
}
#endif
