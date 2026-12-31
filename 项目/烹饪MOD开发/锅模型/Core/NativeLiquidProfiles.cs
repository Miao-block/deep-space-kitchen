namespace ProbablyStolenCooking.Core;

public static class NativeLiquidProfiles
{
    // Trial sensory units per mL. The native identifier remains authoritative.
    public static IReadOnlyDictionary<string,(string Name,string Category,string Flavor,decimal Units)> All { get; } =
        new Dictionary<string,(string,string,string,decimal)>(StringComparer.Ordinal)
        {
            ["water"] = ("水", "水", "无", 0m),
            ["heavy_metal"] = ("重金属", "杂质", "金属味", 1m),
            ["organic_waste"] = ("有机废物", "杂质", "土腥味", 1m),
            ["microplastic"] = ("微塑料", "杂质", "塑料味", 1m),
            ["microbe"] = ("微生物", "杂质", "腐味", 1m),
            ["chemical_contaminant"] = ("化学污染物", "杂质", "化学味", 1m),
            ["physical_contaminant"] = ("物理污染物", "杂质", "土腥味", 1m),
            ["mineral"] = ("矿物质", "杂质", "矿物味", 1m),
            ["dream_cap_mush"] = ("梦帽菇糊", "梦系", "草味", 0.04m),
            ["dream_cap_extract"] = ("梦帽菇萃取液", "梦系", "苦味", 0.04m),
            ["plant_matter"] = ("植物质", "植物质", "草味", 0.01m),
            ["alcohol"] = ("酒精", "酒类", "酒味", 0.01m),
            ["caffeine"] = ("咖啡因", "特殊", "苦味", 0.04m),
            ["protein"] = ("蛋白质", "食物", "鲜味", 0.01m),
            ["fat"] = ("脂肪/油脂", "油", "油香", 0.004m),
            ["starch"] = ("淀粉", "食物", "谷香", 0.003m),
            ["sugar"] = ("糖", "食物", "甜味", 0.01m),
            ["coffee_mush"] = ("咖啡豆糊", "食物", "苦味", 0.01m),
            ["contraceptive"] = ("避孕激素", "药剂", "药味", 0.04m),
            ["zyanide"] = ("山奈德", "危险", "化学味", 0.04m),
            ["nightmare_extract"] = ("梦魇帽菇萃取液", "梦系", "苦味", 0.04m),
            ["nightmare_cap_mush"] = ("梦魇帽菇糊", "梦系", "草味", 0.04m),
            ["chlorine"] = ("氯", "危险", "化学味", 0.04m),
            ["synaprest"] = ("赛纳普斯", "药剂", "药味", 0.04m),
            ["fanta"] = ("芬太", "药剂", "药味", 0.04m),
            ["methylol"] = ("N-羟甲基碱", "工业", "化学味", 0.04m),
            ["reducing_agent"] = ("还原剂", "工业", "化学味", 0.04m),
            ["acid"] = ("酸", "工业", "酸味", 0.04m),
            ["base"] = ("碱", "工业", "碱味", 0.04m),
            ["stabilizing_agent"] = ("稳定剂", "工业", "化学味", 0.04m),
            ["debris"] = ("不溶性碎屑", "杂物", "土腥味", 0.04m),
            ["lipobond_agent"] = ("脂合剂", "工业", "化学味", 0.04m),
            ["livestock_steroid"] = ("牲畜类固醇血清", "药剂", "药味", 0.04m),
            ["livestock_immunity"] = ("牲畜免疫血清", "药剂", "药味", 0.04m),
            ["wine_extract"] = ("果酿萃取液", "酒类", "酒味", 0.01m),
            ["nomore"] = ("奥克莫吸", "药剂", "药味", 0.04m),
            ["char"] = ("木炭", "杂物", "焦味", 0.04m),
            ["saltpeter"] = ("硝石", "工业", "矿物味", 0.04m),
            ["catalytic_culture"] = ("催化菌种", "特殊", "发酵味", 0.04m),
            ["sulfur"] = ("硫磺", "工业", "硫味", 0.04m),
            ["black_powder"] = ("火药", "危险", "焦味", 0.04m),
        };

