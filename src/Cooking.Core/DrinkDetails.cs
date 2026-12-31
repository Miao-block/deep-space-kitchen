namespace ProbablyStolenCooking.Core;

// One formatter for the real tooltip and the offline layout/score checks.
public static class DrinkDetails
{
    public enum Ink { Plain, Positive, Negative, Rating, Energy }
    public readonly struct Span
    {
        public readonly string Text;
        public readonly Ink Color;
        public readonly bool End;
        public Span(string text, Ink color=Ink.Plain, bool end=false) => (Text,Color,End)=(text,color,end);
    }
    private static readonly HashSet<string> WaterImpurityFlavors = new(StringComparer.Ordinal)
    {
        "土腥味", "化学味", "下层区水味", "腐味", "金属味", "矿物味", "铁锈味", "药味", "粉尘味", "塑料味"
    };
    // A rounded number on an order boundary must not promise acceptance of an
    // out-of-range cup. Keep extra precision only where it changes that decision.
    public static string TemperatureText(double value, bool compact=false)
    {
        var format=System.Globalization.CultureInfo.InvariantCulture;
        int digits=compact ? 0 : 1;
        double rounded=Math.Round(value,digits,MidpointRounding.AwayFromZero);
        if (value!=rounded && rounded is DrinkTuning.ColdMin or DrinkTuning.ColdMax or DrinkTuning.HotMin or DrinkTuning.HotMax)
        {
            double precise=Math.Round(value,3,MidpointRounding.AwayFromZero);
            if (compact || precise==rounded) return (value<rounded?"<":">")+rounded.ToString("0",format);
            return precise.ToString("0.###",format);
        }
        return rounded.ToString(compact?"0":"0.#",format);
    }
    private static string Volume(long ul) => ul<1000 ? $"{ul} μL" : $"{ul/1000m:0.###} mL";
    private static string Number(decimal n) => n>0 && n<.001m ? "<0.001" : $"{n:0.###}";
    private static decimal Percent(decimal part,decimal total) => total>0 ? decimal.Floor(DrinkTuning.Ratio(part,total)*1000)/10 : 0;
    public static string JuiceLabel(FinishedPortion drink,bool amounts=false)
    {
        long total=drink.WaterMicroliters+drink.OilMicroliters;
        decimal raw=DrinkTuning.Stable(drink.Contents.Material.DrinkWeights.GetValueOrDefault(DrinkBatch.FruitKey));
        decimal percent=drink.DrinkJuiceFraction*100;
        decimal truncated=decimal.Truncate(percent*1000000m)/1000000m;
        string number=percent>0 && truncated==0 ? "<0.000001" : $"{truncated:0.######}";
        string ratio=$"原汁 {number}%";
        return amounts ? $"{ratio}（{raw:0.############################} / {total} µL）" : ratio;
    }

    private static Span Line(string s,Ink color=Ink.Plain) => new(s,color,true);

    public static IEnumerable<Span> Describe(FinishedPortion drink,long price,bool loose=false) =>
        Describe(drink,price,loose,false);

