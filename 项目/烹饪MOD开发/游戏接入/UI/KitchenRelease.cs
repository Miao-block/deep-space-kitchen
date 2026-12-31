using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyStolenCooking.Integration;

// The game sends OnEventRelease before its final mouse-move update. EndDrag(true)
// still accepts lastItem and lastInventory unless OnEventReset cleared both.
// Cancel() performs that reset, including restoring the original drag renderer.
[HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventRelease")]
internal static class KitchenRelease
{
    internal static List<GameItemElement>? ActiveGroup;
    internal static bool Blocked=>KitchenInput.Covered || (!Application.isFocused && !KitchenInput.Overridden);
#if COOKING_WALL
    // Cancel resets the native hand before a deferred drop commits.
    internal static bool Committing {get;private set;}
#endif

    internal static bool Preview(Transform t,GameItemElement? held)
    {
        if (held!=null && (t.IsChildOf(held.rectTransform) ||
            held.fakeMiddle!=null && t.IsChildOf(held.fakeMiddle.rectTransform))) return true;
        if (ActiveGroup!=null)
        {
            for (int i=0;i<ActiveGroup.Count;i++)
            {
                var g=ActiveGroup[i];
                if (g!=null && !g.IsDestroyed() && (t.IsChildOf(g.rectTransform) ||
                    g.fakeMiddle!=null && t.IsChildOf(g.fakeMiddle.rectTransform))) return true;
            }
        }
        var renderer=RenderHandler.current;
        return renderer!=null && (renderer.overlayRoot!=null && t.IsChildOf(renderer.overlayRoot.rectTransform) ||
            renderer.tempRoot!=null && t.IsChildOf(renderer.tempRoot.rectTransform));
    }

    internal static bool BoardInput(GameSlotInventory slot) =>
        slot.identifier?.StartsWith(ModEntry.Id + ".board_in_", StringComparison.Ordinal) == true;

    [HarmonyPriority(Priority.First)]
    private static void Prefix(ItemMouseDragHandler __instance,ISet<KeyCode> __0,KeyCode ___lastMouseClickedKey,
        Vector3 ___lastMouseClickedPosition,float ___dragThreshold,ref GameInventory? ___lastInventory,
        ref GameItem? ___lastItem,out Action? __state)
    {
        __state=null;
#if COOKING_WALL
        Committing=___lastMouseClickedKey==KeyCode.Mouse0 && __0.Contains(KeyCode.Mouse0);
#endif
        if (___lastMouseClickedKey!=KeyCode.Mouse0 || !__0.Contains(KeyCode.Mouse0) ||
            EventSystem.current==null || __instance.GetCurrentItem() is not GameItemElement item ||
            item.parentInventory==null || item.rectTransform==null) return;
        bool dragging=__instance.IsDraggingItem;
        if(Blocked)
        {
            // Ignore only stale kitchen targets. Native shop transactions and
            // other mods keep their normal release paths.
            if(dragging && (___lastInventory?.identifier?.StartsWith(ModEntry.Id+".",StringComparison.Ordinal)==true ||
                KitchenSlotRelease.Ours(null,___lastItem)))
            {
                ___lastInventory=null;
                ___lastItem=null;
            }
            return;
        }
        if(dragging)KitchenSlotRelease.Refresh(item,ref ___lastInventory,ref ___lastItem);
        if (!dragging && (KitchenInput.Position-___lastMouseClickedPosition).magnitude<Math.Max(1,___dragThreshold))
        {
#if COOKING_WALL
            __state=CookingUi.FillingClick(item,___lastMouseClickedPosition);
#endif
            return;
        }
#if COOKING_WALL
        var plan=WallPreview.NotebookRelease(item)??CookingUi.PortionRelease(item)??CookingUi.PlateRelease(item);
        if (plan!=null) { ___lastInventory=null; ___lastItem=null; }
        else plan=CookingUi.WindowRelease(item) ??
            WallPreview.RoomRelease(item,dragging,ref ___lastInventory,ref ___lastItem);
#else
        var plan=CookingUi.WindowRelease(item);
#endif
        if (plan==null) return;
        if (dragging && !__instance.Cancel()) return;
        // On a very short gesture there is no ghost. Let the original release
        // clear its press state before committing, exactly as for a full drag.
        __state=plan;
        Debug.Log($"[KitchenDrag] release item={item.identifier} dragging={dragging} point={KitchenInput.Position}");
    }

    private static void Postfix(ItemMouseDragHandler __instance,ISet<KeyCode> __0,Action? __state)
    {
#if COOKING_WALL
        try
        {
            if (__state!=null && !__instance.IsDraggingItem && !Blocked) __state();
        }
        finally
        {
            bool finish=Committing || __0.Contains(KeyCode.Mouse0);
            Committing=false;
            if(finish)CookingGameplay.EndPour();
        }
#else
        if (__state!=null && !__instance.IsDraggingItem && !Blocked) __state();
#endif
    }
}

[HarmonyPatch(typeof(ItemMultiSelectHandler),"EndGroupDrag")]
internal static class KitchenGroupRelease
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(ItemMultiSelectHandler __instance,List<GameItemElement> ___selectedItems)
    {
        if (___selectedItems==null || ___selectedItems.Count==0 || EventSystem.current==null ||
            !__instance.IsGroupDragging) return true;
        var batch=new List<GameItemElement>(___selectedItems);
        GameItemElement? first=null;
        for (int i=0;i<batch.Count;i++)
        {
            var g=batch[i];
            if (g!=null && !g.IsDestroyed() && g.parentInventory!=null && g.rectTransform!=null)
            {
                first=g;
                break;
            }
        }
        if (first==null) return true;

        // EndGroupDrag calls Target on every removable item left in the batch.
        // A bottle, spice pack or ladle stays in the player's inventory after use.
        // On kitchen drops reset the ghosts, but never dispatch that second use.
        bool handled=true;
        KitchenRelease.ActiveGroup=batch;
        try
        {
            if(KitchenRelease.Blocked)
            {
                // Native group handling raycasts through bare Images. Avoid
                // it only for a concealed kitchen receiver.
                var receiver=RenderHandler.RaycastElement<GameItem>(KitchenInput.Position);
                var grid=RenderHandler.RaycastFindParentElement<GameInventory>(KitchenInput.Position);
                handled=KitchenSlotRelease.Ours(null,receiver) ||
                    grid?.identifier?.StartsWith(ModEntry.Id+".",StringComparison.Ordinal)==true;
                return !handled;
            }
#if COOKING_WALL
            if (WallPreview.RejectNotebookGroup(first)) return false;
#endif
            // Batch loading an input slot uses the board's shared six-portion limit.
            var inventory=RenderHandler.RaycastFindParentElement<GameInventory>(KitchenInput.Position);
            if (inventory is GameSlotInventory slot && KitchenRelease.BoardInput(slot) && CookingUi.VisibleBoardSlot(first,slot))
            {
                if(!slot.IsInsertLocked())CookingGameplay.TryLoadBoardGroup(slot,batch);
                return false;
            }

            // 1. Open wok window batch drop (plates or ingredients).
            if (CookingUi.WindowRelease(first)!=null)
            {
                bool plateStopped=false;
                foreach (var item in batch)
                {
                    if (!KitchenDropTargets.CanTake(item)) continue;
                    bool isPlate=item.identifier==CookingGameplay.PlateId;
                    if (isPlate && plateStopped) continue;
                    var action=CookingUi.WindowRelease(item);
                    if (action==null) continue;
                    action();
                    if (isPlate && !item.IsDestroyed()) plateStopped=true;
                }
                return false;
            }

#if COOKING_WALL
            // 2. Kitchen stove hob or kitchen waste bin batch drop.
            if (WallPreview.TryGroupRoomDrop(batch,first)) return false;
#endif

            // 3. Direct wok item in inventory/bench/pass under cursor (e.g. batch-plating).
            var target=RenderHandler.RaycastElement<GameItem>(KitchenInput.Position);
            if(target is GameItemElement member && batch.Contains(member))target=null;
            if(KitchenSlotRelease.Concealed(first,inventory,target))return false;
#if COOKING_WALL
            if (WallPreview.BlockedRackGroup(first,target,batch)) return false;
#endif
            if (target!=null && CookingGameplay.IsWok(target) &&
                !(target is GameItemElement te && batch.Contains(te)))
            {
#if COOKING_WALL
                if (WallPreview.BlockedPanGroup(first,target)) return false;
#endif
                bool plateStopped=false;
                foreach (var item in batch)
                {
                    if (!KitchenDropTargets.CanTake(item)) continue;
                    if (CookingGameplay.IsPlateSource(item))
                    {
                        if (plateStopped) continue;
                        if (!CookingGameplay.TryFinish(target,false,item,out _)) plateStopped=true;
                    }
                    else if (!ReferenceEquals(item,target))
                    {
                        CookingGameplay.TryDrop(target,item,false,lifted:CookingGameplay.IsWok(item));
                    }
                }
                return false;
            }
            handled=false;
            return true;
        }
        finally
        {
            KitchenRelease.ActiveGroup=null;
            if (handled) __instance.Cancel();
        }
    }
}
