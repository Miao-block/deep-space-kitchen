#if COOKING_WALL
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private sealed class NewsClock { internal int Day; }
    private static readonly ConditionalWeakTable<StoreEventManager,NewsClock> newsClocks=new();

    // Queued events activate before StoreEvent.currentDay advances. Random
    // events activate after it advances. Both are valid until the next refresh.
    internal static void NewsRefreshed(StoreEventManager events)
    {
        if(stationField?.GetValue(null) is StoreStation station&&ReferenceEquals(station.storeEventManager,events))
            newsClocks.GetValue(events,_=>new NewsClock()).Day=station.dayCounter;
    }

    // The Instance getter would create a station during a save switch.
    internal static StoreEventManager? KitchenEvents(PlayerStore store,int day)
    {
        if(day<1||!HasStation||!ReferenceEquals(owner,store))return null;
        var station=StoreStation.Instance;
        if(station.dayCounter!=day||station.storeEventManager is not { } events)return null;
        // Loading a mid-day save may restore an already active list without calling OnDayStart.
        return newsClocks.TryGetValue(events,out var clock)&&clock.Day!=day?null:events;
    }
}

internal static partial class CookingGameplay
{
    private const string SupplyDayKey=ModEntry.Id+".event_goods.v1.day";

    private sealed class EventGood
    {
        internal readonly string Event,Seller,Item,Line;
        internal EventGood(string key,string seller,string item,string line)=>
            (Event,Seller,Item,Line)=(key,seller,item,line);
    }

    private static readonly EventGood[] NewsGoods=
    {
        new("water_treatment_breakdown","ration","cooking_rice_cake","水厂故障，达夫雷多带一份压缩米糕"),
        new("badNutrifruitHarvest","ration","cooking_starch_root","营养果歉收，达夫雷多带一根淀粉根"),
        new("miner_return_ice_asteroid","import","cooking_pectin_jam","冰矿船返航，进口商多带一罐果胶酱")
    };

    // Keep a missing game method inside the optional news path, including JIT lookup.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static EventGood? ReadEventGoods(PlayerStore store,int day,string seller)
    {
        var events=WallPreview.KitchenEvents(store,day);
        if(events==null)return null;
        foreach(var good in NewsGoods)
        {
            if(good.Seller!=seller||!events.IsEventActive(good.Event)||!DirectoryMaster.Has<GameItem>(good.Item))continue;
            var active=events.GetActiveEvent(good.Event);
            if(active!=null&&active.duration>0&&active.startDay<=day)return good;
        }
        return null;
    }

    private static string PowerNotice(PlayerStore store,int day)
    {
        try
        {
            if(WallPreview.KitchenEvents(store,day)==null)return "";
            var state=WallPreview.ReadKitchenPower();
            if(!state.Known||!state.StationBlackout)return "";
            return state.LocalBlackout?"\n供电　全站停电，后厨也停电了":"\n供电　全站停电，店里有备用电";
        }
        catch(Exception) {return "";}
    }

    private static void AddEventGood(PlayerStore store,StoreClient seller,int day,VisitorDay plan,
        EventGood? planned,List<string> stock)
    {
        if(planned==null||planned!=NewsFor(store,day,WallPreview.KitchenTier(store),plan))return;
        // Consume this day's single offer before item factories run. A restored
        // counter, a sold-out page or a failed placement must not grant a second.
        bool AlreadyOffered(GameItem i)=>i.identifier==planned.Item&&!GeneralHelper.IsItemOwned(i);
        var shop=EmporiumEntry.Instance;
        if(shop?.frontInvinvElement==null||shop.backInvinvElement==null)return;
        bool present=StockPageHelper.GetHeldItems(seller).Any(AlreadyOffered)||
            shop.GetCountersItems().Any(AlreadyOffered);
        store.ModData()[SupplyDayKey]=day.ToString();
        if(!present)stock.Add(planned.Item);
    }
}

[HarmonyPatch(typeof(StoreEventManager),nameof(StoreEventManager.OnDayStart))]
internal static class NewsDayStart
{
    private static void Postfix(StoreEventManager __instance)=>WallPreview.NewsRefreshed(__instance);
}
#endif
