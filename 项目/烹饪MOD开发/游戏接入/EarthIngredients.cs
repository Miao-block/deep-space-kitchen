using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static class EarthIngredients
{
    internal static string? Variety(string identifier) => identifier switch
    {
        "cooking_earth_egg" => "地球鸡蛋",
        "cooking_earth_steak" => "地球牛排",
        "cooking_earth_potato" => "地球土豆",
        "cooking_earth_apple" => "Earth™苹果",
        "cooking_earth_chicken" => "地球鸡",
        "cooking_earth_cola" => "Earth™ 可乐",
        CookingGameplay.EarthWineId => "地球葡萄酒",
        _ => null
    };

    internal static decimal Amount(FinishedPortion dish, string identifier) =>
        Variety(identifier) == null ? 0m : dish.IngredientAmountsById.GetValueOrDefault(identifier);
}
