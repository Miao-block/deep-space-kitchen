#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    internal const string RetiredBaristaId = "cooking_retired_barista";
    private const int BaristaWeekday = 3;
    private const string LastBarista = PrefixKey+"retired_barista.last";
    private static readonly string[] BaristaStock =
    {
        CookingGameplay.CupRackId, CookingGameplay.BottleRackId, CookingGameplay.DrinkChipId,
        CookingGameplay.DrinkCupId, CookingGameplay.DrinkBottleId, "printer_plastic",
        CookingGameplay.JuicerId, CookingGameplay.MixerId, CookingGameplay.TemperId,
        "coffee_bean", "coffee_bean", "cooking_space_yogurt", "cooking_sugar_pod",
        "cooking_green_tea", "cooking_black_tea", "cooking_milk_powder", "cooking_tapioca_pearl",
        "cooking_taro", "cooking_popping", "cooking_coconut", "kotton_fabric", "kotton_fabric",
        CookingGameplay.DrinkCupId, CookingGameplay.DrinkCupId, CookingGameplay.DrinkCupId,
        CookingGameplay.DrinkBottleId, "printer_plastic", "printer_plastic"
    };

    static partial void AddBaristaPacks(List<string> stock,int tier);

    private static void RegisterBarista()
    {
        if (OutOfStockSignHelper.Merchants.Any(m=>m.id==RetiredBaristaId)) return;
        OutOfStockSignHelper.Merchants.Add(new OutOfStockSignHelper.Merchant
        {
            id=RetiredBaristaId, weekday=BaristaWeekday, name=()=>"退休咖啡师",
            isUnlocked=()=>PlayerStore.HasInstance && IsKitchenUnlocked(PlayerStore.Instance)
        });
    }

    private static bool BaristaVisited(PlayerStore store,int day) =>
        store.ModData().TryGetValue(LastBarista,out var raw) && int.TryParse(raw,out int visit) && visit==day;

    internal static string BaristaForecast(PlayerStore store,int day)
    {
        if (BaristaVisited(store,day)) return "咖啡师今日已到访";
        if (OutOfStockSignHelper.IsTurnedAway(RetiredBaristaId)) return "咖啡师已谢绝";
        return day%7==BaristaWeekday ? "咖啡师今日来访" : "咖啡师每周三来访";
    }

    private static void AddBaristaVisit(StoreClientManager manager,PlayerStore store)
    {
        int day=Math.Max(1,StoreStation.GetDayCounter());
        if (day%7!=BaristaWeekday || !IsKitchenUnlocked(store) || BaristaVisited(store,day) ||
            manager.clientStack.Any(c=>c.identifier==RetiredBaristaId) ||
            OutOfStockSignHelper.IsTurnedAway(RetiredBaristaId)) return;
        var client = new StoreClient
        {
            identifier=RetiredBaristaId, displayName="退休咖啡师",
            spriteName=SpriteDict.GetRandomChefFemaleSpriteName(),
            clientFaction=StoreClient.FACTION_LOWER, clientIntent=StoreClient.ClientIntent.SELL,
            nonShootable=true, cooldown=0
        };
        ModHelper.SetClientSource(client,ModEntry.Id);
        StoreClientFactionSetup.InitLowerLevelCitizen(client);
        client.clientItemFeatureBuying.Add("premiumBuy15");
        client.mainDialogue.SetText(client.displayName,
            LocHelper.GetLocalizedDialogue("dialog_retired_generic_1")).SetEndAction(()=>
        {
            if (!PlayerStore.HasInstance || !ReferenceEquals(store,PlayerStore.Instance) ||
                !ReferenceEquals(client,CookingGameplay.AtCounter()) || day!=Math.Max(1,StoreStation.GetDayCounter()) ||
                BaristaVisited(store,day)) return;
            store.ModData()[LastBarista]=day.ToString();
            var stock=new List<string>{BaristaStock[0],BaristaStock[1]};
            if (EmporiumEntry.Instance != null && !EmporiumEntry.Instance.HaveItem(DrinkManualId))
                stock.Insert(0, DrinkManualId);
            AddBaristaPacks(stock,KitchenTier(store));
            stock.AddRange(BaristaStock.Skip(2));
            foreach (var id in stock)
            {
                var item=ModHelper.SpawnItem(id);
                if (item!=null && !store.TryAddDirectSellingItemToTable(item,false,false,false,0) && item.parentInventory==null)
                    item.Destroy();
            }
            client.OnIntroduced();
        });
        client.AddBasicDialog();
        client.CompleteClientCreation();
        GuestPortraits.TryUse(client, RetiredBaristaId);
        manager.TryAddClient(client,true);
    }
}
#endif
