namespace ProbablyStolenCooking.Core;

public sealed class FishFrame
{
    public const string Id="cooking_fish_frame";
    public decimal Seconds {get;set;}
    public decimal InitialCost {get;set;}
    public int InitialCalories {get;set;}
    public decimal RemainingTaste=>1m-Fraction;
    public bool Pale => Seconds>=24;
    internal decimal Fraction => Math.Min(Seconds,12m)/24m+Math.Max(0m,Math.Min(24m,Seconds)-12m)/48m;
    internal FishFrame Copy()=>new(){Seconds=Seconds,InitialCost=InitialCost,InitialCalories=InitialCalories};
}

public sealed partial class Pan
{
    internal void ExtractFishFrame(IngredientPortion item,double contact,double seconds)
    {
        var frame=item.Frame;
        if(frame==null || frame.Pale || contact<=0 || FreeWater<=0 ||
            WaterTemperatureCelsius<90 || item.Thermal.TemperatureCelsius<60) return;
        decimal previous=frame.Fraction;
        frame.Seconds=Math.Min(24m,frame.Seconds+(decimal)(contact*seconds));
        decimal current=frame.Fraction;
        decimal delta=current-previous;
        if(delta<=0) return;
        var original=item.Contents;
        int calories=(int)(frame.InitialCalories*current)-(int)(frame.InitialCalories*previous);
        decimal share=delta/(1m-previous);
        var material=original.Material.Map(x=>x*share,dissolve:true);
        var transfer=new PortionContents(tags:new Dictionary<string,decimal>{{"高汤",delta}}, effects:original.Effects.ToDictionary(x=>x.Key,x=>x.Value*share),
            cost:Math.Min(original.Cost,frame.InitialCost*delta), calories:Math.Min(original.Calories,calories),
            sources:original.Sources,wasIrradiated:original.WasIrradiated,material:material);
        item.Contents=SubtractContents(original,transfer);

        transfer.Material.BoneTaste=delta;
        broth=CombineContents(new[]{broth,transfer});
        tastes["鲜味"]=tastes.GetValueOrDefault("鲜味")+delta;
    }
}
