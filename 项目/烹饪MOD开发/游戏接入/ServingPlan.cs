using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static class ServingPlan
{
    internal static decimal IngredientCost(long baseValue, long unitValue) =>
        baseValue > 0 ? baseValue : Math.Max(0L, unitValue);

    internal static int Count(Pan pan, int choice, int pending) =>
        pending > 0 ? pending : !pan.CanFinish ? 0 : choice is >= 1 and <= 4 ? choice : pan.SuggestedPortionCount;

    internal static bool CanSelect(Pan pan, int choice, int pending) =>
        pending == 0 && pan.CanFinish && choice is >= 0 and <= 4;

    // Only called with a staged copy. Inventory failures leave the actual pan and queue intact.
    internal static List<FinishedPortionState> Stage(Pan pan, string cookware, int choice,
        IReadOnlyList<FinishedPortionState> pending)
    {
        if (pending.Count != 0)
            return new List<FinishedPortionState>(pending);
        if (!pan.CanFinish)
            return new();
        string name = pan.IsSeasoningOnly ? "复合调料" :
            pan.SolidAmount == 0 && (pan.HasBroth || pan.Ingredients.Any(p => p.TagAmounts.ContainsKey("高汤")))
                ? "高汤" : pan.DoughDishName() ?? cookware + "料理";
        return pan.FinishScored(name, Count(pan, choice, 0), recordPlating: false)
            .Select(portion => portion.CaptureState()).ToList();
    }

    // The native tooltip may wrap Chinese at 26 characters. It tries a space
    // first (even the one in "-4 分"), then falls back to cutting a word.
    private static readonly char[] BreakAfter = { '。','，','、' };
    private static string WrapDescription(string text)
    {
        const int width = 25;
        int start = 0;
        var lines = new List<string>();
        while (text.Length-start > width)
        {
            int end = text.LastIndexOfAny(BreakAfter, start+width-1, width);
            // An unbroken custom item name belongs to the native wrapper.
            if (end < start) break;
            lines.Add(text.Substring(start,end-start+1));
            start = end+1;
        }
        if (start < text.Length) lines.Add(text.Substring(start));
        return string.Join("\n",lines);
    }

    private static string WithReview(int score, string details)
    {
        var review = $"{score}分。{CookingScore.Reward(score).Comment}";
        if (!review.EndsWith("。",StringComparison.Ordinal)) review += "。";
        return WrapDescription(review) + (details.Length==0 ? "" : "\n"+WrapDescription(details));
    }

    // Older items store the entire generated text, including any contraband
    // or loose-object suffixes. Only replace a known legacy review prefix.
    internal static string RefreshReview(string description, FinishedPortion portion)
    {
        if (portion.IsEmpty || portion.IsSeasoningOnly || string.IsNullOrEmpty(description)) return description;
        string old = $"{portion.Score} 分。{CookingScore.Reward(portion.Score).Comment} ";
        return description.StartsWith(old,StringComparison.Ordinal)
            ? WithReview(portion.Score,description.Substring(old.Length)) : description;
    }

    // Match only the old generated amounts field, never an ingredient name
    // or a note appended by another mod. Preserve the rest of the saved text.
    internal static string RemoveLegacyPlateCalories(string text, FinishedPortion portion)
    {
        if (portion.IsEmpty || !text.Contains("热量 ")) return text;
        string field = $"热量 {portion.Calories} 千卡。";
        int start = text.IndexOf(field, StringComparison.Ordinal);
        if (start < 0) return text;

        string old = Describe(portion, nativeCalories: false);
        int expected = old.LastIndexOf(field, StringComparison.Ordinal);
        static string Prefix(string value, int length) =>
            value.Substring(0, length).Replace("\r", "").Replace("\n", "");
        if (expected < 0 || Prefix(text, start) != Prefix(old, expected)) return text;

        // With solids or liquids this was the last comma-separated amount.
        // A pure seasoning can instead have a standalone calorie sentence.
        string before = text.Substring(0, start);
        string after = text.Substring(start + field.Length);
        string head = before.TrimEnd('\r', '\n');
        string lineBreak = after.Length == 0 || after[0] == '\n' || after[0] == '\r'
            ? "" : before.Substring(head.Length);
        if (head.EndsWith("，", StringComparison.Ordinal))
            head = head.Substring(0, head.Length - 1) + "。";
        return head + lineBreak + after;
    }

    // Keep the native description short. Never replace saved notes belonging to another mod.
    internal static string ProductNotes(FinishedPortion food, bool restricted)
    {
        var notes = new List<string>();
        if (restricted) notes.Add("轻度违法");
        if(food.ColdLayout is {Length:6} layout)
        {
            string Row(int start)=>string.Join(" │ ",layout.Skip(start).Take(3).Select(x=>string.IsNullOrEmpty(x)?"·":x));
            notes.Add($"餐盘 {food.PlateCelsius:0}°C\n{Row(0)}\n{Row(3)}");
        }
        if (food.IrradiationCount > 0) notes.Add($"辐照 ×{food.IrradiationCount}");
        if (food.FreezeCount > 0) notes.Add($"冷冻 ×{food.FreezeCount}");
        if (food.ReheatCount > 0) notes.Add($"回锅 ×{food.ReheatCount}");
        if (food.Tags.Keys.Any(Pan.IsResidue)) notes.Add("有残味");
        return string.Join(" · ", notes);
    }

    internal static string Describe(FinishedPortion serving, bool nativeCalories = false, bool restricted = false)
    {
        if (serving.IsEmpty)
            return "空份。没有内容物，价值 0。" + (restricted ? "轻度违法。" : "");
        var records = new List<string>();
        foreach(var form in serving.Preparation.Where(p=>p.Dough!=null).GroupBy(p=>p.Dough!.Form))
        {
            decimal count=form.Sum(p=>p.Amount*p.Dough!.PiecesPerUnit);
            string amount=count<=0?"（件数未记录）":OvenCycle.WholeNumber(count,out int whole)?$" ×{whole}":$" ×{count:0.########}（切份）";
            string damage=form.Any(p=>p.Dough!.Broken)?"（破皮）":"";
            string warning=form.Any(ServingSummary.FillingNeedsHeat)?"（馅心未熟）":"";
            records.Add(form.Key+amount+damage+warning);
        }
        string dough=records.Count==0?"":string.Join("、",records)+"。";
        records.Clear();
        if (serving.IrradiationCount > 0) records.Add($"辐照 {serving.IrradiationCount} 次");
        if (serving.FreezeCount > 0) records.Add($"冷冻 {serving.FreezeCount} 次");
        if (serving.ReheatCount > 0) records.Add($"回锅 {serving.ReheatCount} 次");
        string history = records.Count == 0 ? "" : "原料最多" + string.Join("、", records) + "。";
        var amounts = new List<string>();
        if (serving.SolidAmount > 0) amounts.Add($"固体 {serving.SolidAmount:0.###} 份");
        if (serving.WaterMicroliters > 0) amounts.Add($"水 {serving.WaterMicroliters} μL");
        if (serving.OilMicroliters > 0) amounts.Add($"油 {serving.OilMicroliters} μL");
        if (!nativeCalories) amounts.Add($"热量 {serving.Calories} 千卡");
        var traces=serving.Tags.Keys.Where(Pan.IsResidue).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        if (traces.Length!=0) history+="残味："+string.Join("、",traces)+"。";
        string ingredients = string.Join("、", serving.Ingredients);
        string details = (ingredients.Length == 0 ? "" : ingredients + "。") +
            (amounts.Count == 0 ? "" : string.Join("，", amounts) + "。") + dough + history +
            (restricted ? "轻度违法。" : "");
        return serving.IsSeasoningOnly ? WrapDescription("复合调料。" + details) : WithReview(serving.Score,details);
    }
}
