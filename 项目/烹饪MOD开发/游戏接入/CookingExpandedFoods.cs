using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static Dictionary<string, PantryFood> WithExpandedFoods(Dictionary<string, PantryFood> foods)
    {
        // Trial prices and calories per unit. Unknown rot calories yield no credit.
        foods.Add("cooking_memory_jelly", new("记忆果冻", 65, 120, new[] { "甜品", "凝胶", "记忆", "奢侈品" }, "甜味"));
        foods.Add("cooking_crystal_honey_ant", new("晶体蜜蚁", 58, 75, new[] { "昆虫", "晶体", "奢侈品" }, "甜味"));
        foods.Add("cooking_earth_apple", new("Earth™苹果", 80, 85, new[] { "苹果", "水果", "品牌", "奢侈品" }, "甜味"));
        foods.Add("cooking_space_paste", new("太空营养膏", 8, 210, new[] { "配给品", "糊状", "加工品" }));
        foods.Add("cooking_synthetic_flour", new("合成面粉", 5, 185, new[] { "粉末", "淀粉", "加工品" }));
        foods.Add("cooking_rotten_paste", new("腐败营养膏", 2, 110, new[] { "营养膏", "腐败", "配给品", "垃圾" }, "苦味"));
        foods.Add("cooking_spoiled_paste", new("变质营养膏", 3, 125, new[] { "营养膏", "变质", "垃圾" }, "酸味"));
        foods.Add("cooking_residue_paste", new("废渣营养膏", 4, 95, new[] { "营养膏", "生产废渣", "垃圾" }, "苦味"));
        foods.Add("cooking_hull_moss", new("船体苔藓", 2, 10, new[] { "苔藓", "船体附着物", "垃圾" }, "苦味"));
        foods.Add("cooking_gutter_fish_feed", new("地沟鱼饲料", 3, 55, new[] { "饲料", "混合物", "垃圾" }));
        foods.Add("cooking_spoiled_nutrifruit", new("变质营养果", 3, 75, new[] { "营养果", "变质", "垃圾" }, "酸味"));
        foods.Add("cooking_rot", new("一团腐烂物", 1, 0, new[] { "来源不明", "腐烂", "垃圾" }));
        foods.Add("cooking_dream_moss", new("苦梦苔藓", 24, 15, new[] { "苔藓", "梦系" }, "苦味"));
        foods.Add("cooking_dream_fruit", new("梦果", 42, 90, new[] { "水果", "梦系" }, "甜味"));
        foods.Add("cooking_fermented_dream_cap", new("发酵梦帽菇", 37, 65, new[] { "菌类", "发酵", "梦系" }, "鲜味"));
        foods.Add("cooking_stimulant_pepper", new("兴奋椒", 28, 20, new[] { "香辛料" }, "辣味"));
        foods.Add("cooking_leaf_cabbage", new("水培卷心菜", 10, 28, new[] { "水培", "蔬菜", "叶菜", "可取出" }));
        foods.Add("cooking_red_tomato", new("水培红茄", 14, 42, new[] { "水培", "蔬菜", "茄果", "可取出" }, "酸味"));
        foods.Add("cooking_tube_onion", new("管葱", 8, 22, new[] { "水培", "蔬菜", "葱", "香辛料", "可取出" }));
        foods.Add("cooking_stone_fruit", new("石头果", 18, 135, new[] { "水培", "水果", "石头果", "可取出" }, "甜味"));
        foods.Add("cooking_vat_fillet", new("合成鱼排", 24, 171, new[] { "合成蛋白", "鱼", "水产", "肉", "可取出" }, "鲜味"));
        foods.Add("cooking_vat_egg", new("合成蛋液", 15, 113, new[] { "合成蛋白", "蛋", "凝胶" }, "鲜味"));
        foods.Add("cooking_bean_curd", new("发酵豆腐", 16, 98, new[] { "发酵", "豆类", "植物蛋白", "易碎", "可取出" }, "鲜味"));
        foods.Add("cooking_pickled_leaf", new("酸菜", 11, 26, new[] { "发酵", "蔬菜", "叶菜" }, "酸味"));
        foods.Add("cooking_rice_cake", new("压缩米糕", 12, 188, new[] { "加工品", "主食", "谷物", "淀粉", "可取出" }));
        foods.Add("cooking_dry_noodle", new("脱水面", 10, 204, new[] { "加工品", "主食", "淀粉", "面条" }));
        foods.Add("cooking_star_truffle", new("星港松露", 79, 39, new[] { "奢侈品", "菌类", "可取出" }, "鲜味"));
        foods.Add("cooking_scrap_crust", new("配给饼渣", 3, 67, new[] { "垃圾", "淀粉", "配给品" }, "苦味"));
        foods.Add("cooking_taro", new("芋圆", 8, 60, new[] { "芋圆", "茶饮小料", "小料" }, "甜味"));
        foods.Add("cooking_popping", new("爆爆珠", 10, 37, new[] { "爆爆珠", "茶饮小料", "小料" }, "酸味"));
        foods.Add("cooking_coconut", new("椰果", 8, 29, new[] { "椰果", "茶饮小料", "小料" }, "甜味"));
        foods.Add("cooking_cucumber", new("水培黄瓜", 8, 15, new[] { "水培", "蔬菜", "可取出" }));
        foods.Add("cooking_purple_lettuce", new("紫叶莴苣", 11, 20, new[] { "水培", "蔬菜", "叶菜", "可取出" }));
        foods.Add("cooking_sour_pear", new("温室酸梨", 16, 50, new[] { "水果", "水培", "可取出" }, "酸味"));
        foods.Add("cooking_fish_frame", new("鱼骨架", 4, 10, new[] { "鱼骨", "边角料", "可取出" }, "鲜味"));
        foods.Add("cooking_malt_grain", new("发芽麦粒", 10, 100, new[] { "谷物", "主食", "可取出" }, "甜味"));
        foods.Add("cooking_earth_egg", new("地球鸡蛋", 75, 70, new[] { "蛋", "动物来源" }, "鲜味"));
        foods.Add("cooking_earth_steak", new("地球牛排", 175, 200, new[] { "牛肉", "肉", "动物肉", "动物来源", "可取出" }, "鲜味"));
        foods.Add("cooking_earth_potato", new("地球土豆", 60, 90, new[] { "块茎", "淀粉", "主食", "可取出" }));
        // Ingredient appraisal uses the same scale as other foods. An invoice is
        // a purchase cost, never a second ingredient or a resale-price override.
        foods.Add(MarsPotatoId, new("火星种植土豆", 30, 90, new[] { "火星", "块茎", "淀粉", "主食", "可取出" }));
        foods.Add(AnimalButterId, new("天然动物黄油", 44, 325, new[] { "黄油", "乳制品", "动物来源", "脂肪", "半固体" }, "奶味"));
        foods.Add(AlienCargoId, new("未登记异星原料", 70, 116, new[] { "未登记异星原料", "异星", "菌类", "可取出" }, "鲜味"));
        foods.Add("cooking_pickled_cucumber", new("酸黄瓜", 9, 15, new[] { "水培", "蔬菜", "腌制", "可取出" }, "酸味"));
        foods.Add("cooking_ration_ham", new("配给火腿", 12, 90, new[] { "肉", "加工品", "配给品" }, "咸味"));
        foods.Add("cooking_earth_chicken", new("地球鸡", 135, 150, new[] { "禽肉", "肉", "动物肉", "动物来源", "可取出" }, "鲜味"));
        foods.Add("cooking_milk_block", new("合成奶块", 7, 60, new[] { "乳制品", "加工品", "可取出" }, "奶味"));
        foods.Add("cooking_algae_sheet", new("烘干藻片", 5, 20, new[] { "藻类", "加工品", "可取出" }, "咸味"));
        foods.Add("cooking_toasted_grub", new("烘香粉虫", 6, 80, new[] { "昆虫", "加工品", "可取出" }, "鲜味"));
        foods.Add("cooking_yogurt_curd", new("酸乳凝块", 31, 195, new[] { "乳制品", "发酵", "植脂来源", "酸乳凝块", "可取出" }, "酸味"));
        foods["cooking_yogurt_curd"].Tastes!["奶味"] = 1;
        return foods;
    }

