#if COOKING_WALL
#if COOKING_DINER
using ProbablyStolenCooking.Dining;
using ProbablyStolenCooking.Core;
#endif
using HarmonyLib;

namespace ProbablyStolenCooking.Integration;

/// <summary>
/// Appends Deep Space Kitchen diner, food supplier, and Retired Chef visit
/// predictions into the vanilla Clientele (顾客群体) showcase popup.
/// </summary>
[HarmonyPatch(typeof(ClienteleUIManager), nameof(ClienteleUIManager.RefreshUI))]
internal static class KitchenClientelePatch
{
    private static void Postfix(ClienteleUIManager __instance)
    {
        if (__instance == null || __instance.panel == null || !__instance.panel.activeSelf) return;
        if (!PlayerStore.HasInstance || __instance.normalCustomerTMP == null) return;

        var store = PlayerStore.Instance;
        int careerTier = WallPreview.KitchenTier(store);
        if (careerTier <= 0) return;

        int certTier = WallPreview.DisplayedChefTier(store);
        bool foodSign = WallPreview.IsFoodSignDisplayed(store);

        int day = Math.Max(1, StoreStation.GetDayCounter());
        var label = __instance.normalCustomerTMP;
        label.text = label.text.TrimEnd() + "\n" +
            CookingGameplay.KitchenForecast(store, day, careerTier, certTier, foodSign);
    }
}

internal static partial class CookingGameplay
{
    internal static string CertificateSupply(PlayerStore store)
    {
        int tier=WallPreview.KitchenTier(store);
        if(tier<1)return "";
        int tomorrow=Math.Max(1,StoreStation.GetDayCounter())+1;
        int manifest=SupplierManifest(VisitSeed(store),tomorrow,tier,WallPreview.DisplayedChefTier(store),
            WallPreview.IsFoodSignDisplayed(store));
        var visitors=new List<string>(3);
        WallPreview.AddSpecialistForecast(store,tomorrow,visitors);
        if(manifest>=0)visitors.Add(Routes[manifest%Routes.Length].Name);
        return "按当前陈列，明日"+(visitors.Count==0?"暂无供货":"预计来访　"+string.Join("、",visitors));
    }

    private static string? SupplierQuote(GameItem item)
    {
        var shop=EmporiumEntry.Instance;
        if(shop==null||item.parentInventory==null||AtCounter() is not { } seller||
            !(seller.identifier is WallPreview.RetiredChefId or WallPreview.RetiredBaristaId ||
              seller.identifier?.StartsWith(ModEntry.Id+".supplier.",StringComparison.Ordinal)==true) ||
            !StockOnTable(item))return null;
        return ReferenceEquals(item.parentInventory,shop.frontInvinvElement)
            ? "前柜估价 · 移到交易格查看报价"
            : $"当次报价 {item.GetNegociatedValue()}₵";
    }

