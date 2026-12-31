namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string DrinkBasic = "cooking_drink_pack_basic";
    internal const string DrinkPlus = "cooking_drink_pack_plus";
    internal const string DrinkFine = "cooking_drink_pack_fine";
    internal const string DrinkTeaPack = "cooking_drink_pack_tea";

    private static Dictionary<string, string[]> PackContents()
    {
        string[] basic = { "cooking_hydro_apple", "nutrifruit", "wine_berry", "wine_berry",
            "cooking_white_sugar", "cooking_sweet_leaf", "cooking_sweet_salt" };
        string[] plus = basic.Concat(new[] { "cooking_white_sugar", "cooking_white_sugar",
            "cooking_flavor_orange", "cooking_flavor_apple" }).ToArray();
        string[] fine = { "cooking_white_sugar", "cooking_sweet_leaf", "cooking_sweet_salt",
            "cooking_flavor_orange", "cooking_flavor_apple", "cooking_flavor_banana" };
        string[] tea = { "cooking_green_tea", "cooking_green_tea", "cooking_black_tea", "cooking_black_tea",
            "cooking_milk_powder", "cooking_milk_powder", "cooking_tapioca_pearl", "cooking_tapioca_pearl",
            "cooking_white_sugar", "cooking_pod_syrup" };

        return new(StringComparer.Ordinal)
        {
            [DrinkBasic] = basic, [DrinkPlus] = plus, [DrinkFine] = fine, [DrinkTeaPack] = tea,
            [BasicPantryPackId] = new[] { OilId, SaltId, "cooking_soy", "cooking_vinegar", "cooking_umami_powder" },
            [FinePantryPackId] = new[] { "cooking_native_plant_oil", "cooking_native_animal_oil", "cooking_fish_sauce", "cooking_pepper_mix", "cooking_pod_syrup" }
        };
    }

    // Preserve all six factories for old saves. An unavailable pack must not stop
    // registration of unrelated tools or make a missing ID look like a seasoning.
    private static readonly Dictionary<string, string[]> PantryPacks = PackContents();
    private static string? PackLabel(string key) => key switch
    {
        "nutrifruit" => "营养果",
        "wine_berry" => "荧光莓",
        _ => PantryFoods.TryGetValue(key, out var food) ? food.Name :
            Seasonings.TryGetValue(key, out var spice) ? spice.Name :
            Oils.TryGetValue(key, out var oil) ? oil.Name : null
    };

    internal static bool CanStockPack(string id) => PantryPacks.TryGetValue(id, out var stock) &&
        stock.Length > 0 && stock.All(key => PackLabel(key) != null && DirectoryMaster.GetFactory<GameItem>(key) != null);

    private static void RegisterDrinkPacks(ModItemDirectory directory)
    {
        foreach (var pack in PantryPacks)
        {
            var missing = pack.Value.Where(key => PackLabel(key) == null).Distinct().ToArray();
            if (missing.Length != 0) log?.Log($"[COOKING_PACK_UNAVAILABLE] {pack.Key}: {string.Join(", ", missing)}");
        }

        void Pack(string id, string name, long price, string slogan)
        {
            var stock = PantryPacks[id];
            string Label(string key) => PackLabel(key) ?? "缺件（" + key + "）";
            var list = stock.GroupBy(x => x).Select(g => Label(g.Key) + "×" + g.Count());
            string desc = "右键「激活」拆包。每包调味料可分五次使用。\n" + string.Join("、", list);
            directory.Add(id, () => MakePantryPack(id, name, price, desc, slogan, stock));
        }

        Pack(DrinkBasic, "基础饮料包", 65, "内有真正的水果。请先向客人展示，再兑水。");
        Pack(DrinkPlus, "进阶饮料包", 98, "苹果负责让客人看见，苹果糖精负责让客人尝见。");
        Pack(DrinkFine, "精品饮料包", 53, "三种水果风味。省去了运输途中容易腐烂的部分，也就是水果。");
        Pack(DrinkTeaPack, "茶饮奶茶补给箱", 58, "绿茶红茶各两包，配乳粉珍珠与糖浆。宇宙热饮从此不缺原料。");
    }
}

#if COOKING_WALL
internal static partial class WallPreview
{
    static partial void AddBaristaPacks(List<string> stock, int tier)
    {
        void Add(string id) { if (CookingGameplay.CanStockPack(id)) stock.Add(id); }
        Add(CookingGameplay.DrinkBasic);
        Add(CookingGameplay.DrinkTeaPack);
        if (tier >= 2) Add(CookingGameplay.DrinkPlus);
        if (tier >= 3) Add(CookingGameplay.DrinkFine);
    }
}
#endif
