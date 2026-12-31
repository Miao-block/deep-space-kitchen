#if COOKING_WALL
using HarmonyLib;
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using UnityEngine;
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string MarketKey=PrefixKey+"produce.v1";
    private const string Invitation=MarketKey+".invited";
    private const string Introduction=MarketKey+".introduced";
    private static readonly Bay?[] marketShelves=new Bay?[MarketStorage.Pages];
    private static MarketLedger? market;
    private static string? marketRaw;
    private static int marketReceiptDay;
    private static bool receiving;
    private static string marketNotice="";

    private static void LoadMarket(PlayerStore store)
    {
        if (RoomBays.StoreShelves.Length!=marketShelves.Length)
            throw new InvalidOperationException("Warehouse layout mismatch");
        var data=store.ModData();
        if (data.TryGetValue(MarketKey,out var text))
        {
            marketRaw=text;
            // A bad or future ledger must never be mistaken for a new shop.
            // Permit access to surviving physical stock, but freeze purchases.
            try
            {
                var read=JsonConvert.DeserializeObject<MarketLedger>(text);
                if (read?.Valid(store.runID,Math.Max(1,StoreStation.GetDayCounter()))==true) market=read;
            }
            catch (JsonException) { }
            if (market==null) Debug.LogError("[CookingMarket] invalid ledger, retaining original bytes");
        }
        else if (!RoomBays.StoreShelves.Any(n=>data.ContainsKey(PrefixKey+n)) &&
                 !string.IsNullOrWhiteSpace(store.runID))
            market=new MarketLedger{Run=store.runID};
        for(int i=0;i<marketShelves.Length;i++)
            if(data.ContainsKey(PrefixKey+RoomBays.StoreShelves[i])) EnsureMarketShelf(i);
    }

    private static Bay EnsureMarketShelf(int index)
    {
        if(marketShelves[index] is { } existing)return existing;
        var shelf=new Bay(RoomBays.StoreShelves[index],10,MarketStorage.Rows(index));
        // Upgrades keep the original grid. Check its current status at removal,
        // and retain the general warehouse admission rules at every tier.
        shelf.Grid.onSlotRemoveItemLateFunc+=LeavingFridge;
        return marketShelves[index]=shelf;
    }

    private static bool HasColdWarehouse=>CurrentKitchen && !failed && !awaitingInventory &&
        market is { Storage:5 } && owner!.runID==market.Run;

    private static bool ColdShelf(GameInventory? grid)
    {
        if(grid==null || !HasColdWarehouse)return false;
        foreach(var bay in marketShelves)
            if(ReferenceEquals(bay?.Grid,grid))return true;
        return false;
    }

    private static int MarketFill(int index)=>marketShelves[index] is not { } bay?0:
        Math.Clamp(SpriteHelper.GetInventoryCapacity(bay.Grid),0,100);

#if COOKING_DINER
    static partial void FindDinnerShelf(GameGridInventory grid,ref string label)
    {
        for(int i=0;i<marketShelves.Length;i++)
            if(ReferenceEquals(marketShelves[i]?.Grid,grid)){label="食品仓"+(i+1);return;}
    }

    static partial void AddDiningStorage(List<GameGridInventory> grids)
    {
        if(!ready || failed || awaitingInventory || receiving || MarketActive || market==null ||
            owner==null || !PlayerStore.HasInstance || !ReferenceEquals(owner,PlayerStore.Instance) ||
            owner.runID!=market.Run || !IsKitchenUnlocked(owner))return;
        for(int i=0;i<MarketStorage.ShelfCount(market.Storage);i++)
            if(marketShelves[i] is { } shelf && !grids.Contains(shelf.Grid))grids.Add(shelf.Grid);
    }
