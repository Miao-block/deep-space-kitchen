namespace ProbablyStolenCooking.Core;

public sealed partial class Pan
{
    // Visual guide for the free sauce. These are texture weights for the spoon
    // and the fading trail, not more ingredients or a new score multiplier.
    public double SauceThickness
    {
        get
        {
            if(WaterMicroliters==0)return 0;
            double heat=Math.Clamp((WaterTemperatureCelsius-40)/45,0,1);
            double body=0;
            foreach(var source in broth.Material.SourceAmounts)
                body+=(double)source.Value*Binding(source.Key,heat);
            foreach(var spice in seasonings)
            {
                double strength=Binding(spice.Name,heat);
                if(strength>0)body+=strength*(double)spice.Doses;
            }
            foreach(var item in positions)
            {
                if(item==null || item.IsPrepared)continue;
                body+=Binding(item.Name,heat)*(double)item.SolidAmount;
            }
            return Math.Clamp(body*100000/(WaterMicroliters+OilMicroliters*.25),0,1);
        }
    }

    private static double Binding(string name,double heat)=>name switch
    {
        "合成蛋液"=>.06+.59*heat,
        "合成面粉" or "淀粉根粉"=>.08+.72*heat,
        "植脂乳粉"=>.10+.13*heat,
        "白糖"=>.08+.20*heat,
        "糖荚糖浆"=>.24+.16*heat,
        "合成酱油"=>.04+.04*heat,
        _=>0
    };

    public string SpoonCoating=>WaterMicroliters==0
        ?OilMicroliters>0?"只剩油层":"锅底无汁"
        :SauceThickness switch
        {
            <.15=>"稀，勺背不挂汁",
            <.45=>"勺背挂薄汁",
            <.75=>"挂勺，划痕慢慢合拢",
            _=>"浓稠，勺背留痕"
        };
}
