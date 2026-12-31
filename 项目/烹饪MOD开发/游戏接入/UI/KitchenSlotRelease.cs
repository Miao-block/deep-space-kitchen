using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    // Drag() remembers the preceding frame. Sample the first visible node at
    // release just as the native game does, but do not see through a covering
    // Image. Only the carried item and its drag previews may be skipped.
    internal static void ReadReleaseTarget(GameItemElement held,out GameInventory? grid,out GameItem? target)
    {
        var front=FrontObjectAt(held,KitchenInput.Position);
        var node=front==null ? null : front.GetComponent<TreeNodeRender>();
        target=node?.FindParentElement() as GameItem;
        grid=target==null ? node?.FindParentElement<GameInventory>() : null;
    }
}

// Correct the two native hover references, never insert an item here. This
// preserves EndDrag's stack split, cell checks and normal removal permissions.
internal static class KitchenSlotRelease
{
    private const string Prefix=ModEntry.Id+".";

    private static bool MachineGrid(GameInventory? grid) =>
        grid?.identifier?.StartsWith(Prefix,StringComparison.Ordinal)==true &&
        !grid.identifier.StartsWith(Prefix+"kitchen.",StringComparison.Ordinal);

    internal static bool Ours(GameInventory? grid,GameItem? target) =>
        MachineGrid(grid) || MachineGrid(target?.parentInventory) ||
        (target?.identifier?.StartsWith("cooking_",StringComparison.Ordinal)==true &&
         DirectoryMaster.GetFactory<GameItem>(target.identifier)?.Method.DeclaringType?.Assembly==typeof(ModEntry).Assembly);

    internal static void Refresh(GameItemElement held,ref GameInventory? grid,ref GameItem? target)
    {
        CookingUi.ReadReleaseTarget(held,out var visibleGrid,out var visibleItem);
        if(!Ours(grid,target) && !Ours(visibleGrid,visibleItem))return;
        grid=null;
        target=null;
        if(ReferenceEquals(visibleItem,held) || !KitchenDropTargets.CanTake(held) ||
            visibleItem is GameItemElement next && next.IsDestroyed() ||
            visibleGrid!=null && visibleGrid.IsInsertLocked())return;
        grid=visibleGrid;
        target=visibleItem;
    }

    // EndGroupDrag raycasts again and skips non-TreeNode images. Cancel the
    // underlying machine drop if the topmost surface is no longer its slot.
    internal static bool Concealed(GameItemElement first,GameInventory? grid,GameItem? target)
    {
        if(!Ours(grid,target))return false;
        CookingUi.ReadReleaseTarget(first,out var visibleGrid,out var visibleItem);
        return target!=null ? !ReferenceEquals(target,visibleItem) :
            !ReferenceEquals(grid,visibleGrid) || grid?.IsInsertLocked()==true;
    }
}
