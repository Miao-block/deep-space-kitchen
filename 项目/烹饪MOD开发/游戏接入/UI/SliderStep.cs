#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    // Only the existing track and thumb receive native drag events. Never make
    // the labels or transparent fills intercept a pointer or replace a handler.
    private static void BindWheelStep(MachinerySlider slider, Func<bool> canAdjust)
    {
        if (slider.handler == null) return;
        foreach (var node in slider.handler.GetComponentsInChildren<TreeNodeRender>(true))
        {
            if (node == null || node.eventHandler is not { } events || events.mouseDragFunc.Count == 0 ||
                events.mouseScrollFunc.Count != 0 || !ReferenceEquals(node.FindParentElement(), slider)) continue;

            events.mouseScrollFunc.Add(e =>
            {
                if (events.mouseScrollFunc.Count != 1 || e.used || e.dragging || e.scrollDelta.y == 0 || slider.isDisabled ||
                    !node.isActiveAndEnabled || e.pointerCurrentRaycast.gameObject != node.gameObject ||
                    !Application.isFocused || !DoughCapture.HandFree || DoughCapture.Busy ||
                    KeyBindHelper.SuppressHotkeys || StoreUIManager.IsAnyTyping() ||
                    KitchenInput.GetMouseButton(0) || KitchenInput.GetMouseButton(1) || KitchenInput.GetMouseButton(2)) return false;
                int next = slider.GetInt() + (e.scrollDelta.y > 0 ? 1 : -1);
                if (next < slider.min || next > slider.max || !canAdjust()) return false;
                slider.SetInt(next, true);
                e.Use();
                return true;
            });
        }
    }
}
#endif
