#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string GuildId = ModEntry.Id + ".cooks_guild";
    private const string PermitKey = PrefixKey + "permits";
    private const string VisitDayKey = PrefixKey + "guild_next";
    // Legacy 0.4.3 permit dialogue only. AddGuildVisit now delegates to the
    // independent promotion path in ChefPromotion; these are not career gates.
    private const int GuildFee = 150, ReturnDelay = 3, FirstDay = 3, GuaranteedDay = 7, AssetGate = 800;

    // 0.4.3 saved chef / health as bits. Honour both together, credit any single
    // fee already paid. A malformed value must never result in a second charge.
    [Flags]
    private enum Permit { None = 0, Chef = 1, Health = 2, Both = Chef | Health }
    private static Permit? Permits(PlayerStore store)
    {
        if (!store.ModData().TryGetValue(PermitKey, out var raw)) return Permit.None;
        return int.TryParse(raw, out int value) && value is >= 0 and <= (int)Permit.Both
            ? (Permit)value : null;
    }

    internal static bool GuildLicensed(PlayerStore store) =>
        store != null && ReferenceEquals(store, PlayerStore.Instance) && IsKitchenUnlocked(store);

    internal static bool GuildDisplayed(PlayerStore store) =>
        DisplayedChefTier(store) >= 1;

    // Legacy showcase check, unused by both III walk-ins (Meal.Upstairs) and
    // IV appointments (CharterRule). Neither route requires an item over 200.
    internal static bool GuildLuxury(PlayerStore store) =>
        ReferenceEquals(store,PlayerStore.Instance) && EmporiumEntry.Instance?.showcaseElement is { } grid &&
        grid.childItems.Any(i => (i.IsGameItemType("LUXURY_ITEM") || i.IsTag("LUXURY_ITEM")) &&
            i.GetNegociatedValue() > 200);

    private static bool CameraWaiting(PlayerStore store) =>
        !wall.Has(Fixture.Camera) && GuildLicensed(store);

    private static void InstallGift()
    {
        var store = owner;
        if (!ready || store == null || !ReferenceEquals(store, PlayerStore.Instance) ||
            !InKitchen || movingParts.Count != 0 || !CameraWaiting(store)) return;
        if (wall.TryInstall(Fixture.Camera, next =>
        {
            store.ModData()[PrefixKey + "installed"] = ((int)next).ToString();
            return true;
        }))
        {
            dirty = true;
            SpeakCamera("老板，我是协会派来的学徒。我没联网，学做菜就靠看你了。咱俩谁先看懂谁吱一声。");
        }
    }

    private static int GuildPrice(Permit held) => held switch
    {
        Permit.Chef => GuildFee - 40, Permit.Health => GuildFee - 20,
        Permit.Both => 0, _ => GuildFee
    };

    private static string RegisterPermits(PlayerStore store, Permit held, bool accept)
    {
        if (Permits(store) != held || held == Permit.Both)
            return "你的店已经在名册里了，钱自己收好，不用重复交。";
        int price = GuildPrice(held);
        if (!accept || store.GetCash() < price)
        {
            store.ModData()[VisitDayKey] = (StoreStation.GetDayCounter() + ReturnDelay).ToString();
            return !accept ? "行，那我三天后再过来一趟。"
                : "信用点不够。等凑齐了再办吧，我三天后再来。";
        }
        store.ModData()[PermitKey] = ((int)Permit.Both).ToString();
        store.ModCash(-price, false);
        dirty = true;
        RegisterPhone(store);
        bool filled = DeliverGuildPapers(store);
        UnityEngine.Debug.Log($"[COOKING_GUILD] registered price={price} papers={filled}");
        return (filled ? "办好了，执照和维修站的明信片放你柜台上了。" : "执照已经登记好了。你柜台现在放不下，腾出空位后下次开门我再补送过来。")
            + (wall.Has(Fixture.Camera) ? "协会那台学徒机还在你厨房呢，接着用吧。" : "协会送你一台离线学徒机，后厨左上角就能装。它跟着你学做菜，你不用给它开工资。")
            + "把执照摆进展示柜再开门，食客和食材供货商就会找上门来。";
    }

    private static void AddGuildVisit(StoreClientManager manager, PlayerStore store)
    {
        if (!IsKitchenUnlocked(store)) return;
        DeliverPendingCareerItems(store);
        AddPromotionVisit(manager, store);
        AddRetiredChefVisit(manager, store);
        AddBaristaVisit(manager, store);
    }
}
#endif
