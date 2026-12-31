using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static bool IsSoldMeal(GameItem item) =>
        item.parentInventory!=null&&ReferenceEquals(item.parentInventory,EmporiumEntry.Instance?.soldElement);

    // Every read produces a detached copy. Machines may simulate before spending
    // power or consuming the item. Only a pot can carry nested physical objects.
    private static FinishedPortion? ReadProcessableMeal(GameItem item, bool solid = true, bool keepObjects = false)
    {
        if (IsSoldMeal(item))return null;
        if (!IsFinishedFood(item) || ReadServing(item) is not { IsConsumed:false, IsEmpty:false } meal ||
            (solid && meal.SolidAmount <= 0) || (!keepObjects && meal.LooseItems.Count != 0) ||
            !ServingOriginalsMatch(item, meal)) return null;
        return meal;
    }

    // Destination checks ownership and acceptable raw item types. Special items
    // must never silently become a new raw ingredient on a bad snapshot.
    private static IngredientPortion? TryLoadFood(Pan pan, GameItem item)
    {
        if (IsFinishedFood(item))
            return ReadProcessableMeal(item) is { } meal ? pan.AddFinishedPortion(meal) : null;
        if (item.IsTag(RecoveredTag))
        {
            int id = ReturnIngredient(pan, item);
            return id == 0 ? null : pan.Ingredients.FirstOrDefault(piece => (int)piece.Slot + 1 == id);
        }
#if COOKING_WALL
        if (item.identifier == DoughPieceKey)
            return FreshForKitchen(item) && ReadDough(item) is { } dough ? pan.AddDough(dough) : null;
#endif
        return AddRawIngredient(pan, item);
    }

    // Reserve a real return slot before committing. No space means no charge.
    private static bool TryReturnPlate(GameItem? owner, GameInventory? preferred, out GameItem? plate)
    {
        plate = ModHelper.SpawnItem(PlateId);
        if (plate == null) return false;
        ModHelper.SetItemOwnerShip(plate, true);
        var shop = EmporiumEntry.Instance;
        if ((preferred != null && !ReferenceEquals(preferred, shop?.frontInvinvElement) && MoveItem(plate, preferred))
#if COOKING_WALL
            || (owner != null && WallPreview.TryPlaceOnBench(owner, plate))
#endif
            || (shop?.invElement != null && MoveItem(plate, shop.invElement))
            || (shop?.backInvinvElement != null && MoveItem(plate, shop.backInvinvElement))) return true;
        UndoReturnedPlate(plate);
        plate = null;
        return false;
    }

    private static void UndoReturnedPlate(GameItem? plate)
    {
        if (plate == null) return;
        if (plate.parentInventory != null && !plate.parentInventory.Expel(plate))
            throw new InvalidOperationException("Cannot undo staged plate return.");
        plate.Destroy();
    }
}