    public static IEnumerable<Span> Describe(FinishedPortion drink,long price,bool loose,bool originalCola)
    {
        var w=drink.Contents.Material.DrinkWeights;
        long volume=drink.WaterMicroliters+drink.OilMicroliters;
        var reward=CookingScore.Reward(drink.Score);
        bool juice=drink.ProcessingHistory.Contains("榨汁");
        var fault=DrinkBatch.Review(drink.Tags,w,drink.Effects,drink.NativeSolutes);
        if (loose) yield return Line("散装饮品 · 以下为灌装预估，尚不能交单",Ink.Energy);
        if(CupLayer.Volume(w) is var cap && cap>0)
            yield return Line("杯口咸奶盖 "+(cap<1?"不足 1 µL":$"{cap/1000:0.###} mL")+" · 未拌入茶底"+(loose?"，出杯口用炒勺拌匀":""),Ink.Energy);
        yield return new Span($"评分 {drink.Score} / 100 基准",Ink.Rating);
        string comment=reward.Comment.Replace("一顿饭","一杯饮品").Replace("这道菜","这杯饮品")
            .Replace("前来用餐","来喝一杯");
        yield return Line($"（售价倍率 ×{reward.Multiplier:0.##} · {comment}）");
        if(fault.Penalty>0) yield return Line(fault.Comment,Ink.Negative);
        yield return new Span("评分明细：");
        int index=0;
        int calculated=100;
        foreach(var part in DrinkBatch.ScoreParts(volume,drink.DrinkStrength,drink.SourceAmounts.Count(p=>p.Value>0),
            w,drink.Tastes,fault))
        {
            if (part.Points==0) continue;
            calculated+=part.Points;
            if (index++>0) yield return new Span(" · ");
            yield return new Span($"{part.Reason}({part.Points:+0;-0})",part.Points>0?Ink.Positive:Ink.Negative);
        }
        foreach(var note in drink.ScoreNotes)
        {
            if (index++>0) yield return new Span(" · ");
            int sign=note.LastIndexOf(' ');
            if (sign>=0 && int.TryParse(note.Substring(sign+1),out int points)) calculated+=points;
            string label=sign>=0 ? note.Substring(0,sign)+"("+note.Substring(sign+1)+")" : note;
            yield return new Span(label,note.Contains(" -")?Ink.Negative:Ink.Positive);
        }
        if (drink.Score!=calculated)
        {
            if(index++>0) yield return new Span(" · ");
            int delta=drink.Score-calculated;
            yield return new Span($"封装时分差({delta:+0;-0})",delta>0?Ink.Positive:Ink.Negative);
        }
        yield return Line(index==0?"无加减分":"");
        decimal waterCost = Math.Min(drink.PricedCost, w.GetValueOrDefault(DrinkBatch.WaterCostKey));
        string costLabel = waterCost > 0
            ? $"本份成本 {drink.PricedCost:0.###} ₵（原料 {drink.PricedCost - waterCost:0.###} ₵ + 水基 {waterCost:0.###} ₵）"
            : $"本份成本 {drink.PricedCost:0.###} ₵";
        decimal bonus=juice && fault.Penalty==0 && drink.DrinkStrength>0 && drink.Score>=100 ? 1+DrinkTuning.JuiceBonus : 1;
        yield return Line(costLabel);
        if (bonus!=1) yield return Line($"原料鲜榨系数 ×{bonus:0.##}");
        var methods=drink.ProcessingHistory.Distinct().ToArray();
        yield return Line($"{(methods.Length==0?(loose?"散装":"灌装"):string.Join("、",methods))} · {(loose?"当前":"封装")}温度 {TemperatureText(drink.TemperatureCelsius)}°C · 调匀 {Percent(w.GetValueOrDefault("@调制程度"),volume):0.#}%");
        var tags=drink.DrinkTags.Where(p=>p.Value>0 &&
            p.Key is not ("可取出" or "易碎" or "半固体" or "黏稠" or "下层区" or "成分存疑" or
                          "加工品" or "深加工" or "罐头" or "动物来源" or "边角料" or "已中和" or "来源不明")).OrderByDescending(p=>p.Value)
            .ThenBy(p=>p.Key,StringComparer.Ordinal).ToArray();
        if (drink.DrinkMainAmount>0 && tags.Length>0)
        {
            yield return new Span("去水后主料占比（通常≥25%，茶单认茶≥15%）：");
            index=0;
            foreach(var p in tags)
            {
                if (index++>0) yield return new Span(" · ");
                bool main=drink.IsMainIngredient(p.Key);
                yield return new Span($"{p.Key} {Percent(p.Value,drink.DrinkMainAmount):0.#}%"+(main?"✓":""),main?Ink.Positive:Ink.Plain);
            }
            yield return Line("");
        }
        else yield return Line("主料占比：无主料");
        var toppings=DrinkBatch.Toppings(w).ToArray();
        if (drink.DrinkMainAmount>0 && toppings.Length>0)
            yield return Line("小料："+string.Join(" · ",toppings.Select(p=>$"{p.Key} {Percent(p.Value,drink.DrinkMainAmount):0.#}%")));
        yield return new Span("风味构成：");
        index=0;
        decimal purity = DrinkBatch.WaterPurity(drink.NativeSolutes, w.GetValueOrDefault(DrinkBatch.WaterKey), drink.WaterMicroliters);
        bool hideTraceImpurities = fault.Penalty == 0 && purity >= 0.980m;
        int traceImpurities = 0;
        if (drink.TotalTasteWeight>0)
        foreach(var p in drink.Tastes.Where(p=>p.Value>0).OrderByDescending(p=>p.Value))
        {
            decimal n=p.Value/drink.TotalTasteWeight;
            if (hideTraceImpurities && WaterImpurityFlavors.Contains(p.Key) && n <= DrinkTuning.MaxTaste && n < 1.0m)
            {
                traceImpurities++;
                continue;
            }
            if (index++>0) yield return new Span(" · ");
            yield return new Span($"{p.Key} {Number(n)}"+(n>DrinkTuning.MaxTaste?"（过重）":""),n>DrinkTuning.MaxTaste?Ink.Negative:Ink.Plain);
        }
        if (traceImpurities > 0)
        {
            if (index++>0) yield return new Span(" · ");
            yield return new Span("微弱水矿味");
        }
        yield return Line(index==0?"清淡":"");
        yield return Line($"配比：{JuiceLabel(drink,true)}");
        yield return Line($"水相 {Volume(drink.WaterMicroliters)} · 油 {Volume(drink.OilMicroliters)}");
        foreach (var warning in ServingSummary.Warnings(drink)) yield return warning;
        if (loose)
            yield return Line($"饮品预估 {drink.Value}₵（不含容器） · 到包装机封口");
        else
        {
            long estimate=DrinkBatch.QuoteDrink(drink.PricedCost,waterCost,reward.Multiplier,bonus,drink.Contents.Material.Pour);
            if (originalCola && drink.Value>estimate)
                yield return Line($"饮品估价 {estimate}₵ · 原装货溢价 {drink.Value-estimate}₵");
            else if (estimate!=drink.Value)
                yield return Line($"封装前现估 {estimate}₵ · 封装实价 {drink.Value}₵（差额含包装调整）");
            yield return Line($"饮品 {drink.Value}₵ · 容器 {price-drink.Value}₵ · 合售 {price}₵");
            yield return Line("正式灌装：点饮品的食客按单连容器收购。");
        }
        yield return Line($"{drink.Calories}千卡",Ink.Energy);
        var names=drink.Sources.Concat(drink.SourceAmounts.Keys).Concat(w.Where(p=>p.Key.StartsWith("@调料/",StringComparison.Ordinal)
            && p.Value>0).Select(p=>p.Key.Substring(4))).Distinct().ToList();
        if (drink.NativeSolutes.Count>0)
            foreach(var solute in drink.NativeSolutes.Where(p=>p.Value>0))
            {
                string name=NativeLiquidProfiles.All.TryGetValue(solute.Key,out var profile)?profile.Name:solute.Key;
                names.Remove(name);
                names.Add(name+" "+Volume(solute.Value));
            }
        if (drink.OilMicroliters>0 && !names.Contains("油")) names.Add("油");
        if (names.Count==0 && drink.WaterMicroliters>0) names.Add("水");
        yield return Line($"配方：{string.Join("、",names)}。共 {Volume(volume)}"+(volume>=1000?$"（{volume} μL）":"")+"。");
    }
}
