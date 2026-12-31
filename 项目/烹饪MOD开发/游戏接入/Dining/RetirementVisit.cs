#if COOKING_DINER && COOKING_WALL
using HarmonyLib;
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;
using System.Runtime.CompilerServices;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string RetirementKey=StoryPrefix+RetirementOrder.Role;
    private const string CartelId=ModEntry.Id+".supplier.cartel";
    private static bool RetirementEnabled=>true;
    private static readonly int retiringSeat=1+Array.FindIndex(Meal.All,m=>m.Retirement);

    private static RetirementOrder? ReadRetirement(PlayerStore? store)
    {
        if(!RetirementEnabled||store==null||string.IsNullOrWhiteSpace(store.runID)||
            !store.ModData().TryGetValue(RetirementKey,out var raw))return null;
        try
        {
            var order=JsonConvert.DeserializeObject<RetirementOrder>(raw);
            return order?.Valid(store.runID)==true?order:null;
        }
        catch(JsonException){return null;}
    }

    private static bool SameOrder(PlayerStore store,RetirementOrder known)=>
        ReadRetirement(store) is { } current&&current.Run==known.Run&&current.Stage==known.Stage&&
        current.FirstDay==known.FirstDay&&current.LastDay==known.LastDay;

    private static void StoreOrder(PlayerStore store,RetirementOrder order)=>
        store.ModData()[RetirementKey]=JsonConvert.SerializeObject(order);

    // Track the actual goods placed by this particular seller. The normal
    // single and multiple purchase buttons both call PlayerStore.BuyItem.
    private sealed class CartelStock
    {
        internal int Day;
        internal bool Offered;
        internal Func<bool> Here=null!;
        internal readonly List<GameItem> Goods=new();
    }
    private static readonly ConditionalWeakTable<StoreClient,CartelStock> cartelStock=new();

    private static void OpenCartel(PlayerStore store,StoreClient seller,Dialogue offer,int day,Func<bool> active)
    {
        if(!RetirementEnabled||string.IsNullOrWhiteSpace(store.runID))return;
        string run=store.runID;
        var stock=new CartelStock{Day=day,Here=()=>active()&&store.runID==run};
        cartelStock.Add(seller,stock);
        if(ReadRetirement(store) is { } order&&day>order.LastDay)
            CartelWords(store,seller,stock,offer,order);
        // The native start action installs its own post-deal page. Add
        // our lines after that page. Never force a new dialogue over it.
        if(seller.acceptDealDialogue is { } receipt)
            receipt.startAction+=()=>
            {
                if(!stock.Offered&&stock.Here()&&ReadRetirement(store) is {Stage:RetirementStage.Contact} contact)
                {
                    CartelWords(store,seller,stock,receipt,contact);
                    if(stock.Offered&&receipt.plainText=="数没错。走了，别往外说。")
                        receipt.SetText(seller.displayName,"数没错。别往外说。");
                }
            };
    }

    private static void CartelWords(PlayerStore store,StoreClient seller,CartelStock stock,Dialogue tail,RetirementOrder order)
    {
        if(stock.Offered||order.Stage==RetirementStage.Heard)return;
        while(tail.nextDialogue!=null)tail=tail.nextDialogue;
        if(tail.choices?.Count>0)return;
        bool Current()=>stock.Here()&&SameOrder(store,order);
        string name=seller.displayName;
        if(order.Stage==RetirementStage.Delivered)
        {
            stock.Offered=true;
            var last=tail.NextDialogue().SetText(name,RetirementOrder.Return).NextDialogue().SetText(name,RetirementOrder.Result);
            StoryDialogue.WhenDisplayed(last,()=>
            {
                if(Current()&&order.Heard(stock.Day))StoreOrder(store,order);
            });
            return;
        }
        if(!DirectoryMaster.Has<GameItem>("scrap_metal"))return;
        stock.Offered=true;
        bool booked=order.Stage==RetirementStage.Booked,used=false;
        var page=booked?tail.NextDialogue().SetText(name,"上回说好的那瓶酒，还给他留着吗？"):
            tail.NextDialogue().SetText(name,RetirementOrder.Introduce).NextDialogue().SetText(name,RetirementOrder.Ask);
        void Choice(string text,string answer,bool change)
        {
            var reply=new Dialogue().SetText("PLAYER",answer);
            page.AddChoice(DirectoryMaster.Item("scrap_metal",true),text,text,reply,()=>
            {
                if(used||!Current())return;
                used=true;
                if(change&&(booked?order.Cancel(stock.Day):order.Book(stock.Day)))StoreOrder(store,order);
            },null);
        }
        if(booked)
        {
            Choice("照旧留酒","留着呢。",false);
            Choice("取消约酒","这回先不留了。",true);
        }
        else
        {
            Choice("替他留酒","让他来吧，我给他留着。",true);
            Choice("先不约","改天再说。",false);
        }
    }

    internal sealed class CartelPurchase
    {
        internal PlayerStore Store=null!;
        internal string Run="";
        internal StoreClient Seller=null!;
        internal (GameItem Item,int Number)[] Items=Array.Empty<(GameItem,int)>();
        internal int Price;
        internal long Cash;
    }

    private static CartelPurchase? CheckStock(PlayerStore store,GameItem? item,bool wholesale)
    {
        if(!RetirementEnabled||!PlayerStore.HasInstance||!ReferenceEquals(store,PlayerStore.Instance)||
            AtCounter() is not { } seller||seller.identifier!=CartelId||!cartelStock.TryGetValue(seller,out var stock)||
            !stock.Here()||store.ModData().ContainsKey(RetirementKey))return null;
        if(wholesale&&!seller.isOfferWholesale)return null;
        var goods=wholesale?EmporiumEntry.Instance.GetAllNonOwnedItem().ToArray():new[]{item!};
        if(goods.Length==0||goods.Any(i=>i==null||i.uniqueId<=0||!stock.Goods.Contains(i)||!StockOnTable(i)))return null;
        long price=wholesale?store.GetWholesalePrice():item!.GetNegociatedValue();
        if(price<=0||price>store.GetCash())return null;
        return new CartelPurchase{Store=store,Run=store.runID,Seller=seller,Cash=store.GetCash(),Price=(int)price,
            Items=goods.Select(i=>(i,i.uniqueId)).ToArray()};
    }
    internal static CartelPurchase? CheckPurchase(PlayerStore store,GameItem item)=>CheckStock(store,item,false);
    internal static CartelPurchase? CheckWholesale()=>PlayerStore.HasInstance?CheckStock(PlayerStore.Instance,null,true):null;

    private static bool Received(GameItem item,int number)
    {
        if(item.uniqueId!=number||!GeneralHelper.IsItemOwned(item)||item.parentInventory is not { } destination||
            !destination.childItems.Contains(item))return false;
        var shop=EmporiumEntry.Instance;
        return shop!=null&&(ReferenceEquals(destination,shop.invElement)||ReferenceEquals(destination,shop.backInvinvElement)||
            ReferenceEquals(destination,shop.frontInvinvElement));
    }

    internal static void Purchased(PlayerStore store,GameItem? item,CartelPurchase? proof)
    {
        // Wholesale may have completed the merchant's business before the
        // goods are moved. Confirm the original shop, day and seller instead
        // of rerunning the pre-purchase "still trading" test at this point.
        if(proof==null||!ReferenceEquals(store,proof.Store)||!PlayerStore.HasInstance||
            !ReferenceEquals(store,PlayerStore.Instance)||store.runID!=proof.Run||
            !ReferenceEquals(AtCounter(),proof.Seller)||proof.Seller.identifier!=CartelId||
            !cartelStock.TryGetValue(proof.Seller,out var stock)||stock.Day!=StoreStation.GetDayCounter()||
            item!=null&&!ReferenceEquals(item,proof.Items[0].Item)||
            store.GetCash()!=proof.Cash-proof.Price||store.ModData().ContainsKey(RetirementKey)||
            proof.Items.Any(g=>!Received(g.Item,g.Number)))return;
        var contact=new RetirementOrder{Run=store.runID,LastDay=stock.Day};
        StoreOrder(store,contact);
        if(item==null&&stock.Here()&&proof.Seller.acceptDealDialogue is { } receipt&&DialogUIManager.Instance!=null&&
            ReferenceEquals(DialogUIManager.Instance.GetCurrentDialog(),receipt))
            CartelWords(store,proof.Seller,stock,receipt,contact);
    }

    private static bool RetirementDue(PlayerStore? store,int day)=>retiringSeat>0&&ReadRetirement(store)?.Due(day)==true;

    private static bool OpenRetirement(StoreClient guest,CounterVisit visit,PlayerStore store,int day,int seat)
    {
        if(seat<0||ReadRetirement(store) is not { } order||!order.Due(day))return false;
        visit.Owner=new(store);visit.Day=day;visit.Seat=seat;visit.Retirement=order;
        guest.clientBuyingIdList.Clear();guest.clientBuyingIdList.Add(DrinkBottleId);
        return true;
    }

    private static void RetirementDialogue(StoreClient guest)
    {
        string name=guest.displayName;
        guest.mainDialogue.nextDialogue.SetText(name,RetirementOrder.Friends)
            .NextDialogue().SetText(name,RetirementOrder.Finish).NextDialogue().SetText(name,RetirementOrder.Inspect);
        guest.repeatDialogue?.SetText(name,RetirementOrder.Inspect);
    }

    private static string? CloseRetirement(PlayerStore store,CounterVisit visit)
    {
        if(visit.Retirement is not { } order||visit.Departed||!visit.Greeted)return null;
        visit.Departed=true;
        if(visit.Paid.Count!=0||!SameOrder(store,order)||!order.Cancel(visit.Day))return null;
        StoreOrder(store,order);
        return RetirementOrder.Later;
    }

    internal static bool Retiring(StoreClient guest)=>guest.identifier==GuestPrefix+RetirementOrder.Role;
    private static string RetirementRefusal(StoreClient buyer,CounterVisit? visit,GameItem item,out int? brewed)
    {
        brewed=null;
        if(visit?.Retirement is not { } order||visit.Departed||!visit.Greeted||
            !PlayerStore.HasInstance||!CurrentMeal(visit,PlayerStore.Instance))return "还没约好取酒。";
        if(visit.Paid.Count>0||IsSoldMeal(item))return "一瓶就够了。";
        if(visit.Paying!=null||!order.Due(visit.Day)||!SameOrder(PlayerStore.Instance,order))return "这笔酒钱已经结了。";
        if(!TryVerifyGrainSpirit(item,out var reason,out brewed))return reason;
        long price=item.GetNegociatedValue();
        return price<=0?"请先议价":price>buyer.GetBudget()?"预算不够":"";
    }

    private static GameItem? FirstBottle(StoreClient buyer,IList<GameItem> list)
    {
        for(int i=list.Count-1;i>=0;i--)
        {
            var item=list[i];
            if(item!=null&&GeneralHelper.IsItemOwned(item)&&CanServe(buyer,item,out _))return item;
        }
        return null;
    }

    internal static string RetirementPreview(StoreClient buyer,GameItem item)
    {
        if(!CanServe(buyer,item,out var why))return why;
        if(!ReferenceEquals(item.parentInventory,EmporiumEntry.Instance.backInvinvElement))return "";
        return ReferenceEquals(item,FirstBottle(buyer,EmporiumEntry.Instance.GetBackInvItems()))?"":"只取一瓶。";
    }

    internal sealed class SpiritSale
    {
        internal StoreClient Guest=null!;
        internal GameItem Item=null!;
        internal int Number,Price,Wallet;
        internal long Cash;
        internal string Seal="";
        internal bool Saved;
    }

    internal static SpiritSale? QuoteSpirit(StoreClient buyer,GameItem item)
    {
        if(!CanServe(buyer,item,out _)||!visits.TryGetValue(buyer,out var visit)||
            visit.Retirement is not { } order||!GeneralHelper.IsItemOwned(item)||
            !EmporiumEntry.Instance.GetBackInvItems().Contains(item)||
            RetirementRefusal(buyer,visit,item,out var brewed)!="")return null;
        return visit.Paying=new SpiritSale{Guest=buyer,Item=item,Number=item.uniqueId,
            Price=(int)item.GetNegociatedValue(),Cash=PlayerStore.Instance.GetCash(),Wallet=buyer.GetBudget(),
            Saved=order.SavedForMe(brewed),Seal=item.ReadTagString(DrinkSeal)};
    }

    internal static void ClearSpirit(SpiritSale? sale)
    {
        if(sale!=null&&visits.TryGetValue(sale.Guest,out var visit)&&ReferenceEquals(sale,visit.Paying))visit.Paying=null;
    }

    internal static bool SoldSpirit(SpiritSale sale,GameItem item,int ledgerStart)
    {
        var buyer=sale.Guest;
        var store=PlayerStore.Instance;
        if(store==null||!visits.TryGetValue(buyer,out var visit)||!ReferenceEquals(visit.Paying,sale)||
            visit.Departed||visit.Retirement is not { } order||!CurrentMeal(visit,store)||!SameOrder(store,order)||
            !ReferenceEquals(sale.Item,item)||item.uniqueId!=sale.Number||item.ReadTagString(DrinkSeal)!=sale.Seal||
            store.GetCash()!=sale.Cash+sale.Price||buyer.GetBudget()!=sale.Wallet-sale.Price||
            !TryPaidRow(store,buyer,item,ledgerStart)||!store.soldItemsTracker.Skip(ledgerStart).Any(row=>
                row.itemUniqueId==sale.Number&&row.clientId==buyer.identifier&&row.itemId==DrinkBottleId&&row.soldPrice==sale.Price)||
            visit.Paid.Count!=0||!order.Delivered(visit.Day))return false;
        visit.Paid.Add(item.uniqueId);visit.Drinks=1;
        StoreOrder(store,order);
        var reply=RetirementOrder.Reply(sale.Saved);
        buyer.acceptDealDialogue?.SetText(buyer.displayName,reply.First).NextDialogue().SetText(buyer.displayName,reply.Second);
        buyer.repeatDialogue?.SetText(buyer.displayName,reply.Second);
        return true;
    }
}

[HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.BuyItem),new[]{typeof(GameItem)})]
internal static class CartelReceipt
{
    private static void Prefix(PlayerStore __instance,GameItem __0,out CookingGameplay.CartelPurchase? __state)=>
        __state=CookingGameplay.CheckPurchase(__instance,__0);
    private static void Postfix(PlayerStore __instance,GameItem __0,CookingGameplay.CartelPurchase? __state)=>
        CookingGameplay.Purchased(__instance,__0,__state);
}

[HarmonyPatch(typeof(NegociationUIManager),nameof(NegociationUIManager.OnWholesaleClick))]
internal static class CartelWholesale
{
    private static void Prefix(out CookingGameplay.CartelPurchase? __state)=>__state=CookingGameplay.CheckWholesale();
    private static void Postfix(CookingGameplay.CartelPurchase? __state)
    {
        if(__state!=null)CookingGameplay.Purchased(__state.Store,null,__state);
    }
}
#endif
