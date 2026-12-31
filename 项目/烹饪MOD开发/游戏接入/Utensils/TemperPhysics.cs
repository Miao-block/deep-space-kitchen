#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

// Fixed thermal inertia in water-equivalent microlitres, never credited as liquid.
// Counting the vessel once per mix gives the same result over multiple small pours.
internal static class TemperPhysics
{
    internal const int Cold=-30,Hot=150;
    internal static double Receive(double current,long volume,double incoming,long amount)
    {
        const double wall=100000d;
        return current+(incoming-current)*amount/(wall+volume+amount);
    }
    internal static double Plate(double dish,double plate)=>dish+(plate-dish)*.20;
    internal static double EnergyFactor(int quality)=>1d-Math.Clamp(quality,-100,100)/200d;
}

internal static partial class CookingGameplay
{
    // Apply heat only to the outgoing plate. The unclaimed serving and the
    // empty plate must be identical on a failed transfer or a retry.
    private static FinishedPortion ApplyPlate(FinishedPortion dish,GameItem plate)
    {
        if(plate.identifier!=PlateId||plate.unitCount!=1||dish.IsDrink)return dish;
        // The native vessel reader supplies room temperature for an untreated plate.
        // Tempering a plate to exactly that value must not change its heat capacity.
        return TouchPlate(dish,NativeLiquidTemperature(plate));
    }
    private static FinishedPortion TouchPlate(FinishedPortion dish,double temperature)
    {
        var copy=dish.CaptureState();
        copy.PlateCelsius=temperature;
        copy.TemperatureCelsius=TemperPhysics.Plate(dish.TemperatureCelsius,temperature);
        return FinishedPortion.RestoreState(copy);
    }
}
#endif
