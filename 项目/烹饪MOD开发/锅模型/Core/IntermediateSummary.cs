namespace ProbablyStolenCooking.Core;

// Intermediate products are not scored dishes. Fields opt in here instead of
// exposing their serialized record, recipe bookkeeping or private weight keys.
public static class IntermediateSummary
{
    internal static bool Hazard(string key) => key is "有毒" or "毒性" or "变质" or "腐烂" or "腐败"
        or "异物" or "工业" or "垃圾" or "成瘾" or "致幻" or "放射性" or "过敏原";
    private static DrinkDetails.Span Line(string text, DrinkDetails.Ink ink=DrinkDetails.Ink.Plain) =>
        new(text,ink,true);

    public static IEnumerable<DrinkDetails.Span> Describe(DoughBatch dough, bool detail)
    {
        yield return Line($"{dough.Volume/1000m:0.###} mL · 品质 {dough.Quality:0} · 完整度 {dough.Integrity:0}");
        if (dough.Filling>0)
            yield return Line($"馅料 {dough.Filling/1000m:0.###} mL · 封口 {dough.Seam:0}%");
        if (detail)
        {
            yield return Line($"粉 {dough.Flour/1000m:0.###} mL · 水 {dough.Water/1000m:0.###} mL · 油 {dough.Oil/1000m:0.###} mL");
            if (dough.Filling>0)
                yield return Line($"馅心熟度 {dough.FillingMaturity:0}% · 焦度 {dough.FillingChar:0}%");
            if (dough.Ingredients.Count>0)
                yield return Line("配料 · "+string.Join("、",dough.Ingredients.Where(p=>p.Value>0).Select(p=>p.Key)));
        }
        foreach (var s in Common(dough.Tags,dough.Effects,dough.History,dough.Origin,dough.Tastes,detail)) yield return s;
    }

    public static IEnumerable<DrinkDetails.Span> Describe(DrinkInput part, bool detail)
    {
        string use=part.Kind switch
        {
            "powder" => $"浸泡用水约 {part.Amount*100:0.###} mL",
            "mince" when part.CanFillSheet => "可包馅",
            "residue" => "压榨残渣",
            "seasoning" => "未溶调料",
            _ => "加工余料"
        };
        yield return Line($"{part.Amount:0.###} 份 · {use}");
        if(part.Kind=="residue" && part.Name=="果渣" && !part.IsMincerOutput())
            yield return Line("可调回饮料，混匀后不能单独滤回。");
        if (part.Kind=="mince")
            yield return Line($"熟度 {part.Maturity:0}% · 焦度 {part.Charring:0}%");
        if (detail)
        {
            yield return Line($"成本 {part.Cost:0.###} ₵ · {part.Calories} 千卡");
            if (part.Material.SourceAmounts.Count>0)
                yield return Line("来自 · "+string.Join("、",part.Material.SourceAmounts.Where(p=>p.Value>0).Select(p=>p.Key)));
            if (part.Kind=="residue") yield return Line("占固体四分之一扣 18 分，达到一半扣 55 分。");
            if (part.Water+part.Oil>0) yield return Line($"水 {part.Water/1000m:0.###} mL · 油 {part.Oil/1000m:0.###} mL");
        }
        foreach (var s in Common(part.Tags,part.Effects,part.History,part.Material,part.Tastes,detail)) yield return s;
    }

    private static IEnumerable<DrinkDetails.Span> Common(Dictionary<string,decimal> tags,
        Dictionary<string,decimal> effects,string[] history,MaterialState material,Dictionary<string,decimal> tastes,bool detail)
    {
        var flags=tags.Concat(effects).Where(p=>p.Value>0 && Hazard(p.Key)).Select(p=>p.Key).Distinct().ToArray();
        if (flags.Length>0) yield return Line("警示 · "+string.Join("、",flags),DrinkDetails.Ink.Negative);
        if (!detail) { yield return Line("按住 Alt 再悬停查看明细"); yield break; }
        var liquid=material.BoundLiquids.Values.Sum();
        if (liquid>0) yield return Line($"内含液体 {liquid/1000m:0.###} mL");
        var flavor=tastes.Where(p=>p.Value>0 && !p.Key.StartsWith("@",StringComparison.Ordinal))
            .OrderByDescending(p=>p.Value).Select(p=>$"{p.Key} {p.Value:0.##}").ToArray();
        if (flavor.Length>0) yield return Line("风味 · "+string.Join("、",flavor));
        if (history.Length>0) yield return Line("加工 · "+string.Join("、",history.Distinct()));
    }
}
