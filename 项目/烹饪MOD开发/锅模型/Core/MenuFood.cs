namespace ProbablyStolenCooking.Core;

// Width of a menu substitution is decided by cooked evidence. Two dishes
// called "炒面" with different methods or flavours still do not match.
internal static class MenuFood
{
    private static readonly string[] Families=
        {"饺子","包子","面条","面食","馅饼","鱼卵","鱼","肉","乳制品","主食","蔬菜","水果","咖啡豆","茶"};
    private static readonly string[] Regions={"地球","Earth™","火星","进口","水培","合成","原生","地面种植"};

    internal static string Family(FinishedPortion food)
    {
        foreach(string category in Families)
            if(food.IsMainIngredient(category))return category;
        if(food.IsMainIngredient("肉类"))return "肉";
        if(food.IsMainIngredient("叶菜")||food.IsMainIngredient("茄果"))return "蔬菜";
        return "";
    }

    internal static string[] MainSources(FinishedPortion food)
    {
        decimal main=food.IsDrink?food.DrinkMainAmount:food.SolidAmount;
        if(main<=0)return Array.Empty<string>();
        return food.IngredientAmountsById.Where(s=>s.Value>=main/4)
            .Select(s=>s.Key).OrderBy(s=>s,StringComparer.Ordinal).ToArray();
    }
    internal static string[] Origins(FinishedPortion food)=>Regions.Where(food.IsMainIngredient).ToArray();
}
