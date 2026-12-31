#if COOKING_WALL
using HarmonyLib;
using System.Reflection;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static bool ShiftSource(GameItem item)
    {
        if (item?.parentInventory is not { } grid || grid.IsRemoveLocked() ||
            !GeneralHelper.IsItemEffectivelyOwned(item) || ItemPinHelper.IsPinned(item) || !item.MayRemove()) return false;
        if (item.identifier==SpatulaId) return true;
        if (item.unitCount!=1) return false;
#if !COOKING_DISABLE_STARTER
        if (item.identifier==LadleId) return true;
#endif
        return item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && !IsDrinkBottle(item) &&
            WaterHelper.GetCurrentCapacityUL(item)>0 && IsCookingLiquid(item);
    }

    internal static bool ShiftTarget(GameItem? wok,GameItem source)
    {
        if (wok==null || !TryGetPan(wok,out var pan) || pan.IsCovered || HasPendingServings(wok) ||
            !GeneralHelper.IsItemEffectivelyOwned(wok)) return false;
        return source.identifier switch
        {
            SpatulaId=>pan.IngredientCount>0 || pan.LiquidMicroliters>0,
            LadleId=>pan.CanReserveStarter && pan.LiquidMicroliters>0,
            _=>pan.LiquidMicroliters<pan.LiquidCapacityMicroliters
        };
    }
}

internal static partial class CookingUi
{
    internal static bool HasShiftTarget(GameItem source)
    {
        foreach(var view in OpenWindows)
            if(view is WokView && view.Window.IsVisible() && CookingGameplay.ShiftTarget(view.Item,source)) return true;
        return false;
    }
}

internal static partial class WallPreview
{
    private static bool EventSystemUnavailable() => UnityEngine.EventSystems.EventSystem.current==null;
    private static bool ShiftContextActive()
    {
        if (!ready || !InKitchen || !ReferenceEquals(owner,PlayerStore.Instance) || movingParts.Count!=0 ||
            owner?.playerLocation!=PlayerStore.PlayerLocation.IN_STORE ||
            EventSystemUnavailable() || !Application.isFocused || Time.timeScale<=0 ||
            KeyBindHelper.SuppressHotkeys || StoreUIManager.IsAnyTyping() || ItemPinHelper.BlocksClicks ||
            CameraOverlayBlocking() || GameOptionUIManager.Instance?.IsOpen==true) return false;
        var shop=StoreUIManager.Instance;
        var dialog=DialogUIManager.Instance;
        if (shop==null || shop.closeShutterConfirmationPanel?.activeInHierarchy==true ||
            shop.confirmPanelUIManager?.panel?.activeInHierarchy==true || shop.debugPanel?.activeInHierarchy==true ||
            shop.pcScreenObject?.activeInHierarchy==true || PhoneUIManager.Instance?.phonePanel?.activeInHierarchy==true ||
            (dialog!=null && (dialog.GetCurrentDialog()!=null || dialog.HasPausedConversation))) return false;
        return true;
    }

