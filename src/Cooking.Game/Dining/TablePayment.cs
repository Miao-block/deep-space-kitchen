#if COOKING_DINER && COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static bool AtTable(DinnerTable t,GameItem item,List<GameGridInventory> sources)=>
        item.parentInventory is GameGridInventory source&&sources.Contains(source)&&source.childItems.Contains(item)&&
        item.modifiedShape!=null&&item.unitCount==1&&GeneralHelper.IsItemOwned(item)&&
        !ItemPinHelper.IsPinned(item)&&!AlreadySold(t.Buyer,item);

    private static List<GameItem> ReadyToServe()
    {
        var items=EmporiumEntry.Instance?.backInvinvElement?.childItems;
        var result=new List<GameItem>();
        if(items!=null)foreach(var item in items)
            if(item!=null&&!HeldForDinner(item)&&!ItemPinHelper.IsPinned(item)&&IsDinerProduct(item)&&
                GeneralHelper.IsItemOwned(item))result.Add(item);
        return result;
    }

    // Always recompute the payable set. No stock, wallet or reputation changes
    // are made by a hover, preview, failed append or an unaffordable bill.
    private static TableQuote? PreviewTable(DinnerTable t,IEnumerable<GameItem> items,
        out List<PlaceSetting> rows,out string issue)
    {
        rows=new(t.Served);
        issue="本桌已结束";
        if(!Here(t)||t.Closed||t.Buyer.isBusinessComplete||!t.Buyer.useClientBudget||
            EmporiumEntry.Instance?.backInvinvElement==null||t.ReservationCurrent?.Invoke()==false)return null;
        var wallet=t.Buyer.GetBudget();
        if(t.Bill!=null&&wallet!=t.ReservedWallet){issue="顾客余额变化，请核对挂账";return null;}
        var sources=DinnerSources(t);
        var numbers=new HashSet<int>();
        issue="已上菜品有变化，请核对或放弃整单";
        foreach(var row in rows)
        {
            var item=row.Item;
            if(!AtTable(t,item,sources)||!numbers.Add(row.Number)||
                !reservedFood.TryGetValue(item,out var holder)||holder!=t||
                DishOnCounter(item) is not { } dish||!row.Matches(dish)||TableFoodIssue(t,item,dish)!="")return null;
        }
        foreach(var item in items)
        {
            issue="请放上自己的整份餐品，不可重复上菜";
            if(item==null||!AtTable(t,item,sources)||!numbers.Add(item.uniqueId)||
                HeldForDinner(item)||!item.MayRemove()||!CanServe(t.Buyer,item,out issue)||
                DishOnCounter(item) is not { } dish)return null;
            long price=item.GetNegociatedValue();
            if(price is <=0 or >int.MaxValue){issue="菜价无效";return null;}
            rows.Add(new(t.Buyer,item,dish,(int)price));
        }
        if(rows.Count==0){issue="请把餐品放上柜台";return null;}
        var quote=t.Guest.Quote(rows.Select(r=>r.Food));
        if(!quote.Accepted){issue=quote.Reason;return null;}
        if(quote.Total<=0||quote.Total>wallet){issue="顾客带的钱不够";return null;}
        issue="";
        return quote;
    }

    private static bool SameBill(TableQuote bill,TableQuote? other)=>
        other!=null&&bill.Total==other.Total&&bill.Subtotal==other.Subtotal&&
        bill.Prices.Count==other.Prices.Count&&bill.Prices.All(x=>other.Prices.TryGetValue(x.Key,out int price)&&price==x.Value);

    internal static bool ServeTable(StoreClient guest,List<GameItem> items)
    {
        if(TableFor(guest) is not {Busy:false,Closed:false} t||!Here(t)||items.Count==0||
            !VisitFor(guest).Greeted||NegociationUIManager.IsTradeLocked())return false;
        var quote=PreviewTable(t,items,out var rows,out string issue);
        if(quote==null){t.Show(issue);return false;}
        if(t.Bill!=null&&!t.Bill.CanTakeMore){t.Show("已经吃好了，请结账");return false;}
        foreach(var row in rows.Skip(t.Served.Count))reservedFood.Add(row.Item,t);
        t.Courses.Push(t.Served.Count);
        t.Served.Clear();
        t.Served.AddRange(rows);
        t.Bill=quote;
        t.Draft=null;
        t.ReservedWallet=guest.GetBudget();
        t.DismissAsked=false;
        t.Show("");
        return true;
    }

    private static void UnlockTable(DinnerTable t)
    {
        foreach(var row in t.Served)reservedFood.Remove(row.Item);
        t.Served.Clear();
        t.Courses.Clear();
        t.Draft=null;
        t.DismissAsked=false;
    }

    internal static bool CancelTable(StoreClient? guest)
    {
        if(TableFor(guest) is not { } t||t.Paid||t.Cancelled)return true;
        if(t.Busy||t.Fault)return false;
        UnlockTable(t);
        t.Cancelled=true;
        t.Bill=null;
        t.Revision++;
        return true;
    }

    // A one-click order has the same safety checks as a tab. Its rejected
    // quote must not reserve food or the customer's stomach capacity.
    internal static bool PayTable(StoreClient guest,List<GameItem>? quick=null)
    {
        if(TableFor(guest) is not {Busy:false,Closed:false,Draft:null} t||!Here(t)||
            !VisitFor(guest).Greeted||NegociationUIManager.IsTradeLocked())return false;
        bool tab=t.Bill!=null;
        var pending=tab?new List<GameItem>():quick??ReadyToServe();
        var bill=PreviewTable(t,pending,out var rows,out string issue);
        if(bill==null){t.Show(issue);return false;}
        if(!bill.CanCheckout||tab&&!SameBill(bill,t.Bill))
        {t.Show(bill.Reason==""?"请核对本桌已确认的餐费":bill.Reason);return false;}
        if(bill.Prices.Count!=rows.Count||bill.Prices.Values.Sum(x=>(long)x)!=bill.Total||
            rows.Any(x=>!bill.Prices.TryGetValue(x.Food.Id,out int amount)||amount<=0))
        {t.Show("餐费明细与合计不符");return false;}

        var store=PlayerStore.Instance;
        var sold=EmporiumEntry.Instance.soldElement;
        if(sold==null||rows.Any(r=>ReferenceEquals(sold,r.Source))||store.soldItemsTracker==null||
            store.GetCash()>int.MaxValue-bill.Total||rows.Any(r=>sold.childItems.Contains(r.Item)))
        {t.Show("暂时无法交割，请稍后重试");return false;}
        int wallet=guest.GetBudget(),cash=store.GetCash(),start=store.soldItemsTracker.Count;
        // Inspection may reveal a feature and change the price. Never perform
        // it while merely drawing the UI or after any of the money is moved.
        t.Busy=true;
        bool committed=false,moving=false,debit=false,credit=false;
        bool priorContraband=store.soldStolenOrContrabandThisRun;
        try
        {
            foreach(var row in rows)
                if(store.TryReinspectBeforeSale(row.Item))
                {t.Note="顾客重新检查了物品，请核对菜价";return false;}
            var sources=DinnerSources(t);
            if(!Here(t)||guest.GetBudget()!=wallet||store.GetCash()!=cash||t.ReservationCurrent?.Invoke()==false||
                rows.Any(r=>!AtTable(t,r.Item,sources)||CollectBeforeDinner(r.Item)||
                    DishOnCounter(r.Item) is not { } food||!r.Matches(food)))
            {t.Note="挂账或余额已变化，请核对";return false;}
            // The game's TrackItem writes a receipt even if its inventory
            // transfer fails. Move and verify every original first so the
            // receipt helper's internal MoveToSoldBag will be a no-op.
            moving=true;
            foreach(var row in rows)
            {
                t.Moving=row.Item;
                if(!row.InPlace()||!row.Source.Expel(row.Item)||!sold.UncheckedAccept(row.Item)||
                    !ReferenceEquals(row.Item.parentInventory,sold)||!sold.childItems.Contains(row.Item))
                    throw new InvalidOperationException("已售区未接收餐品");
                t.Moving=null;
            }
            if(!Here(t)||guest.GetBudget()!=wallet||store.GetCash()!=cash||store.soldItemsTracker.Count!=start)
                throw new InvalidOperationException("交割时账目发生变化");
            foreach(var row in rows)
            {
                int amount=bill.Prices[row.Food.Id];
                GeneralHelper.SetItemOwned(row.Item,false);
                SoldItem.TrackItem(row.Item,guest,amount);
                if(!TryPaidRow(store,guest,row.Item,start)||store.soldItemsTracker.Last().soldPrice!=amount)
                    throw new InvalidOperationException("餐品收据核对失败");
            }
            if(!Here(t)||guest.GetBudget()!=wallet||store.GetCash()!=cash||store.soldItemsTracker.Count!=start+rows.Count)
                throw new InvalidOperationException("付款前账目发生变化");
            debit=true;
            guest.ModBudget(-bill.Total);
            if(guest.GetBudget()!=wallet-bill.Total)throw new InvalidOperationException("顾客扣款失败");
            credit=true;
            store.ModCash(bill.Total,false);
            if(store.GetCash()!=cash+bill.Total)throw new InvalidOperationException("餐费入账失败");
            if(t.SettleBooking!=null&&(t.ReservationCurrent?.Invoke()!=true||!t.SettleBooking(bill,store.GetCash()-cash)))
                throw new InvalidOperationException("预约单状态已变");
            committed=t.Paid=true;
            t.Bill=bill;
            UnlockTable(t);
            // The order is terminal before native callbacks run. A callback
            // may open dialogue or request another trade, never a second debit.
            CompleteDinner(t,rows,start);
            return true;
        }
        catch(Exception ex)
        {
            log?.Log("[Cooking] 堂食结账 "+ex.Message);
            if(!committed)
            {
                try
                {
                    t.Fault=moving&&!UndoDinner(t,rows,store,sold,start,wallet,cash,bill,debit,credit,priorContraband);
                }
                catch(Exception recovery)
                {
                    t.Fault=true;
                    log?.Log("[Cooking] 堂食复核 "+recovery.Message);
                }
                t.Note=t.Fault?"账目有冲突，已停止重复交割":"结账未完成，原物已留在柜台";
            }
            return committed;
        }
        finally
        {
            t.Moving=null;
            t.Busy=false;
            t.Revision++;
            NegociationUIManager.Instance?.RefreshUI();
        }
    }
    private static bool UndoDinner(DinnerTable t,List<PlaceSetting> rows,PlayerStore store,
        GameGridInventory sold,int start,int wallet,int cash,TableQuote bill,
        bool debit,bool credit,bool priorContraband)
    {
        // Only compensate an exact delta we just initiated. Never overwrite a
        // concurrent trade or remove an unrelated receipt from the ledger.
        if(credit&&store.GetCash()!=cash)
        {
            if(store.GetCash()!=cash+bill.Total)return false;
            store.ModCash(-bill.Total,false);
            if(store.GetCash()!=cash)return false;
        }
        if(debit&&t.Buyer.GetBudget()!=wallet)
        {
            if(t.Buyer.GetBudget()!=wallet-bill.Total)return false;
            t.Buyer.ModBudget(bill.Total);
            if(t.Buyer.GetBudget()!=wallet)return false;
        }
        var ledger=store.soldItemsTracker;
        for(int i=ledger.Count-1;i>=start;i--)
        {
            var entry=ledger[i];
            if(entry.clientId==t.Buyer.identifier&&rows.Any(r=>entry.itemUniqueId==r.Number&&
                entry.itemId==r.Kind&&entry.soldPrice==bill.Prices[r.Food.Id]))
                ledger.RemoveAt(i);
        }
        bool restored=true;
        var ignore=new List<GameItem>();
        foreach(var row in rows)
        {
            var item=row.Item;
            var back=row.Source;
            t.Moving=item;
            if(ReferenceEquals(item.parentInventory,sold))sold.Expel(item);
            if(item.parentInventory==null||ReferenceEquals(item.parentInventory,back))
            {
                if(!GeneralHelper.IsItemOwned(item))GeneralHelper.SetItemOwned(item,true);
                if(item.parentInventory==null)
                {
                    item.modifiedShape=row.Cell;
                    if(back.CheckShapePlacement(item,row.Cell,ignore))back.UncheckedAccept(item);
                    else RoomMove(item,back);
                }
            }
            restored &= row.InPlace()&&back.childItems.Contains(item)&&
                !sold.childItems.Contains(item)&&GeneralHelper.IsItemOwned(item);
        }
        // TrackItem may mark the run even when a later receipt fails. Only
        // undo this side effect if this was the sole sale and all its physical
        // items and money have returned. Leave concurrent receipts untouched.
        if(restored&&ledger.Count==start&&store.GetCash()==cash&&t.Buyer.GetBudget()==wallet)
            store.soldStolenOrContrabandThisRun=priorContraband;
        return restored;
    }

    private static void CompleteDinner(DinnerTable table,List<PlaceSetting> rows,int start)
    {
        var guest=table.Buyer;
        var store=PlayerStore.Instance;
        var bill=table.Bill!;
        // Item-level game effects follow a verified financial commit. They
        // never enter SellItem a second time or re-apply a retail markup.
        void Notify(Action callback)
        {
            try { callback(); }
            catch(Exception e) { log?.Log("[Cooking] 已收餐费，通知未完成 "+e.Message); }
        }
        foreach(var line in rows)
        {
            var item=line.Item;
            int paid=bill.Prices[line.Food.Id];
            if(guest.isRequireVariety)Notify(()=>guest.TrackItemVariety(item));
            Notify(()=>store.PerformOnSoldCheck(item,guest));
            Notify(()=>guest.OnItemBought(item,paid));
            Notify(()=>StoreReputation.OnItemTraded(guest.clientFaction,line.Food.Price,paid,guest,true,item));
            Notify(()=>RunStats.OnItemSold(item,paid,item.IsTag("BOUGHT_PRICE_TAG")?item.ReadTagInt("BOUGHT_PRICE_TAG"):0,guest));
            Notify(()=>
            {
                int score=line.Food.Portion.Score;
                if(!OnDinerTransaction(guest,item,score,start,line.Recipe))return;
                LogDinerSale(guest,item);
                LogServingSale(item,true);
                if(TableItem.IsServingWater(line.Food.Portion))return;
                if(line.Soup is long soup)WallPreview.RecordSoup(store,score,soup);
                else if(line.Drink is long drink)CreditDrink(guest,score,drink,line.Lot);
                else if(line.Dessert is { } cut)WallPreview.RecordDessert(store,score,cut);
                else WallPreview.RecordSolid(store,score,line.Food.Bowl?1m:line.Food.Portion.SolidAmount);
            });
        }
        if(table.ReservationCurrent==null)
        {
            Notify(()=>RememberTable(guest,VisitFor(guest),store,rows));
            var best=rows.Where(x=>x.Food.EnoughMain(table.Guest)&&!x.Food.Packaged)
                .OrderByDescending(x=>x.Food.Portion.Score).FirstOrDefault();
            var sample=best??rows[0];
            Notify(()=>DiningProof(store,guest,VisitFor(guest),sample.Item,sample.Food.Portion.Score,
                best!=null&&VisitFor(guest).Person!=null));
        }
        guest.isBusinessComplete=true;
        Notify(()=>WallPreview.CameraEvent("sold"));
        Notify(()=>NegociationUIManager.Instance?.audioSourceCashRegister?.Play());
        Notify(()=>
        {
            if(!ReferenceEquals(AtCounter(),guest))return;
            string line=$"一共 {bill.Total}₵。"+TableParting(VisitFor(guest),bill);
            guest.acceptDealDialogue?.SetText(guest.displayName,line);
            guest.repeatDialogue?.SetText(guest.displayName,line);
            // CompleteClientCreation already attached OnDealAccepted to the
            // last dialogue line. Match the game's SellMultiple fallback.
            if(guest.acceptDealDialogue!=null&&!guest.acceptDealDialoguePlayed&&
                DialogUIManager.Instance!=null&&DialogUIManager.Instance.StartDialogue(guest.acceptDealDialogue,false))
                guest.acceptDealDialoguePlayed=true;
            else guest.OnDealAccepted(null);
        });
    }
}
#endif
