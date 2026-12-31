#if COOKING_WALL

using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static bool HasKitchenFridge => wall.Has(Fixture.Fridge) && fridge != null;

    // Location and power are separate. A product chilled last night can still
    // be collected on a day with a power outage.
    private static bool ColdStorage(GameInventory? grid) =>
        (HasKitchenFridge && ReferenceEquals(grid,fridge!.Grid)) || ColdShelf(grid);

    internal static bool Refrigerated(GameItem item) =>
        CurrentKitchen && item != null &&
        ((HasKitchenFridge && ReferenceEquals(item.parentInventory,fridge!.Grid)) ||
         (ColdShelf(item.parentInventory) && ReadKitchenPower().Powered));

    // Storage, access rules and save state are independent of the room art.
    static partial void CheckFridgeClick(ref bool blocked);
    static partial void ShowFridgeLining();

    private static void ToggleFridge()
    {
        bool blocked=false;
        CheckFridgeClick(ref blocked);
        if (blocked || fridge==null) return;
        if (fridge.Window.IsVisible())
        {
            fridge.Window.Hide();
            return;
        }
        ShowGrid(fridge,RoomGeometry.FridgeGrid);
        ShowFridgeLining();
    }
}
#endif
