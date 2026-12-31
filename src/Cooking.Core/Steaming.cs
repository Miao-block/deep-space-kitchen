namespace ProbablyStolenCooking.Core;

public sealed partial class Pan
{
    // A basket is a real second pan in storage. Its food never touches the lower
    // liquid, the stove, or the seasoning pool, even when the pot boils dry.
    public bool ProducesSteam => FreeWater > 0 && WaterTemperatureCelsius >= 99.9;
    public string SteamStatus => FreeWater<=0 ? "缺水" : ProducesSteam ? "出汽" : "等汽";
    private bool ventedBasket;

    public void SteamTick(Pan? basket)
    {
        if (ReferenceEquals(this,basket)) throw new ArgumentException(nameof(basket));
        basketAttachedDuringTick=basket!=null;
        ventedBasket = basket != null && !basket.IsCovered;
        try
        {
            // Resolve the final drop of water before giving the basket another tick.
            AdvanceDaytimeTick();
            basket?.AdvanceSteam(ProducesSteam);
        }
        finally { ventedBasket = false; basketAttachedDuringTick=false; }
    }

    public void AdvanceSteam(bool steam)
    {
        if (!steam && IsAtAmbient()) return;
        Changed();
        if (steam && ingredientCount>0) process.Add("蒸制");
        double target = steam ? (IsCovered ? 100 : 96) : thermal.AmbientCelsius;
        double rate = steam ? thermal.SteamResponse * (IsCovered ? 1.4 : 1) : thermal.CoolingResponse;
        BodyTemperatureCelsius = ThermalProfile.Approach(BodyTemperatureCelsius,target,rate,1);
        foreach (var food in Ingredients)
        {
            if(steam && !food.IsPrepared) food.Methods.Record("蒸制",1);
            food.Advance(target, rate * (1 + (int)food.Cut * thermal.CutResponsePerLevel), 1);
            HeatDough(food,1,steamed:steam,residual:!steam);
        }
    }

    // Resolve one bounded cooking interval, then cool both inventories without
    // sending either through the covered stock-pot conversion.
    public void SteamNight(Pan basket,long nightId)
    {
        if (LastSettledNight >= nightId) return;
        if (IsOnStove && Heat!=HeatLevel.Off)
        {
            // Let larger pots come to the boil before counting the steam interval.
            for(int i=0;i<420 && FreeWater>0 && !ProducesSteam;i++) SteamTick(basket);
            for(int i=0;i<90 && FreeWater>0 && ProducesSteam;i++) SteamTick(basket);
        }
        Heat=basket.Heat=HeatLevel.Off;
        SettleNight(nightId);
        basket.SettleNight(nightId);
    }
}
