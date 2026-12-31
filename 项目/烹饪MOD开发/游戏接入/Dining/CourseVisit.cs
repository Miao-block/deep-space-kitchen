#if COOKING_DINER && COOKING_WALL
using HarmonyLib;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static readonly DrinkOrder CourseDrink=new("封装饮品");
    private static void BeginCourses(StoreClient client,Meal meal,CounterVisit visit)
    {
        if(visit.Menu!=null||visit.Previous!=null||visit.Seat<0||visit.Owner==null||visit.Courses!=null||
            MealCourses.ForVisit(meal.Id,visit.Day) is not { } courses)return;
        visit.Courses=courses;
        void Accept(string id)
        {
            if(!client.clientBuyingIdList.Contains(id))client.clientBuyingIdList.Add(id);
        }
        if((courses.Plan&Course.Starter)!=0)Accept(PlatedFoodId);
        if((courses.Plan&Course.Soup)!=0)Accept(BowlId);
        if((courses.Plan&Course.FirstDrink)!=0)
            foreach(string id in new[]{DrinkCupId,DrinkBottleId,"mini_bottle","small_bottled_water","bottled_water","large_bottled_water"})Accept(id);
    }
    private static bool CurrentMeal(CounterVisit visit,PlayerStore store)=>
        visit.Owner!=null&&visit.Owner.TryGetTarget(out var owner)&&ReferenceEquals(owner,store)&&
        visit.Day==Math.Max(1,StoreStation.GetDayCounter());

    private static string CourseRefusal(Meal meal,MealCourses courses,GameItem item,FinishedPortion? dish,out Course eligible)
    {
        eligible=Course.None;
        if(courses.Closed)return "已用餐完毕";
        if(dish==null||dish.IsConsumed||dish.IsCharcoal||dish.IsEmpty)return "没有主料";
        if(item.identifier==BowlId)
        {
            if((courses.Plan&Course.Soup)==0)return "这次不点汤";
            if(!TryReadSoup(item,out var bowl)||bowl.VolumeUl<=0)return "请盛一碗汤";
            if(bowl.Risky||bowl.DustUnits>0)return "汤里有颗粒或杂物";
            if(bowl.IsJelly)return "鱼冻请回锅化成汤";
            eligible=Course.Soup;
            return "";
        }
        bool packaged=item.identifier==PackagedFoodId;
        bool today=item.ReadTagInt(MadeDayTag)==StoreStation.GetDayCounter();
        int age=item.IsTag(MadeDayTag)?StoreStation.GetDayCounter()-item.ReadTagInt(MadeDayTag):0;
        string refusal=meal.Refusal(dish,packaged,today,age);
        if(dish.IsDrink)
        {
            if((courses.Plan&Course.LastDrink)==0||!IsDrinkBottle(item))return "这次只点菜";
            if(meal.Drink!=null&&refusal!="")return refusal;
            if(dish.LooseItems.Count!=0||dish.Effects.GetValueOrDefault("有毒")>0||
                dish.Tags.Any(k=>k.Value>0&&Soup.IsRiskTag(k.Key))||
                dish.NativeSolutes.Keys.Any(key=>!NativeLiquidProfiles.All.TryGetValue(key,out var p)||
                    p.Category is "危险" or "杂物" or "工业"))return "饮品里有危险成分";
            string error=CourseDrink.Refusal(dish);
            if(error!="")return error;
            eligible=courses.Plan&(Course.FirstDrink|Course.LastDrink);
            return "";
        }
        if(!IsFinishedFood(item))return "请先装盘";
        if(refusal=="")eligible=Course.Main;
        // Only these three profiles have courses. Side dishes still have to
        // pass the common food safety test and the guest's quality threshold.
        bool extra=(courses.Plan&Course.Starter)!=0&&dish.Score>=meal.Minimum&&dish.LooseItems.Count==0&&
            Meals[GuestPrefix+"t1_worker"].Refusal(dish,packaged,today,age)==""&&meal.Avoid==""&&meal.AvoidLiquid==""&&!meal.Legal;
        if(extra)
        {
            if(!packaged&&dish.ColdLayout!=null)eligible|=Course.Starter;
            if(meal.AcceptsContainer(packaged))
            {
                if(dish.IsMainIngredient("蔬菜")||dish.IsMainIngredient("叶菜")||dish.IsMainIngredient("茄果"))eligible|=Course.Side;
                if(dish.Tastes.GetValueOrDefault("甜味")>0)eligible|=Course.Dessert;
            }
        }
        eligible&=courses.Plan;
        return eligible!=Course.None?"":refusal;
    }

    private static string CourseReaction(Meal meal,MealCourses courses,GameItem item,FinishedPortion dish)
    {
        if(CourseRefusal(meal,courses,item,dish,out var eligible)!="")return "";
        return courses.Match(eligible)!=courses.Next?courses.Substitute:"";
    }

    // A soup bowl becomes unreadable in the sold tray. Take its measured
    // portion while still at the counter and consume it only with a paid row.
    internal static (Course Options,FinishedPortion? Food) CourseSale(StoreClient client,GameItem item)
    {
        if(!visits.TryGetValue(client,out var visit)||visit.Courses is not {Closed:false} courses||
            !Meals.TryGetValue(client.identifier,out var meal)||DishOnCounter(item) is not { } dish||
            CourseRefusal(meal,courses,item,dish,out var eligible)!="")return default;
        return (eligible,dish);
    }

    internal static void CoursePaid(StoreClient client,(Course Options,FinishedPortion? Food) sale)
    {
        if(sale.Food==null||!visits.TryGetValue(client,out var visit)||visit.Courses is not {Closed:false} courses||
            !Meals.TryGetValue(client.identifier,out var meal))return;
        var expected=courses.Next;
        var served=courses.Add(sale.Options,sale.Food);
        string line=served!=expected?courses.Substitute:courses.Prompt;
        client.repeatDialogue?.SetText(meal.Name,line);
        client.acceptDealDialogue?.SetText(meal.Name,line);
    }

    internal static void TickCourses(int frame,double seconds,bool active,bool options,bool night)
    {
        if(!PlayerStore.HasInstance||AtCounter() is not {isBusinessComplete:false} guest||
            !visits.TryGetValue(guest,out var visit)||!visit.Greeted||visit.Courses is not {Closed:false} courses||
            !CurrentMeal(visit,PlayerStore.Instance))return;
        courses.Tick(frame,seconds,active&&!options&&!night);
    }

    internal static void FinishCourses(PlayerStore store,StoreClient guest)
    {
        if(!PlayerStore.HasInstance||!ReferenceEquals(PlayerStore.Instance,store)||
            ReferenceEquals(store.currentClientInstance?.GetClientBlueprint(),guest)||
            !visits.TryGetValue(guest,out var visit)||!CurrentMeal(visit,store))return;
        ReleaseMenuOrder(store,visit);
        if(visit.Supper!=null)visit.Departed=true;
        StoryDeparted(store,guest,visit);
        if((ClosePlain(store,visit)??CloseRetirement(store,visit)??FinishLottery(store,visit)??FinishBulk(visit)??visit.Courses?.Finish()) is not { Length:>0 } line)return;
        // One native, non-interactive notice. The dismissal has already
        // succeeded and the next customer's dialogue must remain untouched.
        if(StoreUIManager.Instance!=null&&ReputationUIManager.Instance!=null)
            StoreUIManager.Instance.Notify(guest.displayName+"　"+line,"default");
    }
}

[HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.DismissCurrentClient))]
internal static class CourseDeparture
{
    private static void Prefix(PlayerStore __instance,out StoreClient? __state)=>
        __state=__instance.currentClientInstance?.GetClientBlueprint();
    private static void Postfix(PlayerStore __instance,StoreClient? __state)
    {
        if(__state!=null)CookingGameplay.FinishCourses(__instance,__state);
    }
}
#endif
