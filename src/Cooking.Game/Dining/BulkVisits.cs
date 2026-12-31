#if COOKING_DINER && COOKING_WALL
using HarmonyLib;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Visit-local so a different commission can choose its own number of
    // boxes and product IDs without changing a customer's permanent identity.
    private static void BeginBulk(StoreClient client,Meal meal,CounterVisit visit,PlayerStore store,int day,int seat)
    {
        visit.Owner=new(store);visit.Day=day;visit.Seat=seat;
        visit.Bulk=new BulkOrder(meal.Id,meal.Plates);
        client.clientBuyingIdList.Clear();
        client.clientBuyingIdList.Add(PackagedFoodId);
    }

    private static bool LuxurySource(string id)=>PantryFoods.TryGetValue(id,out var food)
        ? food.Tags.Contains("奢侈品") : NativeFoodProfiles.TagsForSource(id).Contains("奢侈品");

    private static string CheckBox(Meal meal,BulkOrder order,GameItem item)
    {
        if(item.identifier!=PackagedFoodId)return "请真空包装";
        return meal.Refusal(DishOnCounter(item),true,true,purchase:order,luxurySource:LuxurySource);
    }

    private static string BulkRefusal(StoreClient client,Meal meal,CounterVisit? visit,GameItem item)
    {
        if(IsSoldMeal(item))return "已付款";
        if(visit?.Bulk is not { } order||visit.Departed||!CurrentMeal(visit,PlayerStore.Instance))return "这餐已结束";
        string reason=CheckBox(meal,order,item);
        if(reason!="")return reason;
        long price=item.GetNegociatedValue();
        if(price<=0)return "请先议价";
        return client.useClientBudget&&price>client.GetBudget()?"预算不够":"";
    }

    // The native list is processed last to first. Quote on a detached copy,
    // without removing candidates: if a sale fails, the very next item is
    // rechecked against the actual first receipt, not the projected one.
    private static int BulkQuote(StoreClient client,Meal meal,BulkOrder order,IList<GameItem> list,
        GameItem? focus,out string reason)
    {
        var draft=order.Preview();
        var seen=new HashSet<int>();
        int available=client.useClientBudget?client.GetBudget():int.MaxValue;
        int total=0;reason="";
        for(int i=list.Count-1;i>=0;i--)
        {
            var item=list[i];
            if(item==null||!seen.Add(item.uniqueId)||!GeneralHelper.IsItemOwned(item)||
                !CanServe(client,item,out _))continue;
            string refusal=CheckBox(meal,draft,item);
            long price=item.GetNegociatedValue();
            if(refusal==""&&price>available-total)refusal="预算不够";
            if(ReferenceEquals(item,focus)){reason=refusal;break;}
            if(refusal!="")continue;
            total+=(int)price;
            draft.Add(DishOnCounter(item)!);
        }
        return total;
    }

    // A tasting is consumed by the first receipt, not by a preview. Look at
    // the same end of the tray as the native multi-sale without removing items.
    private static GameItem? TastingCandidate(StoreClient buyer,IList<GameItem> list)
    {
        for(int i=list.Count-1;i>=0;i--)
        {
            var item=list[i];
            if(item!=null&&GeneralHelper.IsItemOwned(item)&&CanServe(buyer,item,out _) &&
                !buyer.CanClientExposeAnyFeatureDeep(item))return item;
        }
        return null;
    }

    internal static void AdjustBulkPrice(List<GameItem> list,ref int price)
    {
        if(list.Count==0||AtCounter() is not {isBusinessComplete:false} buyer||
            !visits.TryGetValue(buyer,out var visit)||visit.Departed||!Meals.TryGetValue(buyer.identifier,out var meal)||
            visit.Bulk==null&&visit.Plain==null&&!meal.Tasting&&!IsSupperGuest(buyer)&&!Retiring(buyer)||
            EmporiumEntry.Instance?.backInvinvElement is not { } back||
            list.Any(item=>item==null||!ReferenceEquals(item.parentInventory,back)))return;
        if(meal.Tasting)
        {
            price=(int)(TastingCandidate(buyer,list)?.GetNegociatedValue()??0);
            return;
        }
        if(visit.Plain!=null)
        {
            price=PlainQuote(buyer,list,null,out _);
            return;
        }
        if(Retiring(buyer))
        {
            price=(int)(FirstBottle(buyer,list)?.GetNegociatedValue()??0);
            return;
        }
        price=visit.Bulk is { } order?BulkQuote(buyer,meal,order,list,null,out _):SupperQuote(buyer,list,null,out _);
    }

    internal static string? BulkPreview(StoreClient client,GameItem item)
    {
        if(!visits.TryGetValue(client,out var visit)||!Meals.TryGetValue(client.identifier,out var meal)||
            !meal.Tasting&&visit.Bulk==null)return null;
        if(!CanServe(client,item,out var why))return why;
        if(!ReferenceEquals(item.parentInventory,EmporiumEntry.Instance.backInvinvElement))return "";
        var list=EmporiumEntry.Instance.GetBackInvItems();
        if(meal.Tasting)return ReferenceEquals(item,TastingCandidate(client,list))?"":"批量只试一份，可单卖";
        BulkQuote(client,meal,visit.Bulk!,list,item,out var reason);
        return reason;
    }

    private static string BulkSubtitle(Meal meal,BulkOrder order,int wallet)
    {
        string need=order.Main==""?order.Request+$" · ≥{meal.Minimum}分":
            $"照第一盒　{order.Main} · {order.Method} · {order.Calories} kcal"+(order.HasRemainder?"（均分尾差可收）":"");
        return need+"\n"+order.Progress+$" · 余 {wallet}₵";
    }

    private static bool BulkPaid(StoreClient client,CounterVisit visit,BulkOrder order,GameItem item)
    {
        if(visit.Departed||!CurrentMeal(visit,PlayerStore.Instance)||
            !Meals.TryGetValue(client.identifier,out var meal)||CheckBox(meal,order,item)!=""||
            !visit.Paid.Add(item.uniqueId))return false;
        order.Add(DishOnCounter(item)!);
        visit.Plates=order.Filled;
        client.repeatDialogue?.SetText(meal.Name,order.Reply);
        client.acceptDealDialogue?.SetText(meal.Name,order.Reply);
        return true;
    }

    private static string? FinishBulk(CounterVisit visit)
    {
        if(visit.Departed||visit.Bulk is not { } order)return null;
        visit.Departed=true;
        return order.Leave;
    }
}

// This helper supplies both the tablet total and its budget check. Per-item
// negotiation, selection order, and the sale loop remain native.
[HarmonyPatch(typeof(NegociationUIManager),"SumNegociatedValue")]
internal static class BulkPrice
{
    private static void Postfix(List<GameItem> __0,ref int __result)=>
        CookingGameplay.AdjustBulkPrice(__0,ref __result);
}
#endif
