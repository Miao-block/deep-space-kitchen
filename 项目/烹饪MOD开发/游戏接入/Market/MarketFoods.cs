namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string MarsPotatoId = "cooking_mars_potato";
    internal const string AnimalButterId = "cooking_animal_butter";
    internal const string AlienCargoId = "cooking_alien_cargo";
    internal const string EarthWineId = "cooking_earth_wine";

    // Imported reserve. The native bottle owns the drink, pour, drain and
    // ageing behaviour. Finished wine stores its 750 mL in wine state 2,
    // not in a second, independently extractable vessel of water.
    private static GameItem MakeImportedWine()
    {
        var item = DirectoryMaster.Item("wine_bottle", true);
        item.ModifyTag(WineHelper.WINE_CONTAINER_STATE, t => t.Enable().SetInt(1), false);
        item.ModifyTag(WineHelper.WINE_SCORE_INT, t => t.Enable().SetInt(5), false);
        WineHelper.DrainBottle(item);
        item.DisableTag("LIQUID_CONTAINER_TAG", false);
        ContainerHelper.RemoveContainerTooltipTag(item);
        item.RemoveGameItemType("HOUSEHOLD_GOOD");
        item.CloseContentWindow(true);
        item.SetContentWindow(null);
        WineHelper.FinishFermentation(item);
        item.identifier = EarthWineId;
        // Quality is applied by the native wine feature. Keep its markup and
        // the merchant's invoice out of the bottle's base appraisal.
        item.SetName("地球葡萄酒").SetValue(250);
        item.shortDescription = "地球产区装瓶的珍藏葡萄酒。玻璃瓶装，750 mL，酒精含量 20%。";
        return item;
    }

    internal static bool IsImportedWine(GameItem? item) =>
        item?.identifier == EarthWineId && WineHelper.IsFinishedWine(item) &&
        WineHelper.GetWineQualityTier(item) > 0 && !item.IsTag("WINE_COUNTERFEIT_TAG") &&
        item.IsGameItemType("ALCOHOL") && item.ReadTagInt("ALCOHOL_VALUE") > 0;

    internal static void ReleaseImportedBottle(GameItem item)
    {
        if (item.identifier != EarthWineId) return;
        // Empty bottles and any subsequent home brews must reload from the
        // ordinary wine factory, never from the sealed imported bottle.
        item.identifier = "wine_bottle";
        item.unitBaseValue = item.unitValue;
#if COOKING_WALL
        WallPreview.ClearMarketReceipt(item);
#endif
    }
}
