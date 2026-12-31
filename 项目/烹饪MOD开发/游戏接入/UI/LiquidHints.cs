using System.Collections.Generic;
using System.Linq;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // This is a cook's impression. Do not read or enumerate the native water
    // components, effects, purity or arbitrary (possibly modded) tag names.
    private static readonly string[] KitchenNotes =
    {
        "咸味", "甜味", "酸味", "苦味", "辣味", "鲜味", "肉香", "菌香", "草味",
        "海藻味", "谷香", "果香", "烘焙香", "油香", "油腻", "酒味", "焦味", "腥味"
    };

    // The narrow vanilla tooltip leaves about ten CJK cells at 1280x720.
    // Reserve one cell and count punctuation (including spaces) at full width.
    // Only complete names are wrapped. The optional "等" travels with its oil.
    private static string LiquidNoteLines(string heading, string[] words)
    {
        const int columns = 9;
        string list = string.Join("、", words);
        string inline = heading + " · " + list;
        if (inline.Length <= columns) return inline;
        if (list.Length <= columns) return (heading == "全锅" ? "全锅口味" : heading) + "\n" + list;
        // Three long flavour names can use two lines without an orphaned word.
        if (words.Length == 3)
            return heading + " · " + words[0] + "\n" + words[1] + "、" + words[2];
        return heading + "\n" + string.Join("\n", words);
    }

    internal static string DescribePanLiquid(Pan pan, bool oil)
    {
        if ((oil ? pan.OilMicroliters : pan.WaterMicroliters) <= 0)
            return oil ? "锅里没有油。" : "锅里没有水。";

        string kind;
        if (oil)
        {
            // The bottle's appearance and an aroma alone cannot establish provenance.
            var origins = pan.CaptureState().BrothMaterial?.SourceAmounts;
            bool Known(string name) => origins != null && origins.GetValueOrDefault(name) > 0;
            var names = Oils.Values.Select(o => o.Name)
                .Where(name => Known(name) || pan.BrothTags.GetValueOrDefault(name) > 0).ToList();
            if (Known(UnmarkedOil)) names.Add("来源不明的油");
            kind = names.Count switch
            {
                0 => "来源不明的油",
                1 => names[0],
                _ => LiquidNoteLines("混合油脂", new[] { names[0], names[1] + (names.Count > 2 ? "等" : "") })
            };
        }
        else
        {
            kind = pan.HasBroth ? "高汤" : "水";
            if (pan.Tastes.GetValueOrDefault("下层区水味") > 0)
                kind += "·下层区水味";
        }

        // Water, oil and solids share one taste pool, so never attribute a
        // dish's salt, sweetness etc. to one particular bottle or liquid.
        var notes = KitchenNotes.Where(n => pan.Tastes.GetValueOrDefault(n) > 0)
            .OrderByDescending(n => pan.Tastes[n]).Take(3).ToArray();
        if (notes.Length == 0 && pan.Tastes.GetValueOrDefault("下层区水味") > 0)
            return oil ? kind + "\n全锅有下层区水味" : kind;
        return kind + "\n" + (notes.Length == 0 ? "全锅没尝出明显滋味" :
            LiquidNoteLines("全锅", notes));
    }
}
