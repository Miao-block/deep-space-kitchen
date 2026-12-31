namespace ProbablyStolenCooking.Core;

public static class PulpAppearance
{
    public const string Generic="cooking_pulp";
    private static bool Has(DrinkInput part,params string[] tags) =>
        tags.Any(tag=>part.Tags?.GetValueOrDefault(tag)>0 || part.Material?.SolidTags?.GetValueOrDefault(tag)>0);

    public static string MinceName(DrinkInput part,bool junk)
    {
        if (junk) return Has(part,"工业","金属","塑料","线缆") ? "工业碎料" : "杂物碎料";
        bool meat=Has(part,"肉","内脏","鱼肉","鱼","血制品","碎肉","人肉","动物肉","水产","拟肉");
        bool leaf=Has(part,"蔬菜","叶菜","豆类","菌类","草本","块茎","葱","淀粉根");
        bool fruit=Has(part,"水果","营养果","苹果","浆果","果制品","荚果");
        if (meat && (leaf || fruit)) return "混合馅料";
        if (meat) return "肉馅";
        if (fruit && !leaf) return "果泥";
        return leaf ? "菜馅" : "食材糊";
    }

    public static string Sprite(DrinkInput? part)
    {
        if (part==null || part.Amount<=0 || part.Tags==null || part.Material==null) return Generic;
        if (Has(part,"异物","工业","金属","塑料","线缆")) return "cooking_pulp_scrap";
        if (part.Kind=="powder" && (Has(part,"咖啡豆") || part.Material.SourceAmounts?.GetValueOrDefault("咖啡豆")>0 ||
            part.Material.SourceAmounts?.GetValueOrDefault("coffee_bean")>0)) return "cooking_pulp_coffee";
        if (part.Kind=="residue") return "cooking_pulp_residue";
        if (part.Kind!="mince") return Generic;
        return MinceName(part,false) switch
        {
            "混合馅料" => "cooking_pulp_mixed",
            "肉馅" => "cooking_pulp_meat",
            "菜馅" => "cooking_pulp_leaf",
            "果泥" => "cooking_pulp_fruit",
            _ => Generic
        };
    }
}
