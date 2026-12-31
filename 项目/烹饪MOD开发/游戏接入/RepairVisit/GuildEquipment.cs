#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // Historic single-item delivery menu, not connected to the active phone.
    // The retired chef uses the native merchant quote, not this surcharge.
    private const int EquipmentPercent = 125;
    private readonly struct GuildTool
    {
        internal readonly string Id, Name;
        internal readonly int Price;
        internal GuildTool(string id, string name, int value)
        {
            Id = id;
            Name = name;
            Price = Math.Max(value + 1, checked((value * EquipmentPercent + 99) / 100));
        }
    }

    private static void AddEquipmentMenu(Dialogue intro, Func<Dialogue, string, string, Dialogue> section,
                                         Action<Dialogue> hangUp, Action<Dialogue, GuildTool> sell)
    {
        var list = section(intro, "补购厨具", "每次通话送一件，价格已含配送费。你需要什么？");
        var pots = section(list, "锅具和锅盖", "四种锅都能用伸缩锅盖。先把锅放上灶，再把盖子拖到锅上。");
        var fry = section(pots, "炒锅 / 平底锅", "需要哪一种？");
        sell(fry, new(CookingGameplay.WokId, "炒锅", 55));
        sell(fry, new(CookingGameplay.FryingPanId, "平底锅", 42));
        hangUp(fry);
        var stew = section(pots, "炖锅 / 煮锅", "炖锅容量 5 升，煮锅容量 10 升，需要哪一种？");
        sell(stew, new(CookingGameplay.StewPotId, "炖锅", 72));
        sell(stew, new(CookingGameplay.BoilingPotId, "煮锅", 85));
        hangUp(stew);
        sell(pots, new(CookingGameplay.LidId, "伸缩锅盖", 14));
        hangUp(pots);

        var tools = section(list, "刀具、砧板和碗勺", "炒勺用来翻炒，汤勺和搪瓷碗用来盛汤，需要哪一样？");
        var prep = section(tools, CookingGameplay.KnifeName + " / 备菜板", "已有原版厨刀或切肉刀，也能用备菜板切菜。");
        sell(prep, new(CookingGameplay.KnifeId, CookingGameplay.KnifeName, 20));
        sell(prep, new(CookingGameplay.BoardId, "备菜板", 18));
        hangUp(prep);
        sell(tools, new(CookingGameplay.SpatulaId, "炒勺", 12));
        var soup = section(tools, "汤勺 / 搪瓷碗", "汤勺和搪瓷碗分开卖。你缺哪样？");
        sell(soup, new(CookingGameplay.LadleId, "汤勺", 11));
        sell(soup, new(CookingGameplay.BowlId, "搪瓷碗", 4));
        hangUp(soup);
        hangUp(tools);

        var serving = section(list, "餐盘和包装机", "盘子用来装热菜，真空包装机买机器就送包装袋。");
        sell(serving, new(CookingGameplay.PlateId, "空盘", 2));
        sell(serving, new(CookingGameplay.PackagerId, "真空辐照包装机", 160));
        hangUp(serving);
        hangUp(list);
    }

    private static string BuyEquipment(PlayerStore store, GuildTool tool, Func<bool> valid)
    {
        const string noStock = "库房暂时没找到这件货，没扣你的钱，回头再打吧。";
        if (!valid() || tool.Id == CookingGameplay.StoveId || EmporiumEntry.Instance is not { } shop ||
            bench is not { } table) return noStock;
        if (store.GetCash() < tool.Price) return "你的信用点不够，凑齐了再打过来吧。";
        GameItem? item = null;
        try
        {
            item = ModHelper.SpawnItem(tool.Id);
            if (item == null || item.parentInventory != null || item.unitCount != 1 ||
                item.identifier != tool.Id) return noStock;
            ModHelper.SetItemOwnerShip(item, true);
            if (!GeneralHelper.IsItemOwned(item) || item.GetNegociatedValue() > tool.Price) return noStock;
            // Recheck after the item factory and its hooks, before touching either inventory.
            if (!valid() || !ReferenceEquals(shop, EmporiumEntry.Instance) || !ReferenceEquals(table, bench) ||
                store.GetCash() < tool.Price) return "这张单子过期了，请重新拨号。";
            string place;
            if (shop.invElement != null && CookingGameplay.RoomMove(item, shop.invElement)) place = "背包";
            else if (CookingGameplay.RoomMove(item, table.Grid)) place = "厨房工作台";
            else return "你的背包和厨房工作台都放不下了，腾出空位再打来，本次未扣款。";
            store.ModCash(-tool.Price, false);
            return $"已送到，{tool.Name}放在你的{place}里了，共收 {tool.Price} 信用点。";
        }
        catch (Exception error) when (item?.parentInventory == null)
        {
            UnityEngine.Debug.LogWarning($"[COOKING_GUILD] supply={tool.Id} failure={error.Message}");
            return noStock;
        }
        finally
        {
            if (item != null && item.parentInventory == null) item.Destroy();
        }
    }
}
#endif
