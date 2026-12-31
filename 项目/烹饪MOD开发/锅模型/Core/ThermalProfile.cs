namespace ProbablyStolenCooking.Core;

/// <summary>Prototype coefficients. Capacities use energy units per degree Celsius, with 1 mL water as the reference.</summary>
public sealed class ThermalProfile
{
    public double AmbientCelsius { get; set; } = 20;
    public double LowTargetCelsius { get; set; } = 165;
    public double MediumTargetCelsius { get; set; } = 235;
    public double HighTargetCelsius { get; set; } = 330;
    public double BodyHeatCapacity { get; set; } = 550;
    public double BodyHeatingResponse { get; set; } = 0.085;
    public double BodyCoolingResponse { get; set; } = 0.007;
    public double WaterResponse { get; set; } = 100;
    public double OilResponse { get; set; } = 85;
    public double WaterOilResponse { get; set; } = 18;
    public double OilHeatCapacityPerMilliliter { get; set; } = 0.48;
    public double WaterLatentHeatPerMilliliter { get; set; } = 680;
    // Daytime trial only. Condensate returns to the pan; SettleNight has its own fixed losses.
    public double LidCondensationFraction { get; set; } = 0.72;
    public double BottomResponse { get; set; } = 0.50;
    public double UpperResponse { get; set; } = 0.075;
    public double ImmersedResponse { get; set; } = 0.38;
    public double CoolingResponse { get; set; } = 0.06;
    public double CutResponsePerLevel { get; set; } = 0.14;
    public double OilCoveredBodyFraction { get; set; } = 0.30;
    public double SteamResponse { get; set; } = 0.15;
    public double WallScale { get; set; } = 1;
    public IReadOnlyList<double>? WallWeights { get; set; }
    // Trial settings. Only uninterrupted stove heating above the ingredient's char threshold counts.
    public double CharcoalSeconds { get; set; } = 10;
    public decimal CharcoalBitterness { get; set; } = 1;
    public double StepSeconds { get; set; } = 0.1;

    internal ThermalProfile CopyValidated()
    {
        foreach (double temperature in new[] { AmbientCelsius, LowTargetCelsius, MediumTargetCelsius, HighTargetCelsius })
            Check.Temperature(temperature, nameof(temperature));
        Check.InRange(AmbientCelsius, -273.15, 100, nameof(AmbientCelsius));
        Check.InRange(BodyHeatCapacity, 0.001, 1e6, nameof(BodyHeatCapacity));
        Check.InRange(OilHeatCapacityPerMilliliter, 0.001, 1e6, nameof(OilHeatCapacityPerMilliliter));
        Check.InRange(WaterLatentHeatPerMilliliter, 0.001, 1e6, nameof(WaterLatentHeatPerMilliliter));
        Check.InRange(LidCondensationFraction, 0, 1, nameof(LidCondensationFraction));
        Check.InRange(OilCoveredBodyFraction, 0, 1, nameof(OilCoveredBodyFraction));
        Check.InRange(CharcoalSeconds, 0.001, 86400, nameof(CharcoalSeconds));
        if (CharcoalBitterness <= 0 || CharcoalBitterness > 1000000)
            throw new ArgumentOutOfRangeException(nameof(CharcoalBitterness));
        Check.InRange(StepSeconds, 0.005, 0.25, nameof(StepSeconds));
        foreach (double rate in new[] { BodyHeatingResponse, BodyCoolingResponse, WaterResponse, OilResponse,
            WaterOilResponse, BottomResponse, UpperResponse, ImmersedResponse, CoolingResponse,
            CutResponsePerLevel, SteamResponse, WallScale })
            Check.InRange(rate, 0, 1e6, nameof(rate));
        var copy = (ThermalProfile)MemberwiseClone();
        if (WallWeights != null)
        {
            if (WallWeights.Count > Pan.IngredientCapacity)
                throw new ArgumentOutOfRangeException(nameof(WallWeights));
            copy.WallWeights = WallWeights.Select(value => Check.InRange(value, 0, 1e6, nameof(WallWeights))).ToArray();
        }
        return copy;
    }

    internal static double Approach(double previous, double target, double response, double seconds) =>
        target + (previous - target) * Math.Exp(-response * seconds);
}

public sealed class FoodThermalProfile
{
    public FoodThermalProfile(double startCelsius, double standardCelsius, double standardSeconds,
        double charStartCelsius, double charPointsPerDegreeSecond = 0.025, double maxMaturityMultiplier = 1.5)
    {
        StartCelsius = Check.Temperature(startCelsius, nameof(startCelsius));
        StandardCelsius = Check.Temperature(standardCelsius, nameof(standardCelsius));
        if (standardCelsius <= startCelsius)
            throw new ArgumentOutOfRangeException(nameof(standardCelsius));
        StandardSeconds = Check.InRange(standardSeconds, 0.001, 1e9, nameof(standardSeconds));
        CharStartCelsius = Check.Temperature(charStartCelsius, nameof(charStartCelsius));
        CharPointsPerDegreeSecond = Check.InRange(charPointsPerDegreeSecond, 0, 100, nameof(charPointsPerDegreeSecond));
        MaxMaturityMultiplier = Check.InRange(maxMaturityMultiplier, 0, 100, nameof(maxMaturityMultiplier));
    }

    public double StartCelsius { get; }
    public double StandardCelsius { get; }
    public double StandardSeconds { get; }
    public double CharStartCelsius { get; }
    public double CharPointsPerDegreeSecond { get; }
    public double MaxMaturityMultiplier { get; }
    public double MaturityPerSecond(double temperatureCelsius) =>
        100 / StandardSeconds * Math.Clamp((temperatureCelsius - StartCelsius) / (StandardCelsius - StartCelsius),
            0, MaxMaturityMultiplier);
    public double CharringPerSecond(double temperatureCelsius) =>
        Math.Max(0, temperatureCelsius - CharStartCelsius) * CharPointsPerDegreeSecond;

    private static readonly FoodThermalProfile roe = new(55, 80, 45, 120);
    private static readonly FoodThermalProfile meat = new(70, 120, 75, 150);
    private static readonly FoodThermalProfile fruit = new(90, 110, 50, 135);
    private static readonly FoodThermalProfile root = new(80, 105, 80, 155);
    private static readonly FoodThermalProfile stoneFruit = new(155, 190, 95, 230);
    public static FoodThermalProfile ForFood(string name) => name switch
    {
        "鱼卵" => roe, "营养果" => fruit, "淀粉根" => root, "石头果" => stoneFruit, _ => meat
    };
}

