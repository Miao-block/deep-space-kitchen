#if COOKING_WALL
using HarmonyLib;
using System.Runtime.CompilerServices;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string ReserveKey=ModEntry.Id+".reservation.v1.";
    private static readonly Dictionary<string,string[]> ReserveLists=new()
    {
        ["import"]=new[]{"cooking_meat_fungus","cooking_space_yogurt"},
        ["banquet"]=new[]{"cooking_earth_apple","cooking_star_truffle"}
    };
    private static int RouteTier(string key)=>key switch
    {
        "import" or "cartel"=>2, "banquet"=>3, _=>1
    };

    private sealed class Reservation
    {
        internal readonly string Seller,Item;
        internal readonly int Day;
        internal int Until=>Day+7;
        internal Reservation(string seller,string item,int day)=>(Seller,Item,Day)=(seller,item,day);
        internal bool Same(Reservation? other)=>other!=null && Seller==other.Seller && Item==other.Item && Day==other.Day;
        internal void Save(PlayerStore store)
        {
            var data=store.ModData();
            data[ReserveKey+"seller"]=Seller;
            data[ReserveKey+"item"]=Item;
            data[ReserveKey+"day"]=Day.ToString();
        }
        internal static Reservation? Read(PlayerStore store)
        {
            var data=store.ModData();
            return data.TryGetValue(ReserveKey+"seller",out var seller) && !string.IsNullOrEmpty(seller) &&
                data.TryGetValue(ReserveKey+"item",out var item) && !string.IsNullOrEmpty(item) &&
                data.TryGetValue(ReserveKey+"day",out var raw) && int.TryParse(raw,out int day) &&
                day>0 && day<=int.MaxValue-7 ? new Reservation(seller,item,day):null;
        }
        internal static void Clear(PlayerStore store)
        {
            var data=store.ModData();
            data.Remove(ReserveKey+"seller");data.Remove(ReserveKey+"item");data.Remove(ReserveKey+"day");
        }
    }

    private static bool StillSold(string seller,string item)=>
        ReserveLists.TryGetValue(seller,out var allowed)&&allowed.Contains(item)&&PantryFoods.ContainsKey(item)&&
        Routes.Any(route=>route.Key==seller&&route.Loads.Any(load=>load.Items.Contains(item)));

    // The expiry sentence is for today's introduction only. It never extends an order.
    private static readonly ConditionalWeakTable<PlayerStore,Reservation> expiredOrders=new();
    private static void ReviewReservation(PlayerStore store,int today)
    {
        var order=Reservation.Read(store);
        if(order==null||today<order.Day||!StillSold(order.Seller,order.Item)||!DirectoryMaster.Has<GameItem>(order.Item))
        {
            Reservation.Clear(store);
            return;
        }
        if(today<=order.Until)return;
        expiredOrders.Remove(store);
        expiredOrders.Add(store,new Reservation(order.Seller,order.Item,today));
        Reservation.Clear(store);
    }

    private static Reservation? DueReservation(PlayerStore store,string seller,int day,int tier)
    {
        var order=Reservation.Read(store);
        return order!=null&&order.Seller==seller&&day>order.Day&&day<=order.Until&&
            tier>=RouteTier(seller)&&StillSold(seller,order.Item)?order:null;
    }

    private static string ReservationForecast(PlayerStore store,int day,int tier,string? seller)
    {
        var order=Reservation.Read(store);
        if(order==null)return expiredOrders.TryGetValue(store,out var expired)&&expired.Day==day?" · 留货已到期":"";
        if(!StillSold(order.Seller,order.Item)||!DirectoryMaster.Has<GameItem>(order.Item))return " · 留货已撤";
        if(day>order.Until)return " · 留货已到期";
        string name=PantryFoods[order.Item].Name;
        string status=seller==order.Seller&&day>order.Day&&tier>=RouteTier(order.Seller)?"今日优先摆出":
            order.Seller=="import"?"进口商留货":"宴会商留货";
        return $" · {status} {name}（最迟第{order.Until}天）";
    }

    private static void ReserveAtCounter(PlayerStore owner,StoreClient seller,Route route,Dialogue offer,
        string[] ordinary,int day,Func<bool> available)
    {
        if(!ReserveLists.TryGetValue(route.Key,out var list))return;
        bool built=false,used=false;
        var intro=seller.mainDialogue;
        intro.startAction+=()=>
        {
            if(built||!available())return;
            built=true;
            var order=Reservation.Read(owner);
            bool importer=route.Key=="import";
            string greeting=route.Intro;
            if(expiredOrders.TryGetValue(owner,out var expired)&&expired.Seller==route.Key&&expired.Day==day)
                greeting+=importer?"\n上回留的货过了七天，我已经放回店里了。":"\n上回那份已到期，我让宴会厅收回了。";
            intro.SetText(route.Name,greeting);
            if(order!=null&&order.Seller!=route.Key)return;
            void Choice(string label,string answer,Action? change)
            {
                var player=new Dialogue().SetText("PLAYER",answer).SetNextDialogue(offer);
                intro.AddChoice(DirectoryMaster.Item("scrap_metal",true),label,label,player,()=>
                {
                    if(used)return;
                    used=true;
                    if(!available())return;
                    change?.Invoke();
                },null);
            }
            if(order!=null)
            {
                if(!StillSold(route.Key,order.Item)||day>order.Until)return;
                string name=PantryFoods[order.Item].Name;
                intro.SetText(route.Name,greeting+$"\n给你留了{name}，最迟第{order.Until}天。");
                Choice("照常看货","先看看今天的货。",()=>
                {
                    if(day<=order.Day||!order.Same(DueReservation(owner,route.Key,day,WallPreview.KitchenTier(owner))))return;
                    // The native UI decides whether to close before the delayed
                    // stocking action. Keep a page ready, also for fast clicks.
                    var notice=offer.NextDialogue().SetText(route.Name,$"{name}没能摆出来，先看看别的吧。");
                    notice.startAction+=()=>offer.ExecuteEndAction();
                });
                Choice("取消留货","那件不用留了。",()=>
                {
                    if(order.Same(Reservation.Read(owner)))Reservation.Clear(owner);
                });
                return;
            }
            var choices=list.Where(id=>!ordinary.Contains(id)&&StillSold(route.Key,id)&&DirectoryMaster.Has<GameItem>(id)).ToArray();
            if(choices.Length==0||day>int.MaxValue-7)return;
            string ask=importer?"下回要我捎点什么吗？":"宴会厅有余货的话，要给你留一件吗？";
            intro.SetText(route.Name,greeting+$"\n{ask}最迟第{day+7}天，看货再付钱。");
            Choice("只看今天的货","今天这些就行。",null);
            foreach(string id in choices)
            {
                string name=PantryFoods[id].Name;
                Choice("留一件 · "+name,"下次给我留一份"+name+"。",()=>
                {
                    if(Reservation.Read(owner)==null&&!ordinary.Contains(id)&&StillSold(route.Key,id)&&DirectoryMaster.Has<GameItem>(id))
                        new Reservation(route.Key,id,day).Save(owner);
                });
            }
        };
    }

    private enum StockPlacement { Missing,Counter,Held }
    private static bool StockOnTable(GameItem item)
    {
        var shop=EmporiumEntry.Instance;
        var grid=item.parentInventory;
        return shop!=null&&grid!=null&&(ReferenceEquals(grid,shop.frontInvinvElement)||
            ReferenceEquals(grid,shop.backInvinvElement))&&grid.childItems.Contains(item)&&!GeneralHelper.IsItemOwned(item);
    }

    private static StockPlacement PlaceGoods(PlayerStore owner,StoreClient seller,string id,
        Func<bool> active,out GameItem? item,int pearStamp=0)
    {
        item=null;
        if(!DirectoryMaster.Has<GameItem>(id))return StockPlacement.Missing;
        item=DirectoryMaster.Item(id,true);
        if(item==null)return StockPlacement.Missing;
        if(!active()||item.identifier!=id||item.uniqueId==0)
        {
            if(item.parentInventory==null)item.Destroy();
            return StockPlacement.Missing;
        }
        if(pearStamp!=0)PearShipment.Mark(item,seller,pearStamp);
        bool accepted=owner.TryAddDirectSellingItemToTable(item,false,false,false,0);
        if(!active())return StockPlacement.Missing;
        if(StockOnTable(item))return StockPlacement.Counter;
        if(StockPageHelper.GetHeldItems(seller).Contains(item))return StockPlacement.Held;
        if(!accepted&&item.parentInventory==null&&item is GameItemElement view&&!view.IsDestroyed())item.Destroy();
        return StockPlacement.Missing;
    }

    private static readonly ConditionalWeakTable<StoreClient,Action> waitingForPage=new();
    internal static void ReservedPageShown(StoreClient seller)
    {
        if(seller!=null&&waitingForPage.TryGetValue(seller,out var check))check();
    }
    private static void FollowReservation(PlayerStore owner,StoreClient seller,Reservation order,Dialogue offer,
        StockPlacement where,GameItem? item,Func<bool> active)
    {
        string name=PantryFoods[order.Item].Name;
        string arrival=order.Seller=="import"?$"给你留的{name}放在柜台上了，先看看吧。":$"宴会厅那份{name}给你带来了，价钱照常谈。";
        void CheckVisible()
        {
            if(!active()||!order.Same(Reservation.Read(owner)))
            {
                waitingForPage.Remove(seller);
                return;
            }
            if(item==null||!StockOnTable(item))return;
            waitingForPage.Remove(seller);
            Reservation.Clear(owner);
            seller.repeatDialogue?.SetText(seller.displayName,arrival);
        }
        if(where==StockPlacement.Held)waitingForPage.Add(seller,CheckVisible);
        if(where==StockPlacement.Counter)CheckVisible();
        string line=where==StockPlacement.Counter?arrival:(where==StockPlacement.Held?"柜台满了，翻页看看。":"柜台暂时摆不下。")+
            (Math.Max(1,StoreStation.GetDayCounter())==order.Until?"今天是留货的最后一天。":$"{name}给你留到第{order.Until}天。");
        (offer.nextDialogue??offer.NextDialogue()).SetText(seller.displayName,line);
    }
}

// A native page can appear either by clicking an arrow or by buying what's in front.
[HarmonyPatch(typeof(StockPageHelper),nameof(StockPageHelper.ShowPageByOffset))]
internal static class ReservationPage
{
    private static void Postfix(StoreClient __0)=>CookingGameplay.ReservedPageShown(__0);
}
[HarmonyPatch(typeof(StockPageHelper),nameof(StockPageHelper.OnPurchaseDone))]
internal static class ReservationRefill
{
    private static void Postfix(StoreClient __0)=>CookingGameplay.ReservedPageShown(__0);
}
#endif
