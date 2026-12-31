#if COOKING_WALL && COOKING_DINER
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Dining;

internal sealed class DrinkOrder
{
    internal readonly string Request;
    internal readonly bool Only, Charter;
    private readonly decimal juice;
    private readonly string[] required;
    private readonly bool coffee, hotOnly, coldOnly, acceptTea;
    private readonly int minScore;

    // Keep temperature and ingredient percentages, with a single score floor
    // when this particular visitor is stricter than the drink recipe.
    internal string TableRequest(int personal)
    {
        string end=$" · ≥{minScore}分";
        string drink=Request.EndsWith(end,StringComparison.Ordinal)?Request.Substring(0,Request.Length-end.Length):Request;
        return $"{drink} · ≥{Math.Max(minScore,personal)}分";
    }

    internal DrinkOrder(string request, decimal juice=0, string[]? required=null,
        bool coffee=false, bool only=true, bool charter=false, int minScore=50,
        bool hotOnly=false, bool coldOnly=false,bool acceptTea=false)
    {
        Request=request; Only=only; Charter=charter;
        this.juice=juice; this.required=required??Array.Empty<string>();
        this.coffee=coffee; this.minScore=minScore;
        this.acceptTea=acceptTea; this.hotOnly=hotOnly; this.coldOnly=coldOnly;
    }

    private static bool MatchesTag(FinishedPortion drink, string tag) => tag switch
    {
        "茶" => drink.DrinkMainAmount > 0 && new[] { "茶", "绿茶", "红茶" }.Any(k => DrinkTuning.Ratio(drink.DrinkTags.GetValueOrDefault(k),drink.DrinkMainAmount) >= .15m),
        "水果" => drink.IsMainIngredient("水果") || drink.IsMainIngredient("苹果") || drink.IsMainIngredient("营养果") || drink.IsMainIngredient("浆果"),
        _ => drink.IsMainIngredient(tag)
    };

    internal string BottleRequirement(FinishedPortion drink)
    {
        string line=Request;
        if(CupLayer.Present(drink))line+=" · 咸奶盖未拌";
        if (juice>0) line+=$" · 本瓶{DrinkDetails.JuiceLabel(drink)}";
        if (hotOnly || coldOnly) line+=$" · 本瓶 {DrinkDetails.TemperatureText(drink.TemperatureCelsius)}°C";
        return line;
    }

    private static string TemperatureGap(double current,int min,int max,string kind)
    {
        bool low=current<min;
        decimal gap=low?min-(decimal)current:(decimal)current-max;
        // Do not round 15.01 °C down to an acceptable cold drink.
        string amount=gap<.01m?"不足0.01":gap.ToString("0.##");
        return $"要{min}–{max}°C{kind} · 还需{(low?"升":"降")}温{amount}°C";
    }

    internal string Refusal(FinishedPortion drink)
    {
        if (!drink.IsDrink || drink.IsEmpty || drink.IsConsumed || drink.DrinkMainAmount<=0)
            return "要正式灌装的饮品";
        if (acceptTea && MatchesTag(drink,"茶") &&
            CupLayer.MilkFraction(drink)>=.125m)
            return drink.Score<minScore ? $"饮品不足{minScore}分" : "";
        if (drink.DrinkJuiceFraction < juice) return $"果汁不足{juice*100:0.#}%";
        if (coffee && !drink.IsMainIngredient("咖啡豆糊") && !drink.IsMainIngredient("咖啡豆"))
            return "要咖啡原料占主料至少25%";
        foreach (var tag in required)
        {
            if(tag=="乳制品" && required.Contains("茶") && CupLayer.Present(drink))
            {
                if(CupLayer.MilkFraction(drink)<.25m)return "茶底乳量不足25% · 杯口奶盖尚未拌入";
            }
            else if(!MatchesTag(drink,tag))return tag=="茶"?"茶类不足15%":tag+"不足25%";
        }
        if (hotOnly && (drink.TemperatureCelsius < DrinkTuning.HotMin || drink.TemperatureCelsius > DrinkTuning.HotMax))
            return TemperatureGap(drink.TemperatureCelsius,DrinkTuning.HotMin,DrinkTuning.HotMax,"热饮");
        if (coldOnly && (drink.TemperatureCelsius < DrinkTuning.ColdMin || drink.TemperatureCelsius > DrinkTuning.ColdMax))
            return TemperatureGap(drink.TemperatureCelsius,DrinkTuning.ColdMin,DrinkTuning.ColdMax,"冷饮");
        if (drink.Score<minScore) return $"饮品不足{minScore}分";
        return "";
    }
}
#endif
