using System;
using System.Collections.Generic;
using System.Linq;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Dining;

internal enum Decision { Missing, Danger, Foreign, WrongContainer, WrongMain, WrongTaste, FullPrice, OfferDiscount }

// Only the current visit's preview. Native trade remains responsible for payment.
internal sealed class LineWorker
{
    internal const decimal MinSalt = 0.5m, MaxSalt = 4m, MinUmami = 0.25m, MaxHeat = 2m;
    internal const string Request = "盘装 · 合成肉砖至少占四分之一 · 咸鲜 · 少辣 · 乳制品过敏";
    internal const string Greeting = "合成肉砖。别给我换贵的，我吃得出来。";
    internal readonly Decision Status;
    internal readonly string Reply;
    internal readonly long? SuggestedPayment;
    internal readonly bool Quartered;

    private LineWorker(Decision status, string reply, long? payment = null, bool quartered = false)
    {
        Status = status;
        Reply = reply;
        SuggestedPayment = payment;
        Quartered = quartered;
    }

    internal static LineWorker Preview(FinishedPortion? dish, bool packaged, long quote, long budget)
    {
        if (quote < 0 || budget < 0) throw new ArgumentOutOfRangeException(quote < 0 ? nameof(quote) : nameof(budget));
        if (dish == null || dish.IsConsumed || dish.IsCharcoal || dish.IsEmpty || dish.IsSeasoningOnly)
            return new(Decision.Missing, "盘子先放这儿。菜呢？");
        static decimal Get(IReadOnlyDictionary<string, decimal> map, string key) =>
            map.TryGetValue(key, out var value) ? value : 0m;
        var tags = dish.Tags;
        if (dish.NativeSolutes.Keys.Any(k => NativeLiquidProfiles.All.TryGetValue(k, out var profile) && profile.Category == "危险") || Get(dish.Effects, "有毒") > 0 || Get(tags, "有毒") > 0 || Get(tags, "乳制品") > 0)
            return new(Decision.Danger, "我都活到退休了。换一盘吧。");
        if (Get(tags, "异物") > 0 || Get(tags, "线缆") > 0 || Get(tags, "腐烂") > 0 ||
            Get(tags, "变质") > 0 || Get(tags, "腐败") > 0)
            return new(Decision.Foreign, "我们厂管这个叫退货。后来改叫夜班餐了。");
        if (packaged) return new(Decision.WrongContainer, "我今天有空，拿个盘子。");
        var bricks = dish.Preparation.Where(p => p.Name == "合成肉砖").ToArray();
        if (!dish.IsMainIngredient("合成蛋白") || bricks.Sum(p => p.Amount) < dish.SolidAmount / 4m)
            return new(Decision.WrongMain, "我在三号线上压了二十年肉砖。您再猜猜。");
        decimal Taste(string key) => Get(dish.Tastes, key) / dish.TotalTasteWeight;
        if (Taste("咸味") > MaxSalt || Taste("辣味") > MaxHeat)
            return new(Decision.WrongTaste, "厂里给饭配水。您这儿水得另买吧？");
        if (Taste("咸味") < MinSalt || Taste("鲜味") < MinUmami)
            return new(Decision.WrongTaste, "再来点酱油。以前领饭那勺子是漏的。");
        bool cut = bricks.All(p => p.Cut == CutLevel.Quartered);
        return quote > budget
            ? new(Decision.OfferDiscount, $"退休金就剩 {budget} 了。您看行吗？", budget, cut)
            : new(Decision.FullPrice, cut ? "一砖四块。以前我们四个人吃这个。" : "就是这个味。", quote, cut);
    }
}
