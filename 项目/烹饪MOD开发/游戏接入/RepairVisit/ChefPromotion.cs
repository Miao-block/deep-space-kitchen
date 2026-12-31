#if COOKING_WALL
using System.Globalization;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string PromotionId = ModEntry.Id + ".promotion";
    private const string ProgressKey = PrefixKey + "chef.points.";
    private const string RetryKey = PrefixKey + "chef.retry";
    private const string DeclineKey = PrefixKey + "chef.declined";

    private static double Points(PlayerStore store, int tier) =>
        store.ModData().TryGetValue(ProgressKey + tier, out var raw) &&
        double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double p) &&
        p >= 0 && !double.IsInfinity(p) ? p : 0;

    // Only read the game's rank table. Its promotion methods mutate the appraiser career.
    internal static void RecordDish(PlayerStore store, int score) => RecordServing(store, score, 1d);
    internal static void RecordSolid(PlayerStore store,int score,decimal amount)
    {
        decimal serving=Math.Clamp(amount,0m,1m);
        RecordServing(store,score,(double)serving,solid:serving);
    }
    internal static void RecordDessert(PlayerStore store,int score,PuddingCut cut)=>
        RecordServing(store,score,Math.Min(cut.Count,4)/4d,dessert:true);

    internal static void RecordSoup(PlayerStore store, int score, long volumeUl) =>
        RecordServing(store, score, Math.Clamp(volumeUl / (UtensilRules.BowlMilliliters * 1000d), 0d, 1d));

    // A 150 mL serving earns full credit. Smaller pours split the positive
    // rewards, without changing their price, eligibility or poor reviews.
    private const long PromotionDrinkVolume=150_000;
    internal sealed class DrinkCredit
    {
        internal long Volume, ReviewRemainder;
        internal double Opening, WeightedProgress, LastTotal;
    }

    internal static void RecordDrink(PlayerStore store,int score,long volumeUl) =>
        RecordServing(store,score,Math.Clamp(volumeUl/(double)PromotionDrinkVolume,0d,1d));

    internal static void RecordDrinkShare(PlayerStore store,int score,long volumeUl,DrinkCredit batch)
    {
        long share=Math.Min(volumeUl,PromotionDrinkVolume-batch.Volume);
        // Even after the allowance is exhausted, an actual poor review still
        // counts. The native grade may award points while losing reputation.
        RecordServing(store,score,share/(double)PromotionDrinkVolume,batch,share);
        batch.Volume+=share;
    }

    private static void RecordServing(PlayerStore store, int score, double fraction,DrinkCredit? batch=null,long share=0,bool dessert=false,decimal? solid=null)
    {
        int tier = KitchenTier(store);
        if (tier <= 0) return;
        ReviewDish(store,score,fraction,batch,share,dessert,solid);
        if (tier >= 3 || store.ModData().ContainsKey(DeclineKey)) return;
        var rank = AppraisalRankHelper.GetRankData(tier - 1);
        double current = Points(store, tier);
        if (current >= rank.progressToPromote) return;
        int grade = score >= 150 ? 0 : score >= 125 ? 1 : score >= 100 ? 2 : score >= 75 ? 3 : 4;
        float raw = rank.progress[grade];
        double delta = raw * (raw > 0 ? Difficulty.Rules.appraisalProgressGainMultiplier
                                    : Difficulty.Rules.appraisalProgressLossMultiplier);
        // Divide the batch total once, so 100 + 50 mL earns precisely the same
        // points as 150 mL. Keep any other sale between these pours intact.
        double next;
        if(delta>0 && batch!=null)
        {
            batch.Opening+=current-batch.LastTotal;
            batch.WeightedProgress+=delta*share;
            next=batch.Opening+batch.WeightedProgress/PromotionDrinkVolume;
        }
        else
        {
            if (delta > 0) delta *= fraction;
            next=current+delta;
        }
        double awarded=Math.Min(rank.progressToPromote,Math.Max(0,next));
        if(batch!=null&&delta>0)batch.LastTotal=awarded;
        store.ModData()[ProgressKey + tier] = awarded.ToString("R", CultureInfo.InvariantCulture);
    }

    private static int NextVisit(PlayerStore store) =>
        store.ModData().TryGetValue(RetryKey, out var raw) && int.TryParse(raw, out int day) ? day : 0;

    private static int CertificateCost(int tier) => (tier == 1 ? 450 : 850) * Difficulty.Rules.appraisalJoinCostMultiplier;

    internal static string PromotionStatus(PlayerStore store, int tier)
    {
        if (tier >= 3)
        {
#if COOKING_DINER
            if (!Dining.CharterRule.CanIntroduce && !Dining.CharterRule.HasLiveInvitation(store.ModData()))
                return "协会　已获高级厨师证";
            const string rank="协会　III级 · IV级包船预约";
            if (!store.IsPropertyPaid) return rank+"需先买下店铺或结清房贷";
            int day=Math.Max(1,StoreStation.GetDayCounter());
            int pending=Dining.CharterRule.EffectiveDay(store.ModData(),day);
            bool inherited=Dining.CharterRule.Inherited(store.ModData());
            int minimum=inherited ? 80 : Dining.CharterRule.Reputation;
            string retained=pending>0 ? "（引荐保留）" : "";
            if (Reputation(store)<minimum)
                return rank+$"需厨师声望 {minimum}"+retained;
            if (DisplayedChefTier(store)<3) return rank+"需展示高级厨师证"+retained;
            if(!inherited&&!CookingGameplay.HasDinnerReferral(store,day))return rank+"需与熟客成为好友，获得引荐";
            if (pending>0) return rank+(pending==day ? "已引荐，明日起到访" : "已预约，等待到店");
            if (!Dining.CharterRule.Available(store.ModData(),day)) return rank+"今日已到访";
            int interval=Dining.CharterRule.CabinInterval;
            int next=day+(interval-day%interval)%interval;
            return rank+$" · 第{next}天客舱采购员收样，售出≥{Dining.CharterRule.SampleScore}分水果乳饮可获引荐";
#else
            return "协会　已获高级厨师证";
#endif
        }
        if (store.ModData().ContainsKey(DeclineKey)) return "协会　已谢绝晋升";
        double threshold = AppraisalRankHelper.GetRankData(tier - 1).progressToPromote;
        double points = Points(store, tier);
        if (points < threshold) return $"协会　晋升 {Math.Floor(points * 100 / threshold)}%";
        int due = NextVisit(store);
        return $"协会　已达标，证费 {CertificateCost(tier)}₵" +
            (due > StoreStation.GetDayCounter() ? $"，第 {due} 天再访" : "，等待代表上门");
    }

    private static void AddPromotionVisit(StoreClientManager manager, PlayerStore store)
    {
        int tier = KitchenTier(store);
        int day = StoreStation.GetDayCounter();
        bool Eligible() => ReferenceEquals(store, PlayerStore.Instance) && KitchenTier(store) == tier &&
            tier is 1 or 2 && !store.ModData().ContainsKey(DeclineKey) && day == StoreStation.GetDayCounter() &&
            day >= NextVisit(store) && Points(store, tier) >= AppraisalRankHelper.GetRankData(tier - 1).progressToPromote;
        if (!Eligible() || manager.clientStack.Any(c => c.identifier == PromotionId)) return;
        const string name = "厨师协会代表";
        int cost = CertificateCost(tier);
        string certificate = tier == 1 ? "中级厨师证" : "高级厨师证";
        var visitor = new StoreClient {
            identifier = PromotionId, displayName = name, nonShootable = true,
            spriteName = SpriteDict.GetClerkSpriteName(), clientIntent = StoreClient.ClientIntent.DIALOGUE
        };
        ModHelper.SetClientSource(visitor, ModEntry.Id);
        var offer = visitor.mainDialogue.SetText(name, $"您的菜品已达到晋升标准。要花 {cost} 信用点办理{certificate}吗？");
        bool used = false;
        void Choice(string label, int option)
        {
            var choice = new Dialogue().SetText("PLAYER", label);
            var reply = choice.NextDialogue().SetText(name, "这次申请已失效，请等候协会通知。");
            reply.SetEndAction(() => DialogUIManager.Instance.CurrentClientLeave());
            offer.AddChoice(DirectoryMaster.Item("$"), label, label, choice, () =>
            {
                if (used || !Eligible()) return;
                used = true;
                if (option == 2)
                {
                    store.ModData()[DeclineKey] = "1";
                    reply.SetText(name, "已登记。协会以后不会再上门推介晋升。");
                }
                else if (option == 1 || store.GetCash() < cost)
                {
                    store.ModData()[RetryKey] = (day + AppraisalRankHelper.PROMOTION_RETRY_DAYS).ToString();
                    reply.SetText(name, "这次先保留资格，不收费用。我下周再来。");
                }
                else
                {
                    store.ModCash(-cost, false);
                    OnKitchenTierUnlocked(tier + 1);
                    reply.SetText(name, tier == 1
                        ? $"{certificate}与真空辐照包装机已核发。柜台和背包都放不下时，会在腾出空位后补送。"
                        : $"{certificate}已核发。柜台和背包都放不下时，会在腾出空位后补送。");
                }
            }, option == 0 ? () => store.GetCash() >= cost : null);
        }
        Choice($"办理{certificate}（{cost}₵）", 0);
        Choice("暂缓一周", 1);
        Choice("永久谢绝以后所有晋升", 2);
        visitor.CompleteClientCreation();
        manager.TryAddClient(visitor, true);
    }
}
#endif
