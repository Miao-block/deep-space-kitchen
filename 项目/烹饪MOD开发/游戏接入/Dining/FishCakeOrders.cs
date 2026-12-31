#if COOKING_WALL && COOKING_DINER
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Capture only a reply on the sale path, after CanServe has checked the
    // real plate and its container. The name belongs to this customer's memory.
    internal static string? FishCakeLine(StoreClient client,GameItem item)
    {
        if(!Meals.TryGetValue(client.identifier,out var meal)||meal.LocalWish==null||!meal.InRotation||
            !visits.TryGetValue(client,out var visit)||visit.Menu is {Settled:false}||
            visit.Owner!=null&&(!PlayerStore.HasInstance||!CurrentMeal(visit,PlayerStore.Instance))||
            DishOnCounter(item) is not { } food)return null;
        return (meal.Id,new RegionalFishCake(food).For(meal.Id)) switch
        {
            ("fish_filter",FishCakeMatch.Local)=>"咸煎鱼块！我们交班时一人领一块，都叫它换班鱼饼。",
            ("fish_filter",FishCakeMatch.Favorite)=>"好大一块，边上还带点焦。师傅管这叫双面工钱，替两班人才吃得上。",
            ("fish_medic",FishCakeMatch.Local)=>"淀粉根把鱼肉粘住了。我们船上管它叫无重力鱼糕。",
            ("fish_medic",FishCakeMatch.Favorite)=>"鱼茸真细，一点焦屑都没有。老船长会在盒上写四个字，舱内专供。",
            ("fish_alumnus",FishCakeMatch.Local)=>"淡淡的鱼卵配淀粉根。我们懒得记菜名，都叫它星期五。",
            ("fish_alumnus",FishCakeMatch.Favorite)=>"鱼卵铺得这么厚！这是校董来访日。平时的星期五可没这么多。",
            _=>meal.Done
        };
    }

    // Runs after the first matching native receipt only. Cancelling a sale
    // must leave both the repeat and farewell lines untouched.
    internal static void FishCakePaid(StoreClient client,string line)
    {
        client.repeatDialogue?.SetText(client.displayName,line);
        client.acceptDealDialogue?.SetText(client.displayName,line);
    }
}
#endif
