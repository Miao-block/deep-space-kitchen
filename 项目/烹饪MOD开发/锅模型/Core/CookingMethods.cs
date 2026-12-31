using System.Globalization;

namespace ProbablyStolenCooking.Core;

public sealed class CookingMethods
{
    public Dictionary<string,double> Seconds { get; set; } = new();
    public List<string> Order { get; set; } = new();
    public double RecentHotTurn { get; set; }

    public CookingMethods Copy() => new() {Seconds=new(Seconds),Order=new(Order),RecentHotTurn=RecentHotTurn};
    internal string Key => string.Join("/",Order)+"|"+string.Join("/",Seconds.OrderBy(p=>p.Key).Select(p=>p.Key+p.Value.ToString("R",CultureInfo.InvariantCulture)));

    internal void Record(string method,double seconds)
    {
        if (seconds<=0) return;
        double total=Seconds.GetValueOrDefault(method)+seconds;
        Seconds[method]=total;
        if (total>=3 && !Order.Contains(method)) Order.Add(method);
    }
}
public sealed partial class Pan
{
    private bool basketAttachedDuringTick;
    private void RecordContact(IngredientPortion part,LayerCoverage coverage,double direct,double body,double seconds)
    {
        if (part.IsPrepared && !part.PreviousPreparation.Any(p=>p.Dough!=null)) return;
        var methods=part.Methods;
        double turn=Math.Min(methods.RecentHotTurn,seconds);
        methods.RecentHotTurn=Math.Max(0,methods.RecentHotTurn-seconds);
        if(part.Thermal.TemperatureCelsius<60) return;
        if(coverage.WaterContact>=0.5 && WaterTemperatureCelsius>=90)
            methods.Record(IsCovered && !basketAttachedDuringTick?"加盖炖":"浸水煮",seconds);
        else if(IsCovered && !basketAttachedDuringTick && FreeWater>0 && WaterTemperatureCelsius>=90)
            methods.Record("加盖炖",seconds);
        else if(coverage.OilContact>0 && OilTemperatureCelsius>=120 && turn>0)
            methods.Record("热油炒",turn);
        else if(direct>=0.5 && coverage.WaterContact<0.25 && body>=120)
            methods.Record("贴底煎",seconds);
    }
}
