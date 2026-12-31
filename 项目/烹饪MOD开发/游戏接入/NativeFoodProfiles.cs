namespace ProbablyStolenCooking.Integration;

internal static class NativeFoodProfiles
{
    // Several original ingredients are logged under SEED / HOUSEHOLD_GOOD / ALCOHOL.
    // Exact identities only. Never infer edibility from an item's translated title or seed type.
    internal static bool CulinaryItem(GameItem item) => item.identifier is
        "coffee_bean" or "wine_yeast" or "wine_superyeast" or "wine_yeast_red" or "red_beer" or "nudka"
        or "dream_cap" or "nightmare_cap" or "meal_cap" or "fillerweed" or "wine_berry"
        or "potato" or "nutrifruit" or "industrial_fish_feed" or "gutterflow_pellet";

    // Use the actual instance for calories. Cultivar, fish fertilisation and
    // partial feeds share IDs. A fruit-juice label does not imply a fruit portion.
    internal static string[] Tags(GameItem item, bool meat) =>
        TagsForSource(item.identifier,meat,item.identifier=="dream_cap"&&item.IsGameItemType(TypeHelper.FOOD));

    // A stored ingredient ID retains its catalog tags even after packaging.
    internal static string[] TagsForSource(string id,bool meat=false,bool treatedCap=false) => id switch
    {
        "coffee_bean" => new[] { "咖啡豆", "可取出" },
        "wine_yeast" or "wine_superyeast" or "wine_yeast_red" => new[] { "酵母", "发酵" },
        "red_beer" or "nudka" => new[] { "酒类", "饮料" },
        "nightmare_cap" => new[] { "菌类", "梦魇帽菇", "有毒" },
        "processed_milk" => new[] { "加工品", "深加工", "饮料", "碳酸", "代乳", "成分存疑" },
        "processed_juice" => new[] { "加工品", "深加工", "饮料", "果汁饮料", "成分存疑" },
        "processed_meat" => new[] { "加工品", "深加工", "罐头", "肉", "合成蛋白", "成分存疑", "可取出" },
        "processed_cheese" => new[] { "加工品", "深加工", "合成奶酪", "成分存疑", "可取出" },
        "bottle_hot_sauce" => new[] { "加工品", "辣酱", "香辛料" },
        "soda_red" => new[] { "加工品", "饮料", "碳酸" },
        "energy_drink" => new[] { "加工品", "饮料", "能量饮料" },
        "galaxy_blend" => new[] { "加工品", "深加工", "营养果", "块茎", "糊状" },
        "cat_bar" => new[] { "加工品", "零食", "巧克力", "威化", "可取出" },
        "li_eat_snackbar" => new[] { "加工品", "深加工", "零食", "蛋白棒", "可取出" },
        "cup_noodle" => new[] { "加工品", "深加工", "面条", "主食", "淀粉", "人工肉味" },
        "beis_icecream" => new[] { "加工品", "深加工", "甜品", "乳制品", "人工香料" },
        "zerochew" => new[] { "加工品", "抑食剂" },
        "nutrifruit" => new[] { "营养果", "块茎", "可取出" },
        "potato" => new[] { "淀粉根", "块茎", "主食", "可取出" },
        "fillerweed" => new[] { "填料草", "草本", "蔬菜", "叶菜", "可取出" },
        "wine_berry" => new[] { "荧光莓", "水果", "水培", "可取出" },
        "tilapia_roe" or "gutter_tilapia_roe" or "graft_tilapia_roe" => new[] { "鱼卵", "水产" },
        "sturgeon_roe" => new[] { "鱼卵", "水产", "奢侈品" },
        "caviar" => new[] { "鱼卵", "水产", "鱼子酱", "加工品", "奢侈品" },
        "tiny_fish_fillet" or "small_fish_fillet" or "fish_fillet" => new[] { "鱼", "水产", "肉", "可取出" },
        "large_fish_fillet" or "small_eel_fillet" or "eel_fillet" => new[] { "鱼", "水产", "肉", "奢侈品", "可取出" },
        "fish_scrap" => new[] { "鱼", "鱼肉", "水产", "肉", "动物肉", "动物来源", "边角料" },
        "meal_cap" => new[] { "菌类", "食用帽菇", "已中和", "可取出" },
        "dream_cap" => treatedCap
            ? new[] { "菌类", "食用帽菇", "已中和", "可取出" }
            : new[] { "菌类", "梦帽菇", "梦系", "可取出" },
        "raw_meat" => new[] { "肉", "大块肉", "奢侈品", "可取出" },
        "small_raw_meat" => new[] { "肉", "可取出" },
        "morsel" or "small_morsel" => new[] { "肉", "碎肉" },
        "fat_meat" => new[] { "肉", "脂肪", "可取出" },
        "meat_scrap" => new[] { "肉", "内脏", "边角料", "动物肉", "动物来源" },
        "gutterflow_pellet" => new[] { "饲料", "污泥", "垃圾", "加工品" },
        "industrial_fish_feed" => new[] { "饲料", "加工品", "工业鱼饲料" },
        _ => meat ? new[] { "肉" } : new[] { "来源不明" }
    };

    internal static Dictionary<string, decimal>? Tastes(string id, bool meat) => id switch
    {
        "processed_milk" or "processed_juice" or "soda_red" or "energy_drink" or "wine_berry"
            or "cat_bar" or "li_eat_snackbar" or "beis_icecream" => new() { ["甜味"] = 1 },
        "processed_meat" or "processed_cheese" or "caviar" => new() { ["咸味"] = 1, ["鲜味"] = 1 },
        "bottle_hot_sauce" => new() { ["辣味"] = 2 },
        "cup_noodle" => new() { ["鲜味"] = 1, ["辣味"] = 1, ["咸味"] = 1 },
        "coffee_bean" => new() { ["苦味"] = 1, ["烘焙香"] = .8m },
        "wine_yeast" or "wine_superyeast" or "wine_yeast_red" => new() { ["酸味"] = .5m },
        "red_beer" or "nudka" => new() { ["酒味"] = 1 },
        "fillerweed" => new() { ["苦味"] = 0.5m },
        "gutterflow_pellet" or "industrial_fish_feed" => new() { ["苦味"] = 1 },
        _ => meat ? new() { ["鲜味"] = 1 } : null
    };
}
