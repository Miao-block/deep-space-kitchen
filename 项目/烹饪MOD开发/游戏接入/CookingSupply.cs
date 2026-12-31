using HarmonyLib;

namespace ProbablyStolenCooking.Integration;

[HarmonyPatch(typeof(StoreClientListSupplier), nameof(StoreClientListSupplier.AddScavFoodStock))]
internal static class CookingSupply
{
    private static readonly string[] PantryStock =
    {
        "cooking_starch_root", "cooking_sugar_pod", "cooking_hot_grain", "cooking_snack_bean", "cooking_meat_fungus",
        "cooking_meat_brick", "cooking_fat_paste", "cooking_blood_tofu", "cooking_fish_offal", "cooking_rat_offal",
        "cooking_acid_grass", "cooking_fermented_solids", "cooking_space_yogurt", "cooking_pectin_jam",
        CookingGameplay.SaltId, "cooking_vinegar", "cooking_pod_syrup", "cooking_bitter_powder",
        "cooking_hot_grain_powder", "cooking_umami_powder", "cooking_soy", "cooking_edible_disinfectant",
        CookingGameplay.BasicPantryPackId, CookingGameplay.FinePantryPackId,
        "cooking_space_paste", "cooking_synthetic_flour",
        "cooking_leaf_cabbage",
        "cooking_red_tomato",
        "cooking_tube_onion",
        "cooking_stone_fruit",
        "cooking_vat_fillet",
        "cooking_vat_egg",
        "cooking_bean_curd",
        "cooking_pickled_leaf",
        "cooking_rice_cake",
        "cooking_dry_noodle",
        "cooking_star_truffle",
        "cooking_scrap_crust",
        "cooking_sour_spice",
        "cooking_sweet_salt",
        "cooking_fish_sauce",
        "cooking_pepper_mix"
    };

    // Preserve the initial catalogue and one full rotation per block. Shift
    // later blocks by a golden-ratio step so a player who meets the household
    // seller every 3/5/15 days isn't permanently limited to a subset of tools.
    // Day alone determines the result; don't consume the game's random stream.
    internal static int FirstIndex(int count, int daily)
    {
        int day = Math.Max(0, StoreStation.GetDayCounter());
        int block = Math.Max(0, day - 1) / count;
        uint phase = unchecked((uint)block * 0x9e3779b9u);
        int shift = (int)(((ulong)phase * (uint)count) >> 32);
        return (day % count * daily + shift) % count;
    }

    private static void Postfix()
    {
        var store = PlayerStore.Instance;
        if (store == null)
            return;
        int first = FirstIndex(PantryStock.Length, 3);
        for (int index = 0; index < 3; index++)
            store.AddDirectSellingItemToTable(PantryStock[(first + index) % PantryStock.Length], false, false, false, 0);
        store.AddDirectSellingItemToTable(CookingGameplay.PlateId, false, false, false, 0);
    }
}

[HarmonyPatch(typeof(StoreClientListSupplier), nameof(StoreClientListSupplier.AddScavHouseholdStock))]
internal static class CookingEquipmentSupply
{
    private static readonly string[] Gear =
    {
#if COOKING_WALL
        "cooking_table_jar", "cooking_spout_jar", "cooking_wide_jar", "cooking_shaker_jar",
#else
        CookingGameplay.StoveId,
#endif
        CookingGameplay.WokId, CookingGameplay.SpatulaId, CookingGameplay.KnifeId,
        CookingGameplay.BoardId, CookingGameplay.PackagerId, CookingGameplay.FryingPanId, CookingGameplay.StewPotId,
        CookingGameplay.BoilingPotId, CookingGameplay.LidId, CookingGameplay.LadleId, CookingGameplay.BowlId
    };

    private static void Postfix()
    {
        var store = PlayerStore.Instance;
        if (store == null)
            return;
        int index = CookingSupply.FirstIndex(Gear.Length, 1);
        store.AddDirectSellingItemToTable(Gear[index], false, false, false, 0);
    }
}