    private static bool ShiftSpatula(ISet<KeyCode> keys,out GameItem? source,bool releasing=false)
    {
        source=null;
        if ((!releasing && !(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) ||
            !ShiftContextActive()) return false;
        var drag=ItemMouseDragHandler.current;
        if (keys.Contains(KeyCode.Mouse0))
            source=RenderHandler.RaycastElement<GameItemElement>(KitchenInput.Position,null);
        else if (drag!=null && (drag.IsDraggingItem || KitchenInput.LeftKey))
            source=drag.GetCurrentItem();
        var item=source??ItemSelectHandler.current?.GetEquippedItem();
        if (item==null || !CookingGameplay.ShiftSource(item)) return false;
        for(int n=0;n<mounts.Length;n++)
            if (wall.CanHeat(n) && CookingGameplay.ShiftTarget(Wok(n),item)) return true;
        return CookingUi.HasShiftTarget(item);
    }

    private static KeyCode TransferKey(object handler) => KeyBindHelper.Get(
        handler is ItemQuickTransferAltHandler ? "quick_move_showcase" :
        handler is ItemQuickTransferAltHandler1 ? "quick_move_storage" : "quick_move_inventory");

    // Left Shift defaults to quick_move_showcase. Its ResetAfter cancels a drag,
    // and its OnEventUpdate blocks lower-priority handlers while Shift stays held.
    // Keep the pressed item until release so a click can still move it normally.
    [HarmonyPatch]
    private static class ReserveSpatulaShift
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ItemQuickTransferHandler),"OnEventPress");
            yield return AccessTools.Method(typeof(ItemQuickTransferAltHandler),"OnEventPress");
            yield return AccessTools.Method(typeof(ItemQuickTransferAltHandler1),"OnEventPress");
        }
        private static bool Prefix(object __instance,ISet<KeyCode> __0,ref bool ___isQuickTransfer,ref GameItem? ___currentItem)
        {
            var key=TransferKey(__instance);
            if (key is not (KeyCode.LeftShift or KeyCode.RightShift) || !Input.GetKey(key)) return true;
            if (!ShiftSpatula(__0,out var source))
            {
                // The previous drag finished while Shift was still held.
                if (__0.Contains(KeyCode.Mouse0) && ___currentItem!=null) ___isQuickTransfer=true;
                return true;
            }
            pendingShiftClick=source!=null && !Dragging ? key : KeyCode.None;
            ___isQuickTransfer=false;
            ___currentItem=source;
            return false;
        }
    }

    // The drag handler runs before quick move. By the time quick move sees a
    // release, EndDrag may already have moved the item or canceled the drag.
    private static KeyCode pendingShiftClick;

    [HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventUpdate")]
    private static class WatchKitchenClick
    {
        private static void Postfix(ItemMouseDragHandler __instance)=>CookingUi.SurveyPour(__instance);

        private static void Prefix(ItemMouseDragHandler __instance)
        {
            if (pendingShiftClick!=KeyCode.None && (__instance.IsDraggingItem || !ShiftContextActive()))
                pendingShiftClick=KeyCode.None;
        }
    }

    [HarmonyPatch]
    private static class ReleaseKitchenShift
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(ItemQuickTransferHandler),"OnEventRelease");
            yield return AccessTools.Method(typeof(ItemQuickTransferAltHandler),"OnEventRelease");
            yield return AccessTools.Method(typeof(ItemQuickTransferAltHandler1),"OnEventRelease");
        }
        private static bool Prefix(object __instance,ISet<KeyCode> __0,ref bool ___isQuickTransfer,ref GameItem? ___currentItem)
        {
            if (___isQuickTransfer || ___currentItem==null) return true;
            var key=TransferKey(__instance);
            if (key is not (KeyCode.LeftShift or KeyCode.RightShift)) return true;
            bool shiftUp=__0.Contains(key),held=Input.GetKey(key);
            if (!shiftUp && !held) return true;
            if (!__0.Contains(KeyCode.Mouse0))
            {
                if (shiftUp) { pendingShiftClick=KeyCode.None; ___currentItem=null; }
                return true;
            }
            var click=pendingShiftClick==key;
            pendingShiftClick=KeyCode.None;
            if (!click || Dragging ||
                !ShiftSpatula(__0,out var hit,true) || !ReferenceEquals(hit,___currentItem))
            {
                ___currentItem=null;
                ___isQuickTransfer=held && ShiftContextActive();
                return false;
            }
            // Native release accepts the mouse first and then clears Shift.
            ___isQuickTransfer=true;
            return true;
        }
    }

    // On simultaneous presses the game stores keys.First() as the release key.
    // Preserve the manager's shared key set for all other input handlers.
    [HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventPress")]
    private static class SpatulaMouseDown
    {
        private static void Prefix(ref ISet<KeyCode> __0)
        {
            if (!__0.Contains(KeyCode.Mouse0)) return;
            pendingShiftClick=KeyCode.None;
            if (__0.Count>1 && ShiftSpatula(__0,out _))
                __0=new HashSet<KeyCode>{KeyCode.Mouse0};
        }
    }
}
#endif
