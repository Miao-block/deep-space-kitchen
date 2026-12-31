namespace ProbablyStolenCooking.Core;

// Keep the current foam and the most recent sugar addition on this ingredient.
// Earlier stages are replaced, so repeated doses never build an action log.
internal static class WhippedEgg
{
    private const string Sugar="拌糖", Spaced="分次拌糖";
    private static readonly string[] Peaks={"","全蛋起泡","打发软尖","打发挺峰","细密挺峰","过打消泡"};

    internal static int Stage(IngredientPortion egg)
    {
        if(egg.IsPrepared || egg.SolidAmount!=1 || !egg.TagAmounts.ContainsKey("蛋"))return 0;
        foreach(string step in egg.Methods.Order)
        {
            int i=Array.IndexOf(Peaks,step);
            if(i>0)return i;
        }
        return 0;
    }

    internal static decimal SugarDoses(IngredientPortion egg)=>
        egg.Contents.Material.SourceAmounts.GetValueOrDefault("白糖");

    internal static bool SpacedSugar(IngredientPortion egg)=>
        egg.Methods.Order.Contains(Spaced) && SugarDoses(egg)>=2;

    internal static string TrayName(IngredientPortion egg)
    {
        int stage=Stage(egg);
        return stage==0 ? egg.Name : Peaks[stage]+" · "+egg.Name;
    }

    internal static string PeakName(int stage)=>stage>0 && stage<Peaks.Length ? Peaks[stage] : "";

    internal static string? BakedName(IngredientPortion egg)=>Stage(egg) switch
    {
        2 or 3 or 4=>"烤蛋泡",
        5=>"塌陷的烤蛋泡",
        _=>null
    };

    // Cooling can lower the current temperature, never the peak reached in the pan.
    internal static bool HasSet(IngredientPortion egg) =>
        egg.Thermal.Maturity>0 || egg.Thermal.PeakTemperatureCelsius>=50;

    internal static bool CanBeat(IngredientPortion egg) =>
        !egg.IsPrepared && !egg.IsLiquidCarrier && egg.TagAmounts.ContainsKey("蛋") && egg.SolidAmount==1 &&
        egg.Cut==CutLevel.Whole && !HasSet(egg) && Stage(egg)!=5;

    internal static bool Apply(IngredientPortion egg,bool sugar)
    {
        if(!CanBeat(egg))return false;
        int stage=Stage(egg);
        var steps=egg.Methods.Order;
        if(sugar)
        {
            if(stage==0 || SugarDoses(egg)<1)return false;
            // A second pinch before another stroke is still a single addition.
            int first=steps.IndexOf(Sugar);
            if(first>=0 && first<steps.IndexOf(Peaks[stage]) && SugarDoses(egg)>=2)steps[first]=Spaced;
            else if(first<0 && !steps.Contains(Spaced))steps.Add(Sugar);
        }
        else
        {
            if(stage!=0)steps.Remove(Peaks[stage]);
            // Dispersed sugar holds the peak through one extra fold.
            int next=stage==3 && !SpacedSugar(egg)?5:stage+1;
            steps.Add(Peaks[next]);
        }
        return true;
    }

    internal static void Score(IngredientPortion egg,List<CookingScoreMatch> matches)
    {
        int stage=Stage(egg);
        int points=stage switch {2=>2,3=>5,4=>6,5=>-4,_=>0};
        if(points==0)return;
        matches.Add(new CookingScoreMatch(Peaks[stage],points));
        if(stage is 2 or 3 && SpacedSugar(egg))
            matches.Add(new CookingScoreMatch(Spaced,1));
    }
}
