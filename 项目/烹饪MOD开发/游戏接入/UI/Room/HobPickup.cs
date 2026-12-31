#if COOKING_WALL
using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // Use the real item and the game's existing drag state. A transparent part
    // of a pot sprite otherwise resolves to the slot (or nothing at all).
    [HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventPress")]
    private static class GrabHob
    {
        private static void Postfix(ItemMouseDragHandler __instance,ISet<KeyCode> __0,
            ref GameItemElement? ___currentItem,KeyCode ___lastMouseClickedKey)
        {
            if (!ready || !InKitchen || movingParts.Count!=0 || __instance.IsDraggingItem ||
                ___lastMouseClickedKey!=KeyCode.Mouse0 || !__0.Contains(KeyCode.Mouse0) ||
                EventSystemUnavailable() || !ReferenceEquals(owner,PlayerStore.Instance)) return;
            var hit=RoomDrop.Resolve(KitchenInput.Position,null);
            if (hit is not { Target:Target.Pan } pos || Wok(pos.Index) is not GameItemElement pot ||
                !GeneralHelper.IsItemEffectivelyOwned(pot) || !pot.MayRemove() || pot.MaxNumRemove()<1) return;
            // Native RaycastElement skips plain Image receivers and can return
            // a deeper inventory item even when this hob is the topmost hit.
            ___currentItem=pot;
            Debug.Log($"[KitchenDrag] pickup stove={pos.Index+1} item={___currentItem.identifier}");
        }
    }

    // The vanilla grid tests the centre of a lagging ghost on EndDrag. Sample
    // the actual pointer and preserve the requested orientation before Cancel.
    private static Action? TakeFromHob(GameItemElement item,bool dragging)
    {
        int n=ReferenceEquals(Wok(0),item) ? 0 : ReferenceEquals(Wok(1),item) ? 1 : -1;
        if (n<0 || Stove(n) is not { } stove) return null;
        Vector2 point=KitchenInput.Position;
        foreach (var hit in Hits)
        {
            var t=hit.gameObject.transform;
            if (KitchenRelease.Preview(t,item)) continue;
            var node=hit.gameObject.GetComponent<TreeNodeRender>();
            // A vessel, item or open container keeps its native targeting logic.
            if (node==null || node.FindParentElement() is GameItem) return null;
            var grid=node.FindParentElement<GameGridInventory>();
            if (grid==null || !(ReferenceEquals(grid,bench?.Grid) || ReferenceEquals(grid,rack?.Grid) ||
                ReferenceEquals(grid,pass?.Grid) || ReferenceEquals(grid,EmporiumEntry.Instance.invElement)))
                return null;
            var origin=item.parentInventory;
            var shape=new GridShapeBuilder(dragging ? item.tempShape : item.modifiedShape);
            return () =>
            {
                if (!ready || !InKitchen || !ReferenceEquals(owner,PlayerStore.Instance) || movingParts.Count!=0 ||
                    !ReferenceEquals(origin,item.parentInventory) || !ReferenceEquals(Wok(n),item) ||
                    !GeneralHelper.IsItemEffectivelyOwned(item) || !item.MayRemove() || item.MaxNumRemove()<1 ||
                    grid.rectTransform==null || !grid.rectTransform.gameObject.activeInHierarchy ||
                    grid.IsInsertLocked() || !GeneralHelper.MayPlayerInsertInto(grid)) return;
                bool moved=CookingGameplay.UnmountAt(stove,item,grid,point,shape);
                Debug.Log($"[KitchenDrag] take stove={n+1} item={item.identifier} grid={grid.identifier} success={moved}");
                if (!moved) ReportAt(n,"请在目标区域给锅腾出足够的空格");
                nextRead=0;
            };
        }
        return null;
    }
}

internal static partial class CookingGameplay
{
    // Expel -> RemoveRenderingParent -> ResetParent moves the handler to
    // tempRoot with worldPositionStays=true. UncheckedAccept then reparents
    // it with false. Without this correction the hob zoom and offset escape
    // into every destination, including native inventory and rollback paths.
    // GameItemElement.rectTransform is the *middle* child. Its grid location
    // and rotation belong to the game, and must not be reset here.
    private static void PreserveHobRenderTransform(GameSlotInventory slot)
    {
        RectTransform? saved = null;
        Vector2 min = default, max = default, pivot = default;
        Vector3 scale = default, angles = default, position = default;
        slot.onSlotRemoveItemFunc += (item, _, _) =>
        {
            saved = (item as GameItemElement)?.handler?.rectTransform;
            if (saved == null) return;
            min = saved.anchorMin;
            max = saved.anchorMax;
            pivot = saved.pivot;
            scale = saved.localScale;
            angles = saved.localEulerAngles;
            position = saved.anchoredPosition3D;
        };
        slot.onSlotRemoveItemEndFunc += (item, _, _) =>
        {
            var t = saved;
            saved = null;
            if (t == null || item is not GameItemElement element ||
                !ReferenceEquals(t,element.handler?.rectTransform)) return;
            var inheritedScale = t.localScale;
            var inheritedOffset = t.anchoredPosition3D;
            t.anchorMin = min;
            t.anchorMax = max;
            t.pivot = pivot;
            t.localEulerAngles = angles;
            t.localScale = scale;
            t.anchoredPosition3D = position;
            Debug.Log($"[KitchenDrag] detach item={item.identifier} scale={inheritedScale}->{scale} offset={inheritedOffset}->{position}");
        };
    }

    internal static bool UnmountAt(GameItem stove,GameItem pot,GameGridInventory grid,Vector2 pointer,GridShape shape)
    {
        if (!stoves.TryGetValue(stove,out var slot) || !ReferenceEquals(slot.childItem,pot) ||
            pot.unitCount!=1 || !TryGetPan(pot,out var pan)) return false;
        var heat=pan.Heat;
        var oldShape=pot.modifiedShape;
        var placement=grid.TryInventorySlot(pot,1,pointer,shape,pot.modifiedState);
        if (placement==null || !placement.IsValid() || placement.targetItem!=null ||
            !ReferenceEquals(placement.item,pot) || !ReferenceEquals(placement.inventory,grid))
            placement=grid.TryFindOneValidInventorySlot(pot);
        if (placement==null || !placement.IsValid() || placement.targetItem!=null ||
            !ReferenceEquals(placement.item,pot) || !ReferenceEquals(placement.inventory,grid)) return false;
        if (!slot.Expel(pot)) return false;
        try
        {
            if (placement.AcceptUnchecked()<=0 || !ReferenceEquals(pot.parentInventory,grid)) return false;
            // Cancel ended the drag while the pot still belonged to a stove.
            // As in vanilla EndDrag, validate again AFTER the final placement.
            pot.Validate();
            if (pot is GameItemElement element && element.handler?.rectTransform is { } t)
                Debug.Log($"[KitchenDrag] placed item={pot.identifier} grid={grid.identifier} " +
                    $"cell={pot.modifiedShape.minX},{pot.modifiedShape.minY} active={t.gameObject.activeInHierarchy} " +
                    $"inGrid={t.IsChildOf(grid.rectTransform)} scale={t.localScale} offset={t.anchoredPosition3D} " +
                    $"sprite={element.rectTransform.position} gridOrigin={grid.rectTransform.position}");
            return true;
        }
        finally
        {
            if (pot.parentInventory==null)
            {
                pot.modifiedShape=oldShape;
                slot.UncheckedAccept(pot);
                SetHeat(pot,heat);
            }
        }
    }
}
#endif
