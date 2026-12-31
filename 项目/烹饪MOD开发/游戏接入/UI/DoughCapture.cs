#if COOKING_WALL
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyStolenCooking.Integration;

// The native band selector polls Input independently of IPointerDown. Its
// state only changes from idle to pending when this drag-surface test fails.
// Match the native first-hit test; never capture a drag that started elsewhere.
[HarmonyPatch(typeof(ItemMultiSelectHandler),"IsPointerOverDragSurface")]
internal static class DoughCapture
{
    private static readonly List<RaycastResult> hits=new();
    internal static int Active;
    private static MonoBehaviour? owner;
    private static Action? cancel;
    private static int backFrame=-1;
    internal static bool Busy=>owner!=null;
    internal static bool HandFree=>!KitchenInput.Covered &&
        ItemMouseDragHandler.current?.IsDraggingItem!=true && ItemMultiSelectHandler.current?.IsGroupDragging!=true;
    // Right-click cancels only a captured kitchen stroke. Native held items
    // keep their normal secondary-key rotation/flip and remapped bindings.
    internal static bool Interrupted=>KitchenInput.GetMouseButton(1) || KitchenInput.GetMouseButtonDown(1) ||
        KeyBindHelper.GetBackDown();
    internal static void Start(MonoBehaviour surface,Action stop)
    {
        owner=surface;
        cancel=stop;
    }
    internal static void End(MonoBehaviour surface)
    {
        if(!ReferenceEquals(owner,surface))return;
        owner=null;
        cancel=null;
    }
    internal static bool CancelRequested(MonoBehaviour surface)
    {
        if(!ReferenceEquals(owner,surface))return true;
        if(!KeyBindHelper.GetBackDown())return KitchenInput.GetMouseButton(1) || KitchenInput.GetMouseButtonDown(1);
        backFrame=Time.frameCount;
        return true;
    }

    // ResolveEscape has already given native overlays, hand, multiselect and
    // inventory drag first refusal. Don't close a window on the same Escape
    // that cancels this stroke, whichever Update ran first.
    [HarmonyPatch(typeof(StoreUIManager),"CloseTopmostEscapeTarget")]
    private static class CancelBeforeWindow
    {
        private static bool Prepare()=>AccessTools.DeclaredMethod(typeof(StoreUIManager),"CloseTopmostEscapeTarget",
            Type.EmptyTypes)?.ReturnType==typeof(bool);

        private static bool Prefix(ref bool __result)
        {
            if(backFrame!=Time.frameCount && (!Busy || !KeyBindHelper.GetBackDown() || KitchenInput.Covered))return true;
            if(Busy)cancel?.Invoke();
            backFrame=-1;
            __result=true;
            return false;
        }
    }

    private static void Postfix(Vector2 __0, ref bool __result)
    {
        if(__result || Active<=0 || EventSystem.current==null)return;
        try
        {
            var es=EventSystem.current;
            es.RaycastAll(new PointerEventData(es){position=__0},hits);
            if(hits.Count==0 || hits[0].gameObject==null)return;
            var front=hits[0].gameObject;
            if(front.GetComponentInParent<DoughPad>() is { } pad && pad.isActiveAndEnabled ||
               front.GetComponentInParent<OvenSlider>() is { } slider && slider.isActiveAndEnabled ||
               front.GetComponentInParent<KitchenCellDrag>() is { } cell && cell.HasSource ||
               WallPreview.NotebookSurface(front.transform))__result=true;
        }
        finally { hits.Clear(); }
    }
}
#endif
