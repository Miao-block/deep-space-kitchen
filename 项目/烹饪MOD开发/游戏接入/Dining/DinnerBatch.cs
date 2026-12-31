#if COOKING_DINER && COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal sealed class DinnerDraft
    {
        internal readonly List<PlaceSetting> Items;
        internal readonly TableQuote Quote;
        internal readonly string Summary;
        internal readonly string List;
        internal readonly bool AwaitingPickup;
        internal DinnerDraft(List<PlaceSetting> items,TableQuote quote,bool awaitingPickup,string progress,bool fitted)
        {
            Items=items;
            Quote=quote;
            AwaitingPickup=awaitingPickup;
            Summary=$"预选 {items.Count} 件 · {items.Select(x=>x.Source).Distinct().Count()} 处 · 标价 {items.Sum(x=>(long)x.Food.Price)}₵";
            var lines=items.GroupBy(x=>new {x.Source,x.Food.Portion.Name,x.Food.Price,x.Food.Portion.Score})
                .Select(g=>$"{WallPreview.DinnerGridName(g.Key.Source)}　{g.Key.Name} ×{g.Count()}　{g.Key.Score}分 · {g.Key.Price}₵/件");
            List=Summary+"\n"+progress+(fitted?" · 已按份量重配":"")+"\n"+string.Join("\n",lines)+(awaitingPickup?"\n"+CollectBeforeService:"")+
                "\n核对后才上菜。清除预选，可把想保留的货钉住，或手放柜台逐批上。";
        }
    }

    // The two clicks are independent. Selection reads the actual stock and
    // never locks a slot. Confirm uses the same references, not replacements
    // with a matching name, and checks the budget and current invitation again.
    internal static bool PrepareDinnerBatch(StoreClient buyer)
    {
        if(TableFor(buyer) is not {Busy:false,Closed:false} t||!Here(t)||!VisitFor(buyer).Greeted||
            t.Guest.Terms.Booking==null||t.Bill?.CanCheckout==true||t.Draft!=null||
            NegociationUIManager.IsTradeLocked())return false;
        var guest=t.Guest;
        bool boxes=guest.Purpose==MealPurpose.Procurement;
        int CourseIndex(TableItem i)
        {
            if(boxes)return i.SkipsMeal&&i.EnoughMain(guest)?0:-1;
            if(i.SkipsMeal)return -1;
            return i.EnoughMain(guest)?0:i.Cold&&i.EnoughSide?1:i.EnoughDrink?2:-1;
        }
        int[] missing={guest.PartySize,boxes?0:guest.PartySize,boxes?0:guest.PartySize};
        decimal space=guest.Capacity,alcohol=guest.MaxAlcoholMl;
        var numbers=new HashSet<int>();
        foreach(var row in t.Served)
        {
            int role=CourseIndex(row.Food);
            if(role<0||--missing[role]<0||!numbers.Add(row.Number))return false;
            space-=row.Food.CapacityCost;
            alcohol-=row.Food.AlcoholMl;
        }
        string why="库存里暂时没有符合要求的成品";
        bool awaitingPickup=false;
        // Collect each candidate once. Searching does not build trial receipts
        // or repeatedly inspect N previously accepted physical items.
        var counter=EmporiumEntry.Instance?.backInvinvElement;
        var goods=new List<(GameItem Item,int Role,bool Counter,decimal Size,decimal Alcohol,int Price)>();
        foreach(var grid in DinnerSources(t))
        {
            var stock=grid.childItems;
            foreach(var item in stock)
            {
                if(item==null||numbers.Contains(item.uniqueId)||!IsDinerProduct(item)||!GeneralHelper.IsItemOwned(item)||
                    ItemPinHelper.IsPinned(item)||!item.MayRemove()||item.unitCount!=1)continue;
                if(CollectBeforeDinner(item)){awaitingPickup=true;continue;}
                if(!CanServe(buyer,item,out var cause)){if(cause!="")why=cause;continue;}
                if(DishOnCounter(item) is not { } dish)continue;
                long price=item.GetNegociatedValue();
                if(price is <1 or >int.MaxValue)continue;
                var food=new TableItem(item.uniqueId.ToString(),dish,(int)price,item.identifier==PackagedFoodId,item.identifier==BowlId);
                int role=CourseIndex(food);
                if(role<0||missing[role]==0||!numbers.Add(item.uniqueId))continue;
                goods.Add((item,role,ReferenceEquals(grid,counter),food.CapacityCost,food.AlcoholMl,(int)price));
            }
        }
        int needed=missing.Sum();
        var ordered=goods.OrderBy(i=>!i.Counter).ThenBy(i=>i.Price).ThenBy(i=>i.Item.uniqueId).ToArray();
        List<GameItem> Pick(bool compact,bool prioritizeCounter)
        {
            var left=(int[])missing.Clone();
            var picked=new List<GameItem>(needed);
            decimal room=space,limit=alcohol;
            // Stable ordering keeps the cheaper physical unit on equal size.
            // A failed search never dislodges an already confirmed course.
            var candidates=compact?ordered.OrderBy(i=>prioritizeCounter&&!i.Counter).ThenBy(i=>i.Size)
                .ThenBy(i=>i.Alcohol).AsEnumerable():ordered;
            foreach(var i in candidates)
            {
                if(left[i.Role]<=0||i.Size>room||i.Alcohol>limit)continue;
                left[i.Role]--;
                room-=i.Size;
                limit-=i.Alcohol;
                picked.Add(i.Item);
                if(picked.Count==needed)break;
            }
            return picked;
        }
        var portions=Pick(false,true);
        bool fitted=false;
        if(portions.Count<needed&&ordered.Length>portions.Count)
        {
            var alternative=Pick(true,true);
            if(alternative.Count<needed&&ordered.Any(i=>i.Counter))alternative=Pick(true,false);
            if(alternative.Count==needed){portions=alternative;fitted=true;}
        }
        if(portions.Count==0)
        {
            t.Show(awaitingPickup?CollectBeforeService:ordered.Length>0?"份量或酒量超出本桌余量，可撤回上一批再配":why);
            return false;
        }
        // The same authoritative path runs again on confirmation and payment.
        var accepted=PreviewTable(t,portions,out var choices,out var issue);
        if(accepted==null){t.Show(issue);return false;}
        int n=guest.PartySize;
        string progress=boxes?$"真空餐 {choices.Count}/{n} 盒":
            $"主菜 {accepted.MainCount}/{n} · 冷盘 {choices.Count-accepted.MainCount-accepted.DrinkCount}/{n} · 饮品 {accepted.DrinkCount}/{n}";
        t.Draft=new DinnerDraft(choices.Skip(t.Served.Count).ToList(),accepted,awaitingPickup&&!accepted.CanCheckout,progress,fitted);
        t.Show("预选后 · "+progress+(fitted?" · 已按份量重配":""));
        return true;
    }

    internal static bool ClearDinnerBatch(StoreClient buyer)
    {
        if(TableFor(buyer) is not {Busy:false,Closed:false,Draft:not null} t||!Here(t))return false;
        t.Draft=null;
        t.Show("已清除预选，可钉住保留品或在柜台手动配餐");
        return true;
    }

    // Remove only the most recent batch. Nothing was taken from any grid
    // yet, so withdrawing an oversized helping cannot consume or replace it.
    internal static bool WithdrawDinnerBatch(StoreClient buyer)
    {
        if(TableFor(buyer) is not {Busy:false,Closed:false,Draft:null} t||!Here(t)||
            t.Courses.Count==0||NegociationUIManager.IsTradeLocked())return false;
        int keep=t.Courses.Pop();
        for(int i=t.Served.Count-1;i>=keep;i--)
        {
            reservedFood.Remove(t.Served[i].Item);
            t.Served.RemoveAt(i);
        }
        t.Bill=keep==0?null:t.Guest.Quote(t.Served.Select(x=>x.Food));
        t.DismissAsked=false;
        t.Show("已撤回最后一批，原物仍在原位");
        return true;
    }

    internal static bool ConfirmDinnerBatch(StoreClient buyer)
    {
        if(TableFor(buyer) is not {Busy:false,Closed:false,Draft:{ } draft} t||!Here(t))return false;
        t.Draft=null;
        var products=draft.Items.Select(x=>x.Item).ToList();
        if(draft.Items.Any(x=>DishOnCounter(x.Item) is not { } dish||!x.Matches(dish))||
            !SameBill(draft.Quote,PreviewTable(t,products,out _,out _)))
        {
            t.Show("备餐有变动，请重新配餐");
            return false;
        }
        return ServeTable(buyer,products);
    }
}
#endif