    // The order and identifiers in All follow Liquid.InitLiquid. Separate aroma
    // coefficients let tuning keep the original dominant taste of each part.
    public static IReadOnlyDictionary<string,(string Flavor,decimal Units)> Notes { get; } =
        new Dictionary<string,(string,decimal)>(StringComparer.Ordinal)
        {
            ["heavy_metal"] = ("铁锈味", 0.25m),
            ["organic_waste"] = ("腐味", 0.30m),
            ["microplastic"] = ("化学味", 0.05m),
            ["microbe"] = ("发酵味", 0.12m),
            ["chemical_contaminant"] = ("药味", 0.12m),
            ["physical_contaminant"] = ("粉尘味", 0.20m),
            ["mineral"] = ("咸味", 0.20m),
            ["dream_cap_mush"] = ("菌香", 0.012m),
            ["dream_cap_extract"] = ("菌香", 0.015m),
            ["plant_matter"] = ("青涩味", 0.004m),
            ["alcohol"] = ("辛味", 0.003m),
            ["caffeine"] = ("药味", 0.006m),
            ["protein"] = ("腥味", 0.002m),
            ["fat"] = ("油腻", 0.006m),
            ["starch"] = ("甜味", 0.0005m),
            ["coffee_mush"] = ("烘焙香", 0.008m),
            ["contraceptive"] = ("苦味", 0.008m),
            ["zyanide"] = ("苦味", 0.010m),
            ["nightmare_extract"] = ("霉味", 0.015m),
            ["nightmare_cap_mush"] = ("霉味", 0.012m),
            ["chlorine"] = ("消毒水味", 0.025m),
            ["synaprest"] = ("酸味", 0.006m),
            ["fanta"] = ("甜味", 0.007m),
            ["methylol"] = ("碱味", 0.008m),
            ["reducing_agent"] = ("金属味", 0.008m),
            ["acid"] = ("化学味", 0.009m),
            ["base"] = ("苦味", 0.012m),
            ["stabilizing_agent"] = ("粉尘味", 0.006m),
            ["debris"] = ("粉尘味", 0.014m),
            ["lipobond_agent"] = ("油腻", 0.010m),
            ["livestock_steroid"] = ("腥味", 0.009m),
            ["livestock_immunity"] = ("发酵味", 0.007m),
            ["wine_extract"] = ("果香", 0.008m),
            ["nomore"] = ("苦味", 0.005m),
            ["char"] = ("苦味", 0.025m),
            ["saltpeter"] = ("苦味", 0.012m),
            ["catalytic_culture"] = ("酸味", 0.012m),
            ["sulfur"] = ("腐味", 0.015m),
            ["black_powder"] = ("硫味", 0.018m),
        };

    public const decimal DistrictWaterUnitsPerMl = 0.25m;

    public static Dictionary<string,decimal> Tastes(IEnumerable<KeyValuePair<string,int>> parts)
    {
        var result = new Dictionary<string,decimal>();
        foreach (var part in parts)
        {
            if (part.Value <= 0) continue;
            var profile = All[part.Key];
            decimal ml = part.Value / 1000m;
            if (profile.Units > 0)
                result[profile.Flavor] = result.GetValueOrDefault(profile.Flavor) + ml * profile.Units;
            if (Notes.TryGetValue(part.Key, out var note))
                result[note.Flavor] = result.GetValueOrDefault(note.Flavor) + ml * note.Units;
            if (profile.Category == "杂质")
                result["下层区水味"] = result.GetValueOrDefault("下层区水味") + ml * DistrictWaterUnitsPerMl;
        }
        return result;
    }

    // Only a newly filled bottle gets an origin note. Later refills use actual
    // native parts and the carried-liquid ledger, never the original bottle ID.
    public static Dictionary<string,decimal> NewOilTastes(string id,int microliters)
    {
        var tastes = Tastes(new Dictionary<string,int> { ["fat"] = microliters });
        if (microliters <= 0) return tastes;
        (string flavor,decimal strength) = id switch
        {
            "cooking_kelp_oil" => ("海藻味", 0.004m),
            "cooking_fungus_oil" => ("菌香", 0.004m),
            "cooking_synthetic_animal_oil" => ("肉香", 0.002m),
            "cooking_native_animal_oil" => ("肉香", 0.005m),
            "cooking_native_plant_oil" => ("草味", 0.004m),
            _ => ("草味", 0.001m)
        };
        tastes[flavor] = microliters / 1000m * strength;
        return tastes;
    }
}