#endif

    private static int ShelfCount
    {
        get
        {
            int count=MarketStorage.ShelfCount(market?.Storage??0);
            for(int i=marketShelves.Length-1;i>=count;i--)
                if(marketShelves[i]!=null) return i+1;
            return count;
        }
    }

    private static void HideMarketShelves()
    {
        foreach(var bay in marketShelves)
            if(bay?.Window.rectTransform!=null && bay.Window.IsVisible()) bay.Window.Hide();
    }

    private static void UnloadMarket()
    {
        for(int i=0;i<marketShelves.Length;i++)
        {
            if(marketShelves[i]?.Window.rectTransform!=null) marketShelves[i]!.Window.Destroy();
            marketShelves[i]=null;
        }
        market=null; marketRaw=null; marketReceiptDay=0; marketNotice="";
    }

    private static MarketBuyer Shopper(PlayerStore store)
    {
        var data=store.ModData();
        bool Introduced(string key)=>data.TryGetValue(key,out var run) && run==store.runID;
        int day=StoreStation.GetDayCounter();
        return new MarketBuyer(store.runID,day,store.GetCash(),KitchenTier(store),Reputation(store),
            StoreReputation.GetLLReputation(),StoreReputation.GetULReputation(),StoreReputation.GetBMReputation(),
            Introduced(Invitation),Introduced(Introduction));
    }

    private static bool MarketAtRest(PlayerStore store)
    {
        if(!ready || failed || awaitingInventory || !ReferenceEquals(owner,store) || !PlayerStore.HasInstance ||
            !ReferenceEquals(store,PlayerStore.Instance) || string.IsNullOrWhiteSpace(store.runID) ||
            store.playerLocation!=PlayerStore.PlayerLocation.IN_STORE ||
            store.storeState is not (PlayerStore.StoreState.MORNING or PlayerStore.StoreState.CLOSED) ||
            store.currentClientInstance!=null || !IsKitchenUnlocked(store) || ChemicalHelper.IsNightSimulationRunning)
            return false;
#if COOKING_DINER
        if(CookingGameplay.MealTableOpen)return false;
#endif
        return true;
    }

    private static bool CanSettleMarket(PlayerStore store,MarketPlan plan)=>
        MarketAtRest(store) && market!=null && plan.Matches(market,Shopper(store)) &&
        (store.ModData().TryGetValue(MarketKey,out var raw)?raw:null)==marketRaw;

    // The synchronous game callbacks in AcceptUnchecked may trigger another
    // request. Neither a second transfer nor a save can see a partial receipt.
    [HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.SaveGame))]
    private static class ReceiptSave
    {
        private static bool Prefix(PlayerStore __instance)=>!receiving || !ReferenceEquals(__instance,owner);
    }

    private static bool SettleMarket(MarketPlan plan,bool carry,out string reason)
    {
        reason="货单已变，请重新核对。";
        if(receiving || owner is not { } store || !CanSettleMarket(store,plan))return false;
        receiving=true;
        var packing=new MarketPacking();
        var data=store.ModData();
        int before=store.GetCash();
        bool changed=false;
        try
        {
            string raw=JsonConvert.SerializeObject(plan.After);
            if(plan.Goods.Count>0)
            {
                IEnumerable<GameGridInventory> Targets()
                {
                    if(carry)
                    {
                        if(EmporiumEntry.Instance.invElement is GameGridInventory bag)yield return bag;
                        yield break;
                    }
                    for(int i=0;i<MarketStorage.ShelfCount(plan.Before.Storage);i++)
                        yield return EnsureMarketShelf(i).Grid;
                    if(bench!=null)yield return bench.Grid;
                }
                if(!packing.Prepare(store,plan,Targets().ToArray(),out reason))return false;
                if(!CanSettleMarket(store,plan))return false;
                if(!packing.PutAway() || !CanSettleMarket(store,plan))
                {reason="入库未完成，原单未变。";return false;}
            }
            changed=true;
            if(plan.Debit!=0)store.ModCash(-plan.Debit,false);
            if(store.GetCash()!=before-plan.Debit || !MarketAtRest(store) ||
                !packing.Complete() || !ReferenceEquals(plan.Before,market) ||
                (data.TryGetValue(MarketKey,out var old)?old:null)!=marketRaw)
                throw new InvalidOperationException("Market receipt changed during payment");
            data[MarketKey]=raw;
            market=plan.After; marketRaw=raw;
            packing.Confirmed=true;
            reason=plan.Message;
            return true;
        }
        catch(Exception ex)
        {
            reason="这笔交易未完成，请核对货单。";
            Debug.LogError("[CookingMarket] transaction: "+ex);
            return false;
        }
        finally
        {
            try
            {
                if(!packing.Confirmed)
                {
                    if(changed)
                    {
                        store.playerCash=before;
                        if(marketRaw==null)data.Remove(MarketKey); else data[MarketKey]=marketRaw;
                    }
                    packing.Discard();
                }
            }
            finally {receiving=false;}
        }
    }

    private static int MarketOnHand(string item)
    {
        var shop=EmporiumEntry.Instance;
        var seen=new HashSet<int>();
        int count=0;
        foreach(var i in shop.GetAllItems())
            if(i!=null && i.identifier==item && i.uniqueId>0 && seen.Add(i.uniqueId) &&
                GeneralHelper.IsItemEffectivelyOwned(i) && !ReferenceEquals(i.parentInventory,shop.soldElement))
                count+=i.unitCount;
        return count;
    }

    private static void ReceiveMarketDay(PlayerStore store)
    {
        if(market==null || receiving || !MarketAtRest(store) ||
            store.storeState!=PlayerStore.StoreState.MORNING)return;
        int day=StoreStation.GetDayCounter();
        if(day<=marketReceiptDay || !market.Valid(store.runID,day))return;
        marketReceiptDay=day;
        var notices=new List<string>();
        foreach(int id in market.Pending.Where(p=>p.Day<=day).OrderBy(p=>p.Day).Select(p=>p.Id).ToArray())
        {
            var p=MarketOrders.Receive(market,Shopper(store),id,out string note);
            if(p==null || !SettleMarket(p,false,out note))
            {notices.Add("待领 #"+id+" · "+note);continue;}
            notices.Add(note);
        }
        if(market.Route!=MarketRoute.Off && market.RouteDay<day)
        {
            var order=MarketOrders.Supply(market,Shopper(store),MarketOnHand(MarketCatalog.Meat),out var notice);
            if(order!=null)SettleMarket(order,false,out notice);
            notices.Add(notice);
        }
        marketNotice=string.Join("  ",notices);
    }

    // The existing importer and cartel each introduce the buyer only after a
    // real paid purchase. Seeing the offer, a rejected wholesale, or spawning
    // an identical item in the test kit cannot mint a recommendation.
    private sealed class MarketReferral
    {
        private readonly PlayerStore shop;
        private readonly StoreClient seller;
        private readonly string run,key;
        private readonly int day,after;
        private readonly (GameItem item,int id)[] goods;
        private MarketReferral(PlayerStore store,StoreClient source,string entry,int cash,GameItem[] stock)
        {
            shop=store;seller=source;run=store.runID;key=entry;day=StoreStation.GetDayCounter();
            after=cash;goods=stock.Select(i=>(i,i.uniqueId)).ToArray();
        }
        internal static MarketReferral? Before(PlayerStore? store,GameItem? item)
        {
            if(store==null || !ready || !ReferenceEquals(store,owner) ||
                CookingGameplay.AtCounter() is not { } seller || seller.isBusinessComplete)return null;
            string? key=seller.identifier switch {
                ModEntry.Id+".supplier.import"=>Invitation,
                ModEntry.Id+".supplier.cartel"=>Introduction,
                _=>null};
            if(key==null || store.ModData().ContainsKey(key) || (item==null && !seller.isOfferWholesale))return null;
            var stock=item==null?EmporiumEntry.Instance.GetAllNonOwnedItem().ToArray():new[]{item};
            if(stock.Length==0 || stock.Any(i=>i==null || i.uniqueId<=0 || GeneralHelper.IsItemOwned(i)
                || i.parentInventory==null || !i.parentInventory.childItems.Contains(i)))return null;
            long price=item==null?store.GetWholesalePrice():item.GetNegociatedValue();
            return price>0 && price<=store.GetCash()?
                new MarketReferral(store,seller,key,store.GetCash()-(int)price,stock):null;
        }
        internal void After()
        {
            if(!ready || !ReferenceEquals(owner,shop) || shop.runID!=run || day!=StoreStation.GetDayCounter() ||
                !ReferenceEquals(CookingGameplay.AtCounter(),seller) || shop.GetCash()!=after ||
                goods.Any(g=>g.item.uniqueId!=g.id || !GeneralHelper.IsItemOwned(g.item) ||
                    g.item.parentInventory==null || !g.item.parentInventory.childItems.Contains(g.item)))return;
            shop.ModData()[key]=run;
        }
    }
    [HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.BuyItem),new[]{typeof(GameItem)})]
    private static class ReferPurchase
    {
        private static void Prefix(PlayerStore __instance,GameItem __0,out MarketReferral? __state)=>
            __state=MarketReferral.Before(__instance,__0);
        private static void Postfix(MarketReferral? __state)=>__state?.After();
    }
    [HarmonyPatch(typeof(NegociationUIManager),nameof(NegociationUIManager.OnWholesaleClick))]
    private static class ReferWholesale
    {
        private static void Prefix(out MarketReferral? __state)=>
            __state=MarketReferral.Before(PlayerStore.HasInstance?PlayerStore.Instance:null,null);
        private static void Postfix(MarketReferral? __state)=>__state?.After();
    }
}
#endif
