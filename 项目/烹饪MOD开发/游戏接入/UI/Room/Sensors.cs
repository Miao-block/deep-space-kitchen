using ProbablyStolenCooking.Core;
using System.Linq;

namespace ProbablyStolenCooking.Integration;

internal static class Sensors
{
    internal static string QualitativeHeat(double celsius) => celsius switch
    {
        < 45 => "冷锅",
        < 95 => "温热",
        < 185 => "滚烫",
        _ => "极热冒烟"
    };

    internal static string QualitativeDoneness(double maturity) => maturity switch
    {
        < 25 => "生",
        < 65 => "半熟",
        < 100 => "快熟",
        _ => "熟透"
    };

    internal static string QualitativeChar(double charring) => charring switch
    {
        >= 85 => "炭化!",
        >= 50 => "焦糊!",
        >= 25 => "微焦",
        _ => ""
    };

    internal static string QualitativeLiquid(long water, long oil)
    {
        if (water > 0 && oil > 0) return water < 5000 ? "锅内：有油薄汁" : "锅内：有油有水";
        if (oil > 0) return oil < 5000 ? "锅内：薄油" : "锅内：有油";
        if (water > 0) return water < 5000 ? "锅内：薄汁" : "锅内：有汤水";
        return "锅内：干锅";
    }

    internal static string LowerPan(Pan pan,bool precise) =>
        Fluid("下锅水",pan.WaterMicroliters,pan.WaterTemperatureCelsius,precise)+" · "+
        (pan.ProducesSteam?"上汽":pan.WaterMicroliters==0?"缺水":"未上汽");

    internal static string Alert(Pan pan, bool earlyWarning)
    {
        var risk = pan.Ingredients.OrderByDescending(f => f.Thermal.Charring).FirstOrDefault();
        double threshold = earlyWarning ? 10.0 : 20.0;
        if (risk == null || risk.Thermal.Charring < threshold) return "";
        var state = risk.Thermal.CharLevel switch
        {
            CharLevel.Carbonized => "已炭化!",
            CharLevel.Charred => "重焦!",
            CharLevel.PartlyCharred => "局部焦化",
            CharLevel.Toasted => "焦香边缘",
            _ => "升温将焦"
        };
        string tag = earlyWarning && risk.Thermal.Charring < 20.0 ? "提前预警" : "警报";
        return $"<color=#FF8A65>{tag}：{risk.Name} {state}</color>";
    }

    internal static string Fluid(string name, long amount, double temperature, bool advanced)
    {
        if (amount == 0) return name + " 0";
        string volume = amount < 1000 ? $"{amount}μL" : $"{amount / 1000.0:0.#}mL";
        return $"{name} {volume}" + (advanced ? $"({temperature:0}°)" : "");
    }

    internal static string Header(Pan pan,int n,int tier) => tier<=0
        ? $"K0{n+1}  {QualitativeHeat(pan.BodyTemperatureCelsius)}（粗略）"
        : $"K0{n+1}  {pan.BodyTemperatureCelsius:0}°C  预估 {pan.PreviewScore().Score} 分";

    internal static string Footer(Pan pan,int tier)
    {
        if(tier<=0) return QualitativeLiquid(pan.WaterMicroliters,pan.OilMicroliters)+"\n修屏看温度和评分";
        bool advanced=tier>=2;
        string alert=Alert(pan,advanced);
        return Fluid("水",pan.WaterMicroliters,pan.WaterTemperatureCelsius,advanced)+"  "+
            Fluid("油",pan.OilMicroliters,pan.OilTemperatureCelsius,advanced)+
            (alert.Length==0?"":"\n"+alert);
    }
}
