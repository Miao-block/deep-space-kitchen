#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string FishJelly = "fish-jelly";

    [Flags]
    private enum ColdStock { None = 0, Fish = 1, Pudding = 2 }

    private static ColdStock AvailableColdStock(int careerTier, int certTier)
    {
        if (careerTier < 2 || certTier < 2) return ColdStock.None;
        ColdStock found = ColdStock.None;
        foreach (var item in WallPreview.OvernightStockItems().Distinct())
        {
            if (!item.IsTag(OvernightKindTag) || !GeneralHelper.IsItemEffectivelyOwned(item) ||
                ItemPinHelper.IsPinned(item)) continue;
            string? recipe = OvernightProduct(item) ?? WallPreview.OvernightAvailable(item);
            if (recipe == FishJelly && TryReadSoup(item,out var bowl) && bowl.CanSet && bowl.VolumeUl >= 150000)
                found |= ColdStock.Fish;
            if (recipe == ColdRecipe.Pudding && item.identifier == PlatedFoodId &&
                ReadProcessableMeal(item) is { } dish && ColdRecipe.Recipe(dish) == ColdRecipe.Pudding)
                found |= ColdStock.Pudding;
            if (found == (ColdStock.Pudding | ColdStock.Fish)) break;
        }
        return found;
    }

    static partial void RegisterOvernight(ref OvernightMatch? match) =>
        match = (bowl,dish) => bowl == null ? ColdRecipe.Recipe(dish) : bowl.CanSet ? FishJelly : null;

    // The sealed portion and day remain the original ones. Only change the
    // detached copy used for serving, tasting or further processing.
    private static void PresentOvernightPlate(FinishedPortionState state, string? recipe)
    {
        if (recipe is ColdRecipe.Pudding or ColdRecipe.Root && state.DessertCut==null)
        {
            state.TemperatureCelsius = FridgeCelsius;
            state.PlateCelsius = FridgeCelsius;
        }
        if (recipe == ColdRecipe.Pudding) state.Name = state.DessertCut?.Label??"夜班布丁";
        if (recipe == ColdRecipe.Root)
        {
            state.Name = "隔夜酸根";
            ColdRecipe.AddAcidity(state);
        }
    }

    static partial void RefreshOvernightProduct(GameItem item, string recipe)
    {
        if (recipe == FishJelly)
        {
            // Only a confirmed overnight withdrawal chills the native liquid.
            item.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG,
                tag => tag.Enable().SetDouble(FridgeCelsius), false);
            RefreshBowl(item);
        }
        else if (ReadServing(item) is { } dish)
        {
            item.SetName("盘装" + dish.Name);
            item.shortDescription = ServingPlan.ProductNotes(dish,
                CookedFoodLaw.EvaluatePrototype(dish) == CookedFoodLegalStatus.MildViolation);
            ApplyServingIcon(item,false,dish);
        }
    }
}
#endif
