#if COOKING_DINER && COOKING_WALL
using HarmonyLib;
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string PartyKey=StoryPrefix+BulkOrder.Charity;
    private const string NativeServant="upperLevelServantHoboParty";
    private static bool PlainEnabled=>true;

    private static PlainBanquet ReadParty(PlayerStore store)
    {
        if(store.ModData().TryGetValue(PartyKey,out var raw))
        {
            try
            {
                var saved=JsonConvert.DeserializeObject<PlainBanquet>(raw);
                if(saved?.Valid(store.runID)==true)return saved;
            }
            catch(JsonException){ /* Corrupt or old entries restart at the ordinary visit. */ }
        }
        return new PlainBanquet{Run=store.runID};
    }

    internal static void ServantVisited(StoreClientManager manager,StoreClient guest)
    {
        if(!PlainEnabled||guest?.identifier!=NativeServant||!PlayerStore.HasInstance)return;
        var store=PlayerStore.Instance;
        if(!ReferenceEquals(manager,store.storeClientManager)||string.IsNullOrWhiteSpace(store.runID))return;
        var plan=ReadParty(store);
        plan.ServantDay=StoreStation.GetDayCounter();
        store.ModData()[PartyKey]=JsonConvert.SerializeObject(plan);
    }

    private static bool PlansPlain(PlayerStore? store,int day,int tier,int cert,int[] diners)
    {
        if(!PlainEnabled||tier<3||cert<3||store==null||string.IsNullOrWhiteSpace(store.runID)||
            !diners.Any(slot=>slot>0&&Meal.All[slot-1].Id==BulkOrder.Charity)||!ReadParty(store).Due(day))return false;
        return store.storeClientManager?.clientStack?.Any(c=>c?.identifier==NativeServant)!=true&&
            store.currentClientInstance?.GetClientBlueprint()?.identifier!=NativeServant&&
            !(store.futurStoreClientIdQueue!=null&&store.futurStoreClientDayQueue!=null&&
              store.futurStoreClientIdQueue.Zip(store.futurStoreClientDayQueue,(id,date)=>id==NativeServant&&date<=1).Any(x=>x));
    }

    private static void GreetCharity(StoreClient buyer,CounterVisit visit,bool theme)
    {
        if(!PlainEnabled||!PlayerStore.HasInstance||!ReferenceEquals(AtCounter(),buyer)||visit.Departed||
            buyer.isBusinessComplete||buyer.identifier!=GuestPrefix+BulkOrder.Charity||!visit.Greeted)return;
        var store=PlayerStore.Instance;
        if(!CurrentMeal(visit,store)||string.IsNullOrWhiteSpace(store.runID)||store.runID!=visit.BanquetRun)return;
        if(theme&&visit.Plain!=null)visit.Plain.Ready=true;
        var history=ReadParty(store);
        history.Visited(visit.Day,theme);
        store.ModData()[PartyKey]=JsonConvert.SerializeObject(history);
    }

    [Flags] internal enum BanquetPart { None=0, Food=1, Drink=2 }
    private sealed class PlainTable
    {
        internal bool Ready;
        internal BanquetPart Paid;
        internal PlainSale? Active;
        internal bool Full=>Paid==(BanquetPart.Food|BanquetPart.Drink);
        internal string Progress(int wallet)=>
            $"{PlainBanquet.Food} {((Paid&BanquetPart.Food)!=0?1:0)}/1 · {PlainBanquet.Drink} {((Paid&BanquetPart.Drink)!=0?1:0)}/1\n"+
            $"不收奢侈品 · 余 {wallet}₵";
    }

    private static void BeginPlain(StoreClient buyer,CounterVisit visit,PlayerStore store,int day,int seat)
    {
        visit.Owner=new(store);visit.Day=day;visit.Seat=seat;
        visit.Plain=new PlainTable();
        buyer.clientBuyingIdList.Clear();
        buyer.clientBuyingIdList.AddRange(new[]{PlatedFoodId,PackagedFoodId,DrinkCupId,DrinkBottleId});
        buyer.clientBuyingTagList.AddRange(new[]{"FOOD","TREAT","BREVAGE"});
    }

    private static void PlainDialogue(StoreClient guest,CounterVisit visit)
    {
        string name=guest.displayName;
        var last=guest.mainDialogue.SetText(name,PlainBanquet.Fancy)
            .NextDialogue().SetText(name,PlainBanquet.Change)
            .NextDialogue().SetText(name,PlainBanquet.Order)
            .NextDialogue().SetText(name,PlainBanquet.Limit);
        // InterruptDialog can execute end actions without displaying a line.
        // The ordinary repeat button must also let an interrupted guest order.
        guest.repeatDialogue.SetText(name,PlainBanquet.Request);
        void Heard()=>GreetCharity(guest,visit,true);
        StoryDialogue.WhenDisplayed(last,Heard);
        StoryDialogue.WhenDisplayed(guest.repeatDialogue,Heard);
    }

    internal static bool PlainGuest(StoreClient buyer)=>buyer!=null&&buyer.identifier==GuestPrefix+BulkOrder.Charity&&
        visits.TryGetValue(buyer,out var visit)&&visit.Plain!=null;

    private static bool HasKind(GameItem item,string key)=>item.IsGameItemType(key)||item.IsTag(key);
    private static bool PlainCandidate(GameItem item)=>HasKind(item,"FOOD")||HasKind(item,"BREVAGE")||HasKind(item,"TREAT")||
        item.identifier is DrinkCupId or DrinkBottleId or EarthColaId or "mini_bottle" or "bottled_water";

    // A soda can also be marked FOOD and TREAT. One product always goes in the
    // same place, even if only a different place is still empty.
    private static string PlainProduct(GameItem item,out BanquetPart part)
    {
        part=BanquetPart.None;
        if(item.unitCount!=1)return item.unitCount<=0?"已经用完":"一次只收一件";
        if(HasKind(item,"LUXURY_ITEM"))return PlainBanquet.Luxury;
        if(CupFruit(item) is { } fruit)
        {
            if(HasKind(fruit,"LUXURY_ITEM")||LuxurySource(fruit.identifier))return PlainBanquet.Luxury;
            string issue=CupFruitRefusal(fruit,null);
            if(issue.Length!=0)return issue;
        }
        if(IsFinishedFood(item)||IsDrinkBottle(item))
        {
            var dish=DishOnCounter(item);
            if(dish==null||dish.IsConsumed||dish.IsEmpty||dish.IsCharcoal)return "这份不能吃了";
            if(BulkOrder.HasLuxury(dish,LuxurySource))return PlainBanquet.Luxury;
            if(dish.LooseItems.Count!=0||dish.Contents.Material.ForeignTrace)return "混有异物";
            if(dish.Effects.GetValueOrDefault("有毒")>0||dish.Tags.Any(t=>t.Value>0&&
                t.Key is "有毒" or "异物" or "线缆" or "腐败" or "变质" or "腐烂" or "生产废渣" or "垃圾"))return "这份不能吃了";
            if(dish.NativeSolutes.Keys.Any(k=>NativeLiquidProfiles.All.TryGetValue(k,out var s)&&s.Category is "危险" or "杂物"))return "危险成分";
            if(dish.IsDrink)
            {
                if(!IsDrinkBottle(item)||dish.WaterMicroliters+dish.OilMicroliters<=0||dish.DrinkMainAmount<=0)return "请装好饮品";
                part=BanquetPart.Drink;
            }
            else
            {
                if(!IsFinishedFood(item)||dish.IsSeasoningOnly||dish.SolidAmount<=0)return "没有主料";
                if(dish.Preparation.Any(p=>p.Amount>0&&(p.Maturity<100||p.Dough is {Cook:<100})))
                    return "请先把菜做熟";
                part=BanquetPart.Food;
            }
            return "";
        }
        if(!PlainCandidate(item))return "只收家常熟菜、点心和饮品";
        if(item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)&&WaterHelper.GetCurrentCapacityUL(item)<=0)return "空瓶不能上桌";
        if(item.IsTag(FoodItemHelper.CALORIE_VALUE_TAG)&&item.ReadTagInt(FoodItemHelper.CALORIE_VALUE_TAG)<=0)
            return "已经用完";
        if(HasKind(item,"BREVAGE"))part=BanquetPart.Drink;
        else if(HasKind(item,"TREAT")||HasKind(item,"FOOD")&&
            (HasKind(item,"PROCESSED_FOOD")||NativeFoodProfiles.TagsForSource(item.identifier).Contains("加工品")))
            part=BanquetPart.Food;
        else return "请先把菜做熟";
        return "";
    }

    private static string AlreadyChosen(BanquetPart part)=>part==BanquetPart.Drink?"饮品只收一份":"熟菜或点心只收一份";

    private static string PlainRefusal(StoreClient guest,GameItem item,out BanquetPart part)
    {
        part=BanquetPart.None;
        if(guest.isBusinessComplete||!ReferenceEquals(guest,AtCounter())||!visits.TryGetValue(guest,out var visit)||
            visit.Departed||visit.Plain is not { } table||!PlayerStore.HasInstance||EmporiumEntry.Instance==null||
            !CurrentMeal(visit,PlayerStore.Instance)||visit.BanquetRun!=PlayerStore.Instance.runID)return "这餐已结束";
        if(!table.Ready)return "请先听完点单";
        if(table.Active!=null||item==null||ItemPinHelper.IsPinned(item))return "暂不能成交";
        if(IsSoldMeal(item)||visit.Paid.Contains(item.uniqueId))return "已结账";
        string issue=PlainProduct(item,out part);
        if(issue!="")return issue;
        if((table.Paid&part)!=0)return AlreadyChosen(part);
        long price=item.GetNegociatedValue();
        return price<=0?"请先议价":price>guest.GetBudget()?"预算不够":"";
    }

    private static int PlainQuote(StoreClient guest,IList<GameItem> list,GameItem? focus,out string reason)
    {
        int sum=0;
        var chosen=BanquetPart.None;
        reason="";
        for(int i=list.Count-1;i>=0;i--)
        {
            var item=list[i];
            if(item==null||!ForSale(item))continue;
            string issue=PlainRefusal(guest,item,out var part);
            if(issue=="")
            {
                if((chosen&part)!=0)issue=AlreadyChosen(part);
                else if(item.GetNegociatedValue()>guest.GetBudget()-sum)issue="预算不够";
            }
            if(ReferenceEquals(item,focus)){reason=issue;break;}
            if(issue!="")continue;
            chosen|=part;
            sum+=(int)item.GetNegociatedValue();
        }
        return sum;
    }

    internal static string PlainPreview(StoreClient guest,GameItem item)
    {
        string reason=PlainRefusal(guest,item,out _);
        if(reason==""&&ForSale(item))PlainQuote(guest,EmporiumEntry.Instance.GetBackInvItems(),item,out reason);
        return reason;
    }

    private static void PlainReaction(StoreClient guest,CounterVisit visit,GameItem item,ref string? last)
    {
        if(visit.Plain?.Ready!=true||item==null||!ReferenceEquals(guest,AtCounter())||
            guest.isBusinessComplete||ItemPinHelper.IsPinned(item)||DialogUIManager.Instance==null)return;
        var reason=PlainPreview(guest,item);
        string line=reason==PlainBanquet.Luxury?PlainBanquet.Decline:
            reason==""&&item.GetNegociatedValue()<=20?PlainBanquet.Bargain:"";
        if(line!=""&&last!=line&&DialogUIManager.Instance.StartDialogue(new Dialogue().SetText(guest.displayName,line),false))
            last=line;
    }

    internal sealed class PlainSale
    {
        internal StoreClient Guest=null!;
        internal GameItem Item=null!;
        internal BanquetPart Part;
        internal int Number,Price,Wallet;
        internal long Cash;
        internal string Id="",Proof="";
    }

    private static string PlainProof(GameItem item)=>IsFinishedFood(item)?item.ReadTagString(FinishedTag):
        IsDrinkBottle(item)?item.ReadTagString(DrinkSeal):"";

    internal static PlainSale? QuotePlain(StoreClient buyer,GameItem item)
    {
        if(!ForSale(item)||PlainRefusal(buyer,item,out var part)!=""||!visits.TryGetValue(buyer,out var visit)||
            visit.Plain is not { } table)return null;
        return table.Active=new PlainSale{Guest=buyer,Item=item,Number=item.uniqueId,Part=part,Id=item.identifier,
            Price=(int)item.GetNegociatedValue(),Cash=PlayerStore.Instance.GetCash(),Wallet=buyer.GetBudget(),Proof=PlainProof(item)};
    }

    internal static void ClearPlain(PlainSale? line)
    {
        if(line!=null&&visits.TryGetValue(line.Guest,out var visit)&&visit.Plain is { } table&&ReferenceEquals(table.Active,line))
            table.Active=null;
    }

    internal static bool SoldPlain(PlainSale line,GameItem item,int start)
    {
        var buyer=line.Guest;
        var store=PlayerStore.Instance;
        if(store==null||!visits.TryGetValue(buyer,out var visit)||visit.Departed||visit.Plain is not { } table||
            !ReferenceEquals(table.Active,line)||!ReferenceEquals(buyer,AtCounter())||!CurrentMeal(visit,store)||
            visit.BanquetRun!=store.runID||!ReferenceEquals(item,line.Item)||item.uniqueId!=line.Number||
            item.identifier!=line.Id||PlainProof(item)!=line.Proof||PlainProduct(item,out var part)!=""||part!=line.Part||
            (table.Paid&part)!=0||store.GetCash()!=line.Cash+line.Price||buyer.GetBudget()!=line.Wallet-line.Price||
            !TryPaidRow(store,buyer,item,start)||!store.soldItemsTracker.Skip(start).Any(row=>
                row.itemUniqueId==line.Number&&row.clientId==buyer.identifier&&row.itemId==line.Id&&row.soldPrice==line.Price)||
            !visit.Paid.Add(item.uniqueId))return false;
        table.Paid|=part;
        if(part==BanquetPart.Food)visit.Plates=1;else visit.Drinks=1;
        string next=table.Full?PlainBanquet.Full:part==BanquetPart.Food?"还差一份普通饮品。":"再来一道家常熟菜或点心。";
        buyer.acceptDealDialogue?.SetText(buyer.displayName,next);
        buyer.repeatDialogue?.SetText(buyer.displayName,next);
        return true;
    }

    private static string? ClosePlain(PlayerStore store,CounterVisit visit)
    {
        if(visit.Departed||visit.Plain is not { } table)return null;
        visit.Departed=true;
        table.Active=null;
        return store.runID!=visit.BanquetRun||table.Paid==BanquetPart.None?"":table.Full?PlainBanquet.Full:PlainBanquet.Part;
    }
}

[HarmonyPatch(typeof(StoreClientManager),"TrackClientVisit")]
internal static class VisitingServant
{
    private static void Postfix(StoreClientManager __instance,StoreClient __0)=>
        CookingGameplay.ServantVisited(__instance,__0);
}
#endif