#if COOKING_PLAYTEST
    private static readonly string[] ExpandedKit =
    {
        "cooking_memory_jelly",
        "cooking_crystal_honey_ant",
        "cooking_earth_apple",
        "cooking_space_paste",
        "cooking_synthetic_flour",
        "cooking_rotten_paste",
        "cooking_spoiled_paste",
        "cooking_residue_paste",
        "cooking_hull_moss",
        "cooking_gutter_fish_feed",
        "cooking_spoiled_nutrifruit",
        "cooking_rot",
        "cooking_dream_moss",
        "cooking_dream_fruit",
        "cooking_fermented_dream_cap",
        "cooking_stimulant_pepper",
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
        "cooking_kelp_oil",
        "cooking_fungus_oil",
        "cooking_sour_spice",
        "cooking_sweet_salt",
        "cooking_fish_sauce",
        "cooking_pepper_mix",
#if COOKING_WALL
        "cooking_table_jar", "cooking_spout_jar", "cooking_wide_jar", "cooking_shaker_jar",
#endif
    };

    internal static void GiveExpandedKit()
    {
        var shop = EmporiumEntry.Instance;
        if (shop == null || shop.backInvinvElement == null || shop.invElement == null)
            return;
        int placed = 0;
        foreach (string id in ExpandedKit)
        {
            string key = "expanded_kit.v1." + id;
            if (ModHelper.GetModDataBool(ModEntry.Id, key, false))
                continue;
            var item = ModHelper.SpawnItem(id);
            if (item == null)
                continue;
            if (!TryPlaceKitItem(item))
                continue;
            ModHelper.SetModDataBool(ModEntry.Id, key, true);
            if (++placed == 6)
                break;
        }
#if COOKING_WALL
        WallPreview.KitResult(placed, ExpandedKit.Count(id =>
            !ModHelper.GetModDataBool(ModEntry.Id, "expanded_kit.v1." + id, false)));
#endif
        log?.Log($"[COOKING_EXPANDED_KIT] new={placed}");
    }
#endif
}

#if COOKING_PLAYTEST
[HarmonyPatch(typeof(EmporiumEntry), "Update")]
internal static class ExpandedKitHotkey
{
    private static void Postfix()
    {
        if (lastFrame==Time.frameCount) return;
        lastFrame=Time.frameCount;
        if (Input.GetKeyDown(KeyCode.F7) &&
            (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) &&
            (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
            CookingGameplay.GiveExpandedKit();
    }
    private static int lastFrame=-1;
}
#endif
