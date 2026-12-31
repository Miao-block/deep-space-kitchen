#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // Worktop only. A handoff grid and a container sitting on the bench do
    // not grant access, nor does an inventory left over from a previous day.
    internal static bool AtMortuaryBench(GameItem cargo) =>
        ReceivingInKitchen && ReferenceEquals(cargo.parentInventory, bench!.Grid) &&
        bench.Grid.childItems.Contains(cargo);
}

internal static partial class CookingGameplay
{
    private const int MortuaryCargoPrice = 138;

    private static GameItem MakeMortuaryCargo()
    {
        // A sealed, non-food parcel. It is not a character, a liquid container,
        // or a crate with a hidden child. The native factory rebinds on load.
        var cargo = MakeTool(MortuaryCargoId, "待加工货物·人类遗体",
            "放在厨房工作台上，右键选「激活」。另留 3×2 空位，得到一份人源生肉。\n托运单上「本人签收」那栏被划掉了。")
            .SetValue(MortuaryCargoPrice);
        bool busy = false;
        cargo.mayActivateSlotItemFunc = (_, _, _) => !busy && CanProcessCargo(cargo);
        cargo.canActivateSlotItemFunc = cargo.mayActivateSlotItemFunc;
        cargo.onActivateSlotItemFunc = (_, _, _) =>
        {
            if (busy || !CanProcessCargo(cargo)) return;
            busy = true;
            try { ProcessMortuaryCargo(cargo); }
            finally { busy = false; }
        };
        return cargo;
    }

    private static bool CanProcessCargo(GameItem cargo) =>
        cargo.identifier == MortuaryCargoId && cargo.unitCount == 1 &&
        WallPreview.AtMortuaryBench(cargo) && GeneralHelper.IsItemEffectivelyOwned(cargo) &&
        !ItemPinHelper.IsPinned(cargo);

    static partial void TraceCargo(GameItem cargo, GameItem meat);

    private static void ProcessMortuaryCargo(GameItem cargo)
    {
        // Reserve an independent footprint before consuming the parcel. The
        // native move path rejects stack merges, so rollback touches only the
        // newly spawned item and never consumes other meat on the bench.
        var origin = cargo.parentInventory;
        var meat = ModHelper.SpawnItem("raw_meat");
        if (meat == null || meat.parentInventory != null || ReferenceEquals(meat, cargo)) return;
        bool committed = false;
        try
        {
            if (meat.identifier != "raw_meat" || meat.unitCount != 1 ||
                !meat.IsTag(FoodItemHelper.MEAT_FOOD_TAG) || !string.IsNullOrEmpty(meat.ReadTagString("MEAT_TYPE_TAG")))
                return;
            ModHelper.SetItemOwnerShip(meat, true);
            meat.ModifyTag(MeatOrigin.CargoCut, tag => tag.Enable(), false);
            meat.SetName("生肉（人类来源）");
            if (origin == null || !CanProcessCargo(cargo) || !ReferenceEquals(origin, cargo.parentInventory) ||
                !MoveItem(meat, origin)) return;
            if (!CanProcessCargo(cargo) || !ReferenceEquals(origin, cargo.parentInventory) ||
                !ReferenceEquals(origin, meat.parentInventory) || !origin.Expel(cargo)) return;
            committed = true;
            cargo.Destroy();
            TraceCargo(cargo, meat);
            log?.Log("[CookingCargo] processed=cooking_human_corpse product=raw_meat count=1");
        }
        finally
        {
            if (!committed) DiscardOutputs(new() { meat });
        }
    }
}
#endif
