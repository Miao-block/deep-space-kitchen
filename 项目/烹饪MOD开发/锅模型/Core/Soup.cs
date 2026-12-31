namespace ProbablyStolenCooking.Core;

// The live state is always the liquid and its material ledger. This helper never
// stores a second dish, a previous price or a new inventory item.
public static class Soup
{
    internal static bool IsRiskTag(string tag) => tag is "有毒" or "异物" or "线缆" or "腐败" or
        "变质" or "腐烂" or "生产废渣" or "垃圾" or "杂物" or "工业" or "危险" or "剧毒" or
        "放射性" or "放射性调味盐" or "碎玻璃" or "金属碎屑" or "金属粉尘";

    public static bool IsSoup(long water, MaterialState material, IReadOnlyDictionary<string, decimal> tags) =>
        water > 0 && (tags.GetValueOrDefault("高汤") > 0 || material.OreWaterUl > 0 || material.FoodWaterUl > 0);

    internal static decimal FishMeat(MaterialState material) => material.IngredientAmountsById
        .Where(p => p.Key is "cooking_vat_fillet" or "fish_scrap" or "tiny_fish_fillet" or "small_fish_fillet"
            or "fish_fillet" or "large_fish_fillet" or "small_eel_fillet" or "eel_fillet")
        .Sum(p => Math.Max(0m,p.Value));

    // Trial concentration: 0.020 units per 400 mL. Scale to the actual
    // volume, independently of the customer's minimum order size.
    internal static bool ThickFishStock(MaterialState material, long volumeUl) =>
        volumeUl > 0 && material.FoodWaterUl > 0 &&
        Math.Min(material.BoiledFishExtract,FishMeat(material)) >= .020m * volumeUl / 400000m;

    public static long Quote(decimal cost, decimal waterCost, decimal multiplier)
    {
        if (cost < 0 || waterCost < 0 || multiplier < 0) throw new ArgumentOutOfRangeException();
        waterCost = Math.Min(cost, waterCost);
        decimal waterMult = multiplier < 1m ? multiplier : 1m + Math.Min(0.15m, (multiplier - 1m) * 0.15m);
        return checked((long)decimal.Round((cost - waterCost) * multiplier + waterCost * waterMult,
            0, MidpointRounding.AwayFromZero));
    }

    internal static FinishedPortion Describe(string name, LiquidPortion liquid)
    {
        var pan = new Pan(PanKind.Wok);
        if (!pan.TryReceiveLiquid(liquid)) throw new ArgumentException(nameof(liquid));
        var evaluation = CookingScore.Evaluate(pan);
        var contents = liquid.Contents;
        decimal waterCost = contents.Material.DrinkWeights.GetValueOrDefault(DrinkBatch.WaterCostKey);
        return new FinishedPortion(name, evaluation.Score, Quote(contents.PricedCost, waterCost, evaluation.Multiplier),
            liquid.MixedTemperatureCelsius, contents, liquid.Tastes, contents.Sources, Array.Empty<CookedIngredientState>(),
            liquid.WaterMicroliters, liquid.OilMicroliters, false, false)
        {
            NativeSolutes = liquid.NativeSolutes,
            ScoreNotes = CookingScore.SummarizeMatches(evaluation.Matches)
        };
    }

    // Shares follow the removed phases, including oil-first pouring. Subtract
    // exactly the returned amounts so the last serving gets every remainder.
    internal static PortionContents Share(PortionContents source, long water, long oil, long takeWater, long takeOil)
    {
        if (takeWater < 0 || takeOil < 0 || takeWater > water || takeOil > oil)
            throw new ArgumentOutOfRangeException(nameof(takeWater));
        if (takeWater == water && takeOil == oil) return source;
        decimal Split(decimal n) => water == 0 ? n * takeOil / oil : n * takeWater / water;
        decimal oilCost = Math.Min(source.Cost, source.Material.OilCost);
        bool oilOnly=water>0&&takeWater==0;
        var material=oilOnly?new MaterialState():source.Material.Map(Split);
        var tags=source.Tags.ToDictionary(p=>p.Key,p=>Split(p.Value));
        IngredientOrigin.SplitOil(source.Material,material,oil,0,takeOil,source.Tags,tags);
        OilInfusion.Split(source.Material,material,oil,takeOil);
        material.OilCost=oil>0?oilCost*takeOil/oil:0;
        var names=source.Sources.Where(n=>IngredientOrigin.IsOilLabel(n) || source.Material.Infusion?.Sources.ContainsKey(n)==true
            ?material.SourceAmounts.GetValueOrDefault(n)>0:!oilOnly);
        if(oilOnly)return new PortionContents(tags,cost:material.OilCost,sources:names,material:material,
            wasIrradiated:source.WasIrradiated,processingHistory:material.Infusion==null?null:source.ProcessingHistory);
        return new PortionContents(tags,source.Effects.ToDictionary(p => p.Key, p => Split(p.Value)),
            Split(source.Cost - oilCost) + material.OilCost,(int)Split(source.Calories),
            names,source.WasIrradiated,source.ProcessingHistory,material);
    }