    internal static string KitchenForecast(PlayerStore store, int day, int tier, int cert, bool sign)
    {
        // Use the same deterministic draws as opening the shop, without queuing visitors.
#if COOKING_DINER
        int opening = WallPreview.OpeningReputation(store, day);
        decimal current = WallPreview.ReputationExact(store);
        decimal before = WallPreview.OpeningExact(store,day);
        var issued=QueuedPlan(store,store.storeClientManager,day);
        var plan = issued??PlanForDay(VisitSeed(store), day, tier, cert, sign, opening, Appointment(store,day,tier,cert,opening,preview:true));
        string guest = cert <= 0 ? "展示厨师证可招揽食客" : "今日无预约";
        if (plan.Diners.Length > 0)
        {
            guest = string.Join("\n　　　　", plan.Diners.Select((slot,index) =>
            {
                var meal = Meal.All[slot - 1];
                if(plan.Plain&&meal.Id==BulkOrder.Charity)return meal.Name+"（"+PlainBanquet.Request+"）";
                if(meal.Retirement)return meal.Name+"（"+RetirementOrder.Request+"）";
                if(meal.Supper)return meal.Name+"（"+(plan.Supper==SupperVisit.Ordinary?"熟菜≥50分":LastSupper.Order)+"）";
                if(slot==lotterySeat&&plan.Lottery!=LotteryChapter.None)
                    return LotteryName(plan.Lottery)+"（"+LotteryRequest(plan.Lottery)+"）";
                if(plan.StoryAt(index) is { } story)return $"{meal.Name}（{meal.LineFor(story)}）";
                if (meal.LocalWish is { } wish) return $"{meal.Name}（{wish}，熟菜≥{meal.Minimum}分）";
                if (meal.Bulk || meal.Tasting || meal.Soup || meal.Overnight || meal.Minimum == int.MinValue)
                    return meal.Name + "（" + meal.Request + "）";
                // Predict from the same meal, opening snapshot and physical
                // seat as BeginTable. Do not roll a native wallet or touch
                // stored orders merely by opening the Clientele panel.
                bool table=meal.Drink is not {Only:false}&&!meal.WantsBowl&&
                    meal.Id is not ("lottery" or CharterRule.Sponsor or CharterRule.Visitor)&&
                    (meal.AnyEdible||meal.UpperWalkIn||meal.Flexible||meal.Drink?.Only==true||
                        NamedDiners.Contains(meal.Id))&&MealCourses.ForVisit(meal.Id,day)==null;
                int need=table?TableGuest.Create(meal.Id,day,index,VisitSeed(store),opening,
                    upper:meal.Upper,drinkOnly:meal.Drink?.Only==true).MinimumScore:meal.Minimum;
                string order = meal.UpperWalkIn ? "盘袋均可 · "+meal.Main+"或拿手菜" : meal.Flexible ? "盘袋均可 · "+meal.Main+"或家常菜" : meal.AnyEdible ? "任意熟菜" : meal.Package == true ? "真空打包" :
                    meal.Package == false ? "盘装" : "盘装或打包";
                if (meal.Drink?.Only == true) return (meal.Drink.Charter ? "IV级预约 · " : "")+
                    $"{meal.Name}（{(table?meal.Drink.TableRequest(need):meal.Drink.Request)}）";
                if(table&&meal.Id=="joint")return $"{meal.Name}（{meal.DumplingRequest(need)}）";
                if (meal.Drink!=null) order+=" / "+meal.Drink.Request;
                return $"{meal.Name}（{order}，熟菜≥{(table?Math.Max(50,need):need)} 分）";
            }));
        }
        string review = $"厨师声望 {current:0.##}/200" + (before==current ? "" : $"（今日 {current-before:+0.##;-0.##}，明日影响客流）");
        string heading=issued.HasValue?"今日已排":"食客";
        string guests = $"{heading} {plan.Diners.Length} 位　{guest}\n";
        var booking=DiningNotice(store,day);
        if(booking!="")guests+="预约　"+booking+"\n";
        if(MoveWord(store,day,false) is {Length:>0} newsFromGuest)guests+=newsFromGuest+"\n";
#else
        var plan = PlanForDay(VisitSeed(store), day, tier, cert, sign, 0, null);
        const string review = "", guests = "";
#endif
        var route = plan.Trader<0 ? null : Routes[plan.Trader % Routes.Length];
        string supplier=(route?.Name??"今日无供货")+ReservationForecast(store,day,tier,route?.Key);
        if(NewsFor(store,day,tier,plan) is { } news)supplier+="\n货讯　"+news.Line;
        supplier+=PowerNotice(store,day);
        return $"<color=#E0BD82>后厨今日预计来客</color>　{(cert > 0 ? $"厨师证 {cert} 级" : "未摆证")}　{review}\n" +
            $"{guests}供货　{supplier}\n厨具　{WallPreview.RetiredChefForecast(store, day)} · {WallPreview.BaristaForecast(store,day)}\n{WallPreview.PromotionStatus(store, tier)}";
    }
}

internal static partial class WallPreview
{
    internal static void AddSpecialistForecast(PlayerStore store,int tomorrow,List<string> visitors)
    {
        // A compulsory first visit bypasses the weekly opt-out. Do not promise
        // it again if the chef is already due today and has yet to be greeted.
        bool due=store.ModData().TryGetValue(RetiredChefDueKey,out var raw) &&
            int.TryParse(raw,out int first) && first==tomorrow;
        if(due || tomorrow%7==RetiredChefWeekday && !OutOfStockSignHelper.IsTurnedAway(RetiredChefId))
            visitors.Add("退休厨师（面盆、粉料）");
        if(tomorrow%7==BaristaWeekday && !OutOfStockSignHelper.IsTurnedAway(RetiredBaristaId))
            visitors.Add("退休咖啡师");
    }

    internal static string RetiredChefForecast(PlayerStore store, int day)
    {
        var data = store.ModData();
        if (data.TryGetValue(RetiredChefLastDayKey, out var last) && int.TryParse(last, out int visit) && visit == day)
            return "退休厨师今日已安排";
        bool due = data.TryGetValue(RetiredChefDueKey, out var raw) && int.TryParse(raw, out int first)
            && first > 0 && day >= first;
        return due || (day % 7 == RetiredChefWeekday && !OutOfStockSignHelper.IsTurnedAway(RetiredChefId))
            ? "退休厨师今日来访" : "退休厨师每周六来访";
    }
}
#endif
