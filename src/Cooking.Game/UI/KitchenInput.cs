using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyStolenCooking.Integration;

// Match the pointer that drives Unity's UI. Do not retain an input module
// across frames, window changes or a host detaching its override.
internal static class KitchenInput
{
    // Match the native modal surfaces. A hand can have been picked up on the
    // previous frame, before the phone, confirmation or shutter became visible.
    internal static bool Covered
    {
        get
        {
            if (UIDragHandler.isDraggingAnyUI || Time.timeScale<=0 || ChemicalHelper.IsNightSimulationRunning ||
                ItemPinHelper.BlocksClicks || ItemPinHelper.IsPinMode || GameOptionUIManager.Instance?.IsOpen==true) return true;
            var store=StoreUIManager.Instance;
            var dialog=DialogUIManager.Instance;
            return store?.backgroundBlocking?.activeInHierarchy==true ||
                store?.closeShutterConfirmationPanel?.activeInHierarchy==true ||
                store?.confirmPanelUIManager?.panel?.activeInHierarchy==true ||
                store?.debugPanel?.activeInHierarchy==true || store?.pcScreenObject?.activeInHierarchy==true ||
                PhoneUIManager.Instance?.phonePanel?.activeInHierarchy==true ||
                (dialog!=null && (dialog.GetCurrentDialog()!=null || dialog.HasPausedConversation));
        }
    }

    internal static BaseInput? Source
    {
        get
        {
            var es=EventSystem.current;
            var module=es!=null ? es.currentInputModule : null;
            var input=module!=null && module.isActiveAndEnabled ? module.inputOverride : null;
            return input!=null && input.isActiveAndEnabled ? input : null;
        }
    }
    internal static bool Overridden=>Source!=null;
    internal static Vector3 Position=>Source is { } p ? (Vector3)p.mousePosition : Input.mousePosition;
    internal static bool LeftKey=>Source?.GetMouseButton(0) ?? Input.GetKey(KeyCode.Mouse0);
    internal static bool GetMouseButton(int button)=>Source?.GetMouseButton(button) ?? Input.GetMouseButton(button);
    internal static bool GetMouseButtonDown(int button)=>Source?.GetMouseButtonDown(button) ?? Input.GetMouseButtonDown(button);
    internal static bool GetMouseButtonUp(int button)=>Source?.GetMouseButtonUp(button) ?? Input.GetMouseButtonUp(button);

    internal static bool GestureInProgress
    {
        get
        {
            static bool Used(KeyCode key)
            {
                if(key==KeyCode.None)return false;
                if(key>=KeyCode.Mouse0 && key<=KeyCode.Mouse6)
                {
                    int button=key-KeyCode.Mouse0;
                    return GetMouseButton(button) || GetMouseButtonDown(button) || GetMouseButtonUp(button);
                }
                return Input.GetKey(key) || Input.GetKeyDown(key) || Input.GetKeyUp(key);
            }
            var drag=ItemMouseDragHandler.current?.key ?? KeyCode.Mouse0;
            var select=ItemMultiSelectHandler.current?.key ?? KeyCode.Mouse0;
            return Used(KeyCode.Mouse0) || drag!=KeyCode.Mouse0 && Used(drag) ||
                select!=KeyCode.Mouse0 && select!=drag && Used(select);
        }
    }
}
