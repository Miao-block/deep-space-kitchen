namespace ProbablyStolenCooking.Integration;

// Sprite numbers persist in saves. Keep legacy sizes separate from new bottle shapes.
internal static class BottleLook
{
    internal static readonly string[] JarIds = { "cooking_table_jar", "cooking_spout_jar", "cooking_wide_jar", "cooking_shaker_jar" };
    internal static readonly string[] Names = { "方肚调料瓶", "长嘴酱汁瓶", "宽口料罐", "打孔撒粉罐" };
    internal const int Max = 5;
    internal static int JarStyle(int style, int height) => height == 1 ? style : style switch
    {
        0 => 12, 1 => 11, 2 => 13, _ => 10
    };
    internal static int Band(long amount,long capacity) =>
        amount <= 0 || capacity <= 0 ? 0 : amount >= capacity ? Max : (int)decimal.Ceiling((decimal)amount*Max/capacity);
    internal static string Key(int style, string tone, int amount) =>
        $"cooking_jar_{style}_{(amount <= 0 ? "clear" : tone)}_{Math.Min(Max,Math.Max(0,amount))}";
    internal static string Spice(string? id) => id switch
    {
        "cooking_test_salt" or "cooking_sweet_salt" or "cooking_potassium_salt" => "salt",
        "cooking_sour_spice" or "cooking_hot_grain_powder" => "red",
        "cooking_pod_syrup" => "oil",
        "cooking_soy" or "cooking_fish_sauce" or "cooking_bitter_powder" => "dark",
        "cooking_umami_powder" => "milk",
        "cooking_radioactive_salt" or "cooking_volatile_salt" => "leaf",
        "cooking_vinegar" => "berry",
        "cooking_edible_disinfectant" => "clear",
        _ => "spice"
    };
    internal static int OilStyle(string id, int height) => height > 2 ? 4 + Style(id) : id switch
    {
        "cooking_kelp_oil" => 7,
        "cooking_fungus_oil" => 8,
        "cooking_synthetic_animal_oil" => 14,
        "cooking_native_animal_oil" => 15,
        "cooking_native_plant_oil" => 16,
        _ => 9
    };
    internal static int Style(string id) => id switch
    {
        "cooking_fungus_oil" or "cooking_native_plant_oil" => 1,
        "cooking_native_animal_oil" or "cooking_synthetic_animal_oil" => 2,
        _ => 0
    };
    internal static string LiquidTone(string id,string dominant) => dominant switch
    {
        "fat" => id == "cooking_kelp_oil" ? "leaf" : id == "cooking_fungus_oil" ? "spice" : "oil",
        "water" or "alcohol" => "clear",
        "starch" or "protein" => "milk",
        "plant_matter" => "leaf",
        "coffee_mush" => "dark",
        "sugar" => "oil",
        "dream_cap_extract" or "dream_cap_mush" => "berry",
        _ => "waste"
    };
}