    // Evaporation removes water, never salt, particles, costs or calories.
    internal static void Evaporate(PortionContents source, long water, long amount)
    {
        if (amount <= 0 || ReferenceEquals(source, PortionContents.Empty)) return;
        var material = source.Material;
        material.OreWaterUl = material.OreWaterUl * (water - amount) / water;
        material.FoodWaterUl = material.FoodWaterUl * (water - amount) / water;
        material.FishWaterUl = material.FishWaterUl * (water - amount) / water;
        material.FineFishWaterUl = material.FineFishWaterUl * (water - amount) / water;
    }
}

public sealed partial class Pan
{
    private void RecordOreWater()
    {
        if (ReferenceEquals(broth, PortionContents.Empty)) broth = new PortionContents();
        broth.Material.OreWaterUl = WaterMicroliters;
    }

    private void RecordFoodWater(IngredientPortion food, long release)
    {
        // Trial allocation: the solid retains one bowl's weight. Only water
        // actually released can carry part of its cost and calories away.
        long share=Math.Max(1,(long)(400000*Math.Min(1,food.SolidAmount)));
        long weight = checked(share + food.ReleasableWaterMicroliters);
        long prior = food.ReleasedWaterMicroliters;
        decimal Share(decimal n) => n * release / (weight - prior);
        var original = food.Contents;
        int calories = Math.Clamp((int)(((decimal)original.Calories + food.ReleasedCalories) *
            (prior + release) / weight) - food.ReleasedCalories, 0, original.Calories);
        var material = original.Material.Map(Share, dissolve: true);
        // An individual item can carry a luxury tag its ordinary SKU lacks.
        // Transfer the declared share with the juice, even when moved away.
        decimal luxury=Share(original.Tags.GetValueOrDefault("奢侈品"));
        var transferred = new PortionContents(
            tags:luxury>0 ? new Dictionary<string,decimal>{{"奢侈品",luxury}} : null,
            effects: original.Effects.ToDictionary(p => p.Key, p => Share(p.Value)),
            cost: Share(original.Cost), calories: calories, sources: original.Sources,
            wasIrradiated: original.WasIrradiated, processingHistory: original.ProcessingHistory, material: material);
        // Keep the solid's identity and preparation intact. Only the dissolved
        // share moves, with provenance and hazards even at trace concentration.
        food.Contents = SubtractContents(original, transferred);
        food.ReleasedCalories += calories;
        transferred.Material.FoodWaterUl += release;
        // Only actual juice from fish flesh enters this pool. Whole stock,
        // frames, flavouring and the remaining solid do not count as extract.
        transferred.Material.FishExtract += Soup.FishMeat(transferred.Material);
        broth = CombineContents(new[] { broth, transferred });
    }

    private void CookFishExtract()
    {
        var liquid = broth.Material;
        if (liquid.FishExtract <= 0 || Kind is not (PanKind.BoilingPot or PanKind.StewPot) ||
            WaterMicroliters < 150000 || WaterTemperatureCelsius < 90) return;
        bool fish = false;
        foreach (var part in Ingredients)
        {
            if (part.IsPrepared || part.ReleasedWaterMicroliters <= 0 || Soup.FishMeat(part.Contents.Material) <= 0) continue;
            if (part.Thermal.Maturity < 80 || part.Thermal.Charring >= 25 ||
                !part.Methods.Order.Any(x => x is "浸水煮" or "加盖炖")) return;
            fish = true;
        }
        if (!fish) return;
        liquid.BoiledFishExtract += liquid.FishExtract;
        liquid.FishExtract = 0;
    }

    private PortionContents WithDissolvedIngredients(PortionContents removed, long water)
    {
        if (water == 0) return removed;
        var shares = new List<PortionContents> { removed };
        foreach (var seasoning in seasonings)
        {
            var source = seasoning.Contents;
            if (seasoning.Distribution!=null || source.Material.AddedSaltUnits <= 0) continue;
            var moved = Soup.Share(source, WaterMicroliters, 0, water, 0);
            seasoning.Contents = water == WaterMicroliters ? PortionContents.Empty : SubtractContents(source, moved);
            shares.Add(moved);
        }
        var tags = new Dictionary<string, decimal>();
        foreach (var part in Ingredients.Select(i => i.Contents).Concat(seasonings.Select(s => s.Contents)))
        {
            foreach (var tag in part.Tags)
                if (Soup.IsRiskTag(tag.Key) || tag.Key is "人类来源" or "动物来源" or "鼠类来源" or "肉源不明")
                    tags[tag.Key] = tag.Value;
            if (part.Effects.GetValueOrDefault("有毒") > 0) tags["有毒"] = 1;
        }
        if (tags.Count > 0) shares.Add(new PortionContents(tags));
        return shares.Count > 1 ? CombineContents(shares) : removed;
    }
}
