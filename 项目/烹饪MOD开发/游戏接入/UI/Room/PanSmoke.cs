#if COOKING_WALL
namespace ProbablyStolenCooking.Core;

public sealed partial class Pan
{
    internal bool HasSolidFood => ingredientCount > 0;
    // Visual feedback only. Ignore cold remnants and do not allocate Ingredients per frame.
    internal float SmokeLevel
    {
        get
        {
            double level=OilMicroliters>0 && OilTemperatureCelsius>=195 ? .35 : 0;
            foreach(var part in positions)
            {
                if (part==null) continue;
                var heat=part.Thermal;
                if (heat.TemperatureCelsius>=120 && heat.Charring>=10)
                    level=System.Math.Max(level,System.Math.Min(1,.20+(heat.Charring-10)/75));
            }
            foreach(var seasoning in seasonings)
                if(seasoning.TracksDoneness && seasoning.Thermal.TemperatureCelsius>=120 && seasoning.Thermal.Charring>=10)
                    level=System.Math.Max(level,System.Math.Min(.7,.18+seasoning.Thermal.Charring/125));
            return (float)level;
        }
    }
}
#endif
