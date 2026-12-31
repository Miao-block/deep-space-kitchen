namespace ProbablyStolenCooking.Core;

public sealed partial class Pan
{
    public void Advance(TimeSpan elapsed) => AdvanceAtRate(elapsed, IsOnStove ? Heat switch
    {
        HeatLevel.Low => thermal.LowTargetCelsius,
        HeatLevel.Medium => thermal.MediumTargetCelsius,
        HeatLevel.High => thermal.HighTargetCelsius,
        _ => null
    } : null);

    /// <summary>Compatibility entry point for callers providing normalized stove power.</summary>
    public void Advance(TimeSpan elapsed, double heat)
    {
        Check.InRange(heat, 0, 1, nameof(heat));
        double? target = heat > 0 && IsOnStove
            ? thermal.AmbientCelsius + (thermal.HighTargetCelsius - thermal.AmbientCelsius) * heat
            : null;
        AdvanceAtRate(elapsed, target);
    }

    /// <summary>The night batch uses SettleNight and suppresses daytime ticks.</summary>
    public void AdvanceDaytimeTick(bool isNightSimulationRunning = false)
    {
        if (!isNightSimulationRunning)
            Advance(TimeSpan.FromSeconds(1));
    }

    private void AdvanceAtRate(TimeSpan elapsed, double? stoveTarget)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed));

        if (elapsed>TimeSpan.Zero) Changed();
        if (!stoveTarget.HasValue && elapsed > TimeSpan.Zero)
            InterruptCarbonization();
        if (stoveTarget.HasValue && elapsed > TimeSpan.Zero && (ingredientCount > 0 || LiquidMicroliters > 0))
            process.Add("加热");
        long stepTicks = TimeSpan.FromSeconds(thermal.StepSeconds).Ticks;
        for (long remaining = elapsed.Ticks; remaining > 0;)
        {
            if (!stoveTarget.HasValue && IsAtAmbient())
                return;
            long current = Math.Min(stepTicks, remaining);
            HeatStep(current / (double)TimeSpan.TicksPerSecond, stoveTarget);
            remaining -= current;
        }
    }

    private bool IsAtAmbient() =>
        AtAmbient(BodyTemperatureCelsius) && AtAmbient(WaterTemperatureCelsius) && AtAmbient(OilTemperatureCelsius)
        && positions.All(portion => portion == null || AtAmbient(portion.Thermal.TemperatureCelsius))
        && seasonings.All(portion => AtAmbient(portion.Thermal.TemperatureCelsius));
    
    private bool AtAmbient(double value) => Math.Abs(value - thermal.AmbientCelsius) < 1e-8;

    private void HeatStep(double seconds, double? stoveTarget)
    {
        double ambient = thermal.AmbientCelsius;
        BodyTemperatureCelsius = ThermalProfile.Approach(BodyTemperatureCelsius, stoveTarget ?? ambient,
            stoveTarget.HasValue ? thermal.BodyHeatingResponse : thermal.BodyCoolingResponse, seconds);

        // Transfer energy between reservoirs with the same exchanged quantity on each side.
        double body = BodyTemperatureCelsius;
        double water = WaterTemperatureCelsius;
        double oil = OilTemperatureCelsius;
        double waterCapacity = WaterMicroliters / 1000.0;
        double oilCapacity = OilMicroliters / 1000.0 * thermal.OilHeatCapacityPerMilliliter;
        if (waterCapacity > 0)
            Exchange(ref body, thermal.BodyHeatCapacity, ref water, waterCapacity,
                thermal.WaterResponse * WaterWallWeight * thermal.WallScale, seconds);
        if (oilCapacity > 0)
            Exchange(ref body, thermal.BodyHeatCapacity, ref oil, oilCapacity,
                thermal.OilResponse * OilWallWeight * thermal.WallScale, seconds);
        if (waterCapacity > 0 && oilCapacity > 0)
            Exchange(ref water, waterCapacity, ref oil, oilCapacity, thermal.WaterOilResponse, seconds);
        BodyTemperatureCelsius = body;
        WaterTemperatureCelsius = Math.Min(100, water);
        OilTemperatureCelsius = oil;
        ApplyEvaporation((water - 100) * waterCapacity);
        if (stoveTarget.HasValue && oreSlots.Count > 0 && ProducesSteam)
            RecordOreWater();

        double airTarget = ambient + (body - ambient) * 0.18;
        double steamTarget = WaterMicroliters == 0 ? ambient : WaterTemperatureCelsius;
        for (int index = 0; index < PositionCount; index++)
        {
            IngredientPortion? portion = positions[index];
            if (portion == null)
                continue;
            bool startedHot = stoveTarget.HasValue && portion.Thermal.Maturity == 100 &&
                portion.Thermal.Charring == 100 && portion.Thermal.TemperatureCelsius > portion.FoodThermal.CharStartCelsius;
            HeatIngredient(portion, index, body, airTarget, steamTarget, seconds);
            HeatDough(portion,seconds);
            ReleaseIntrinsicMoistureAndFat(portion);
            InfuseOnion(portion,index);
            if (!portion.CharcoalReady && portion.CanCarbonize)
            {
                bool staysHot = startedHot && portion.Thermal.TemperatureCelsius > portion.FoodThermal.CharStartCelsius;
                portion.CharcoalSeconds = staysHot ? portion.CharcoalSeconds + seconds : 0;
                if (portion.CharcoalSeconds + 1e-9 >= thermal.CharcoalSeconds)
                {
                    portion.CharcoalSeconds = thermal.CharcoalSeconds;
                    portion.CharcoalReady = true;
                }
            }
        }
        CookFishExtract();
        foreach (var seasoning in seasonings)
        {
            double seasoningResponse = thermal.UpperResponse + (WaterMicroliters > 0 ? thermal.SteamResponse : 0);
            double seasoningTarget = WaterMicroliters > 0 ? Math.Max(airTarget, steamTarget) : airTarget;
            seasoning.Thermal.Advance(seasoningTarget, seasoningResponse, seconds,
                seasoning.TracksDoneness ? FoodThermalProfile.ForFood(seasoning.Name) : null);
        }
        BloomChili(poured:false);
        Coat(turned:false);
    }

    private void HeatIngredient(IngredientPortion portion, int index, double body, double airTarget, double steamTarget,
        double seconds)
    {
        LayerCoverage coverage = GetCoverage(index);
        double contact = coverage.WaterContact + coverage.OilContact;
        double direct = index switch { 0 => 1, 1 => 0.55, 2 => 0.28, _ => 0 };
        RecordContact(portion,coverage,direct,body,seconds);
        ExtractFishFrame(portion,coverage.WaterContact,seconds);
        double bodyRate = thermal.BottomResponse * direct * (1 - contact + coverage.OilContact * thermal.OilCoveredBodyFraction);
        double waterRate = thermal.ImmersedResponse * coverage.WaterContact;
        double oilRate = thermal.ImmersedResponse * coverage.OilContact;
        double vaporRate = WaterMicroliters > 0 ? thermal.SteamResponse * coverage.Air : 0;
        double airRate = thermal.UpperResponse * coverage.Air + thermal.CoolingResponse * (1 - contact);
        double response = bodyRate + waterRate + oilRate + vaporRate + airRate;
        if (response == 0)
        {
            portion.Advance(portion.Thermal.TemperatureCelsius, 0, seconds);
            return;
        }
        double target = (bodyRate * body + waterRate * WaterTemperatureCelsius + oilRate * OilTemperatureCelsius +
            vaporRate * steamTarget + airRate * airTarget) / response;
        portion.Advance(target, response * (1 + (int)portion.Cut * thermal.CutResponsePerLevel), seconds);
    }

    private void ReleaseIntrinsicMoistureAndFat(IngredientPortion portion)
    {
        if (portion.IsPrepared || portion.Thermal.TemperatureCelsius < 55.0) return;
        double progress = Math.Clamp(portion.Thermal.Maturity / 100.0, 0.0, 1.0);
        if (progress <= 0.0) return;

        if (portion.ReleasableWaterMicroliters > portion.ReleasedWaterMicroliters)
        {
            long target = (long)Math.Round(portion.ReleasableWaterMicroliters * progress);
            long want = target - portion.ReleasedWaterMicroliters;
            long space = LiquidCapacityMicroliters - LiquidMicroliters;
            long release = Math.Min(want, space);
            if (release > 0)
            {
                MixLiquid(LiquidKind.Water, release, Math.Min(100.0, portion.Thermal.TemperatureCelsius));
                RecordFoodWater(portion, release);
                // This is the water released by this one piece, not the
                // fish solids used for overnight jelly or the whole broth.
                var tags=portion.TagAmounts;
                if(portion.Frame==null&&tags.GetValueOrDefault("鱼")>0&&tags.GetValueOrDefault("肉")>0&&
                    tags.GetValueOrDefault("鱼卵")==0&&tags.GetValueOrDefault("鱼骨")==0)
                {
                    broth.Material.FishWaterUl+=release;
                    if(portion.Cut>=CutLevel.FinelyChopped)broth.Material.FineFishWaterUl+=release;
                }
                portion.ReleasedWaterMicroliters += release;
            }
        }

        if (portion.ReleasableFatMicroliters > portion.ReleasedFatMicroliters)
        {
            long target = (long)Math.Round(portion.ReleasableFatMicroliters * progress);
            long want = target - portion.ReleasedFatMicroliters;
            long space = LiquidCapacityMicroliters - LiquidMicroliters;
            long release = Math.Min(want, space);
            if (release > 0)
            {
                MixLiquid(LiquidKind.Oil, release, portion.Thermal.TemperatureCelsius);
                portion.ReleasedFatMicroliters += release;
            }
        }
    }

    private static void Exchange(ref double first, double firstCapacity, ref double second, double secondCapacity,
        double conductance, double seconds)
    {
        double inverseCapacity = (1 / firstCapacity) + (1 / secondCapacity);
        double energy = (first - second) / inverseCapacity * (1 - Math.Exp(-conductance * inverseCapacity * seconds));
        first -= energy / firstCapacity;
        second += energy / secondCapacity;
    }
}

