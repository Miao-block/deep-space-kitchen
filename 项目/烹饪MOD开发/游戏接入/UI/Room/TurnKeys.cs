#if COOKING_WALL
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static int turnKeyFrame = -1;

    private static bool TryTurnKey()
    {
        // Do not process a key from the last animated frame or from Arrow() during Rebuild.
        if (!Input.GetKeyDown(InKitchen ? KeyCode.A : KeyCode.D) ||
            Input.GetKey(InKitchen ? KeyCode.D : KeyCode.A) ||
            Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
            Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
            Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) return false;

        // A held item, selection rectangle or group is pending for at least
        // one frame before the stock handler calls it a drag. Include both
        // edges so the release frame still belongs to that gesture. Keep
        // this test out of TurnBlocked: a click on the arrow must still work.
        if (KitchenInput.GestureInProgress || KeyBindHelper.SuppressHotkeys || StoreUIManager.IsAnyTyping() ||
            TurnKeyOccupied()) return false;
        var selected = EventSystem.current?.currentSelectedGameObject;
        if (selected != null && (selected.GetComponentInParent<InputField>() != null ||
            selected.GetComponentInParent<TMP_InputField>() != null)) return false;
        // Expansion's D returns from its left room. Do not chain that press into a second turn.
        if (!InKitchen && expansionArrow != null)
        {
            var cam = GameObject.Find("Emporium_camera")?.GetComponent<Camera>() ?? Camera.main;
            if (cam == null || Mathf.Abs(cam.transform.position.x) > .01f) return false;
        }
        Turn();
        return turnKeyFrame == Time.frameCount;
    }
    private static bool TurnKeyOccupied() => KeyBindHelper.Bindings.Any(b =>
        KeyBindHelper.Get(b.id) == (InKitchen ? KeyCode.A : KeyCode.D));

    private static bool TurnBlocked()
    {
        if (MarketActive || !AtShop() || Dragging || ItemMultiSelectHandler.current?.IsGroupDragging == true || DoughCapture.Busy ||
            movingParts.Count != 0 || !Application.isFocused || KitchenInput.Covered ||
            lastTurnFrame == Time.frameCount || turnKeyFrame == Time.frameCount) return true;
        return StoreUIManager.Instance==null;
    }
}
#endif
