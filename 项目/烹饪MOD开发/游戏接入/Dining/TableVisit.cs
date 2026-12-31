#if COOKING_DINER && COOKING_WALL
using System.Runtime.CompilerServices;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // The original item remains in its own visible counter cell until payment.
    // Nothing is moved to a new inventory or persisted on an unfinished tab.
    internal sealed class DinnerTable
    {
        internal readonly int Epoch=tableEpoch;
        internal readonly TableGuest Guest;
        internal readonly Meal Meal;
        internal readonly StoreClient Buyer;
        internal readonly string Run;
        internal readonly List<PlaceSetting> Served=new();
        internal readonly Stack<int> Courses=new();
        internal Func<bool>? ReservationCurrent;
        internal Func<TableQuote,int,bool>? SettleBooking;
        internal TableQuote? Bill;
        internal DinnerDraft? Draft;
        internal bool Busy, Paid, Cancelled, DismissAsked, Fault;
        internal int Revision, ReservedWallet;
        internal string Note="";
        internal GameItem? Moving;
        internal bool Closed=>Paid||Cancelled||Fault;
        internal DinnerTable(TableGuest guest,Meal meal,StoreClient buyer,string run)
        { Guest=guest; Meal=meal; Buyer=buyer; Run=run; }
        private string? slip;
        internal string Order=>ReservationCurrent!=null?Guest.Request:slip??=OrderSlip(Guest,Meal);
        internal string Status=>Fault?"账目待核对，请勿重复收款":Paid?"餐费已付 · "+Bill?.Total+"₵":
            Cancelled?"本桌已取消":DismissAsked?"还有挂账，请先结清或放弃整桌":
            Note!=""?Note:Bill==null?Order:$"已上 {Served.Count} 件 · {Bill.Total}₵ · "+
                (!Bill.CanCheckout?Bill.Reason:Bill.CanTakeMore?"可继续上菜":"可结账");
        internal void Show(string note)
        {
            Note=note;
            Revision++;
            NegociationUIManager.Instance?.RefreshUI();
        }
    }

    // A rounded estimate is part of this customer's order. The actual wallet
    // and willingness above that estimate stay private until the counter quote.
    private static int SpendGuide(TableGuest guest)
    {
        int spend=Math.Min(guest.Wallet,guest.Budget);
        int step=spend<100?20:spend<500?50:spend<1000?100:250;
        return spend/step*step;
    }

    private static string OrderSlip(TableGuest guest,Meal meal)
    {
        int guide=SpendGuide(guest);
        string estimate=guide==0?"不到20₵":$"约{guide}₵";
        string avoid=(meal.Avoid==""?"":" · 忌"+meal.Avoid)+
            (meal.AvoidLiquid==""?"":" · 忌"+meal.AvoidLiquid)+
            (!guest.AllowAlcohol&&meal.AvoidLiquid!="酒类"?" · 不喝酒":"");
        if(meal.Drink is {Only:true} drink)return drink.TableRequest(guest.MinimumScore)+avoid+" · "+estimate;
        string minimum=$"≥{Math.Max(50,guest.MinimumScore)}分";
        string diet=avoid+(meal.Today?" · 当日":"")+(meal.Legal?" · 限合法":"");
        if(guest.Menu is {Choice:MenuChoice.Listed} menu)
        {
            string fixedLine=menu.FixedIngredients?" · 指定原料":" · 可换菜";
            return $"{menu.Dish} · 标价{menu.Price}₵ · {minimum}{diet}{fixedLine} · {menu.Recipe!.Describe()}"+
                (menu.FixedIngredients?"":" · 改点"+estimate);
        }
        if(meal.Id=="joint")return guest.HotOrder+diet+" · "+estimate;
        string request=guest.Menu?.Choice==MenuChoice.Chef?"厨师自选":
            meal.AnyEdible?"家常菜，可配饮品":$"偏好{meal.Taste}{meal.Main}，可换菜";
        if(guest.Menu?.Choice==MenuChoice.OffMenu)request="菜单外 · "+request;
        return $"{request} · {minimum}{diet} · {estimate}";
    }

    private static string SpokenOrder(DinnerTable table)
    {
        var guest=table.Guest;
        var meal=table.Meal;
        if(guest.Menu is {Choice:MenuChoice.Listed} order)
            return order.FixedIngredients?"原料照菜单上的来，别换。":"缺了哪样，换道合口的也行。";
        string line=meal.Id=="joint"?"饺子要装盘。没有的话，换道拿手热菜，也得装盘。":
            meal.Drink?.Only==true?meal.Greeting:meal.AnyEdible||guest.Menu?.Choice==MenuChoice.Chef?"":
            $"有{meal.Main}最好，换一道也行。";
        if(meal.Avoid!="")line+="别放"+meal.Avoid+"。";
        if(meal.AvoidLiquid!="")line+="我不碰"+meal.AvoidLiquid+"。";
        else if(!guest.AllowAlcohol)line+="今天不能喝酒。";
        int guide=SpendGuide(guest);
        return line+(guide>0?$"这顿想花{guide}₵左右。":"这顿得省着点。");
    }

    internal sealed class PlaceSetting
    {
        internal readonly GameItem Item;
        internal readonly GameGridInventory Source;
        internal readonly GridShape Cell;
        internal readonly TableItem Food;
        internal readonly string Kind, Contents;
        internal readonly int Number, Day;
        internal readonly RecipeTaste? Recipe;
        internal readonly long? Drink, Soup;
        internal readonly string? Lot;
        internal readonly PuddingCut? Dessert;
        internal PlaceSetting(StoreClient buyer,GameItem item,FinishedPortion dish,int price)
        {
            Item=item; Number=item.uniqueId; Kind=item.identifier;
            Source=(GameGridInventory)item.parentInventory;
            Cell=new GridShapeBuilder(item.modifiedShape).Build();
            Day=item.ReadTagInt(MadeDayTag);
            Contents=Stamp(item,dish);
            Food=new TableItem(Number.ToString(System.Globalization.CultureInfo.InvariantCulture),dish,price,
                Kind==PackagedFoodId,Kind==BowlId);
            Recipe=SoldRecipe(buyer,item);
            Drink=SoldDrinkVolume(item);
            if(Drink.HasValue)Lot=SoldDrinkLot(item);
            Dessert=SoldDessertCut(item);
            if(Kind==BowlId&&TryReadSoup(item,out var soup)&&!soup.IsJelly)Soup=soup.VolumeUl;
        }
        internal static string Stamp(GameItem item,FinishedPortion dish)=>
            item.identifier==BowlId ? Newtonsoft.Json.JsonConvert.SerializeObject(dish) :
            item.ReadTagString(dish.IsDrink?DrinkSeal:FinishedTag);
        internal bool InPlace()=>ReferenceEquals(Item.parentInventory,Source)&&Item.modifiedShape is { } actual&&
            Cell.minX==actual.minX&&Cell.minY==actual.minY&&Cell.orientation==actual.orientation&&
            Cell.flipped==actual.flipped&&Cell.globalWidth==actual.globalWidth&&Cell.globalHeight==actual.globalHeight;
        internal bool Matches(FinishedPortion dish)=>InPlace()&&Number==Item.uniqueId && Kind==Item.identifier &&
            Day==Item.ReadTagInt(MadeDayTag)&&Contents==Stamp(Item,dish)&&Food.Price==Item.GetNegociatedValue()&&
            (!Drink.HasValue||Drink==SoldDrinkVolume(Item));
    }

    private static ConditionalWeakTable<GameItem,DinnerTable> reservedFood=new();
    private static int tableEpoch;
    internal static void ReleaseDiningTables()
    {
        reservedFood=new();
        tableEpoch++;
    }
    internal static DinnerTable? TableFor(StoreClient? guest)=>guest!=null&&visits.TryGetValue(guest,out var visit)
        &&visit.Table is { } table&&table.Epoch==tableEpoch?table:null;
    internal static bool MealTableOpen=>TableFor(AtCounter()) is {Closed:false} t&&(t.Busy||t.Served.Count>0);
    internal static bool HeldForDinner(GameItem? item)
    {
        if(item==null||!reservedFood.TryGetValue(item,out var table)||ReferenceEquals(item,table.Moving))return false;
        if(table.Busy)return true;
        if(Here(table)&&!table.Closed)return true;
        reservedFood.Remove(item);
        return false;
    }
    private static bool Here(DinnerTable table)=>ReferenceEquals(AtCounter(),table.Buyer)&&
        visits.TryGetValue(table.Buyer,out var visit)&&ReferenceEquals(visit.Table,table)&&
        !visit.Departed&&CurrentMeal(visit,PlayerStore.Instance)&&table.Run==PlayerStore.Instance.runID&&
        table.Epoch==tableEpoch;

    // These guests keep their own counter and receipt rules. A menu order
    // cannot opt them into a table (or reserve a portion on their behalf).
    private static bool UsesTableService(Meal meal)=>meal.Drink is not {Only:false}&&
        meal.LocalWish==null&&!meal.Tasting&&!meal.Bulk&&!meal.Overnight&&!meal.WantsBowl&&
        meal.Id is not ("lottery" or CharterRule.Sponsor or CharterRule.Visitor);

    private static void BeginTable(StoreClient guest,Meal meal,CounterVisit visit,PlayerStore store)
    {
        // Existing story receipts, special tastings and contract
        // orders retain their own payment rules. Anonymous probes have no seat.
        if(visit.Seat<0||!CurrentMeal(visit,store)||visit.Story!=null||visit.Courses!=null||
            visit.Bulk!=null||visit.Plain!=null||
            visit.Lottery!=null||visit.Supper!=null||visit.Retirement!=null||!UsesTableService(meal)||
            !(meal.AnyEdible||meal.Flexible||meal.UpperWalkIn||meal.Drink?.Only==true||
                visit.Person!=null||visit.Menu!=null||visit.Previous!=null))return;
        var patron=TableGuest.Create(meal.Id,visit.Day,visit.Seat,VisitSeed(store),
            WallPreview.OpeningReputation(store,visit.Day),upper:meal.Upper,drinkOnly:meal.Drink?.Only==true);
        patron.PreferredTaste=meal.Taste;
        patron.Avoid=meal.Avoid;
        patron.AvoidLiquid=meal.AvoidLiquid;
        if(meal.Id=="joint")patron.HotOrder=meal.DumplingRequest(patron.MinimumScore);
        if(meal.AvoidLiquid=="酒类")patron.AllowAlcohol=false;
        SetTableMemory(visit,patron);
        guest.OverrideBudget(patron.Wallet);
        visit.Table=new DinnerTable(patron,meal,guest,store.runID);
        AllowDinnerItems(guest);
    }
    private static void AllowDinnerItems(StoreClient guest)
    {
        foreach(var id in new[]{PlatedFoodId,PackagedFoodId,BowlId,DrinkCupId,DrinkBottleId,"mini_bottle","small_bottled_water","bottled_water","large_bottled_water"})
            if(!guest.clientBuyingIdList.Contains(id))guest.clientBuyingIdList.Add(id);
    }

    private static string TableItemReason(DinnerTable t,GameItem item)
    {
        if(!Here(t)||t.Closed)return "本桌已结束";
        if(t.Busy)return "正在结账";
        if(HeldForDinner(item))return "本桌已上菜";
        if(DishOnCounter(item) is not { } dish)return "请放上熟菜、汤或饮品";
        var issue=TableFoodIssue(t,item,dish);
        return issue!=""?issue:new TableItem(item.uniqueId.ToString(),dish,1,
            item.identifier==PackagedFoodId,item.identifier==BowlId).Refusal(t.Guest);
    }
    // Leaving a powered cold slot can finish a different recipe on that same
    // item. Resolve it with a player pickup, before the table takes a quote.
    private const string CollectBeforeService="请先取出冷藏餐品定型，再上菜";
    private static bool CollectBeforeDinner(GameItem item)=>
        (item.identifier is PlatedFoodId or BowlId)&&ReadOvernight(item).Pending&&
        WallPreview.OvernightAvailable(item)!=null;

    private static string TableDrinkIssue(DrinkOrder? order,FinishedPortion dish)
    {
        if(dish.LooseItems.Count>0||dish.Tags.Any(k=>k.Value>0&&Soup.IsRiskTag(k.Key))||
            dish.NativeSolutes.Keys.Any(k=>!NativeLiquidProfiles.All.TryGetValue(k,out var profile)||
                profile.Category is "危险" or "杂物" or "工业"))return "饮品含杂物或危险成分";
        // Tap water cannot satisfy a named juice, tea, coffee or tasting.
        if(order==null&&TableItem.IsServingWater(dish))return "";
        return (order??CourseDrink).Refusal(dish);
    }

    private static string TableFoodIssue(DinnerTable t,GameItem item,FinishedPortion dish)
    {
        if(CollectBeforeDinner(item))return CollectBeforeService;
        if(dish.IsDrink)return IsDrinkBottle(item)?TableDrinkIssue(t.Meal.Drink,dish):"请用饮料杯或饮料瓶";
        if(item.identifier==BowlId)
        {
            if(!TryReadSoup(item,out var soup)||soup.Risky||soup.DustUnits>0||soup.VolumeUl<=0)return "请端一碗干净的汤";
            return "";
        }
        if(!IsFinishedFood(item))return "请装盘或打包";
        var meal=t.Meal;
        bool today=item.ReadTagInt(MadeDayTag)==StoreStation.GetDayCounter();
        if(t.ReservationCurrent==null&&meal.Today&&!today)return "只吃当日菜";
        if(t.ReservationCurrent==null&&meal.Legal&&CookedFoodLaw.EvaluatePrototype(dish)!=CookedFoodLegalStatus.Legal)return "不收违禁品";
        // A side dish may be a different food family. Keep all hard safety,
        // maturity, container and dietary checks; the bill evaluates the set.
        if(t.ReservationCurrent==null&&!meal.AcceptsContainer(item.identifier==PackagedFoodId))return "装盘或包装方式不符";
        if(t.ReservationCurrent==null&&meal.Id=="joint"&&dish.ColdLayout==null)
            return meal.Refusal(dish,item.identifier==PackagedFoodId,today);
        return Meals[GuestPrefix+"t1_worker"].Refusal(dish,item.identifier==PackagedFoodId,today);
    }

    private static string TableReaction(DinnerTable t,GameItem item,bool eligible,string why)
    {
        if(!eligible)return why;
        var draft=PreviewTable(t,new[]{item},out _,out var issue);
        return draft?.Reaction is {Length:>0} text?text:issue!=""?issue:"这份可以，先帮我记上吧。";
    }
}
#endif
