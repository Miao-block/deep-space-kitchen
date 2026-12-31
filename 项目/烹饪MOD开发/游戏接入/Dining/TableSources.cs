#if COOKING_DINER && COOKING_WALL
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    static partial void AddDiningStorage(List<GameGridInventory> grids);
    static partial void FindDinnerShelf(GameGridInventory grid,ref string label);

    internal static string DinnerGridName(GameGridInventory grid)
    {
        if(ReferenceEquals(grid,EmporiumEntry.Instance?.backInvinvElement))return "柜台";
        if(ReferenceEquals(grid,EmporiumEntry.Instance?.invElement))return "背包";
        if(ReferenceEquals(grid,pass?.Grid))return "传菜口";
        if(ReferenceEquals(grid,bench?.Grid))return "备菜台";
        if(ReferenceEquals(grid,rack?.Grid))return "置物架";
        if(ReferenceEquals(grid,fridge?.Grid))return "冰箱";
        string label="食品仓";
        FindDinnerShelf(grid,ref label);
        return label;
    }

    // Only the live kitchen of this store. No merchant, evidence, rubbish,
    // locked equipment, unclaimed parcel or another save's inventory.
    internal static void AddDinnerGrids(PlayerStore store,List<GameGridInventory> grids)
    {
        if(!ready||failed||awaitingInventory||!ReferenceEquals(owner,store))return;
        if(pass!=null)grids.Add(pass.Grid);
        if(bench!=null)grids.Add(bench.Grid);
        if(rack!=null&&wall.Has(Fixture.Shelf))grids.Add(rack.Grid);
        if(fridge!=null&&wall.Has(Fixture.Fridge))grids.Add(fridge.Grid);
        AddDiningStorage(grids);
    }
}

internal static partial class CookingGameplay
{
    // Extended selection is opt-in for confirmed bookings. Casual service
    // remains a direct sale from the displayed counter alone.
    internal static List<GameGridInventory> DinnerSources(DinnerTable table)
    {
        var grids=new List<GameGridInventory>();
        if(!Here(table)||table.Closed||EmporiumEntry.Instance is not { } shop)return grids;
        if(shop.backInvinvElement!=null)grids.Add(shop.backInvinvElement);
        if(table.ReservationCurrent!=null)
        {
            if(shop.invElement!=null)grids.Add(shop.invElement);
            WallPreview.AddDinnerGrids(PlayerStore.Instance,grids);
        }
        return grids;
    }

    // Attach only to a dedicated kitchen visitor. The booking owner checks its
    // live record again on each quote and commits the exact receipt once. A
    // false return must leave the booking unchanged, as money then rolls back.
    private static bool AttachReservation(StoreClient buyer,Meal meal,CounterVisit visit,
        PlayerStore store,TableGuest guest,Func<bool> current,Func<TableQuote,int,bool> settle)
    {
        if(!ReferenceEquals(store,PlayerStore.Instance)||!ReferenceEquals(visit,VisitFor(buyer))||
            !CurrentMeal(visit,store)||visit.Seat<0||visit.Greeted||visit.Departed||visit.Paid.Count>0||
            visit.Table!=null||visit.Story!=null||visit.Lottery!=null||visit.Supper!=null||
            visit.Plain!=null||visit.Bulk!=null||visit.Retirement!=null||visit.Courses!=null||
            !Worker(buyer)||buyer.identifier!=BookingVisitorId(meal.Id,guest.Purpose==MealPurpose.Destination)||!buyer.useClientBudget||
            (guest.Kind!=OrderKind.Reservation&&guest.Purpose!=MealPurpose.Destination)||guest.Wallet<=0||!current())return false;
        visit.Table=new DinnerTable(guest,meal,buyer,store.runID) { ReservationCurrent=current, SettleBooking=settle };
        buyer.OverrideBudget(guest.Wallet);
        AllowDinnerItems(buyer);
        return true;
    }
}
#endif
