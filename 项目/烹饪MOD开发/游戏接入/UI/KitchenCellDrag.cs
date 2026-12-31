#if COOKING_WALL
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

// Short clicks belong to the stock button. After a real drag starts the
// button must not also flip its food, including on an aborted move.
internal sealed class KitchenCellDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
    IPointerEnterHandler, IPointerExitHandler
{
    internal Func<bool>? CanStart;
    internal Func<object?>? SourceIdentity {get;set;}
    internal Image? SourceImage {get;set;}
    internal Func<Sprite?>? CompositeSprite {get;set;}
    internal Action<Transform>? MoveTo;
    private bool withinGrid;
    private static readonly List<RaycastResult> hits=new();
    // A cross-window transfer must resolve the actual frontmost receiver while
    // the pointer is still ours. A null action is a rejected drop.
    internal Func<PointerEventData,Transform,Action?>? PrepareMove {get;set;}
    internal Action<Transform?>? HoverTarget {get;set;}
    internal Action? Started;
    internal Action<bool>? Highlight;
    private PointerEventData? drag;
    private object? source;
    private bool dragged;
    private int ended=-1;
    // There is only one captured pointer. Reuse a single overlay image, never
    // clone a live item, slot or listener. The original art stays in its cell.
    private static Image? floating;
    private static KitchenCellDrag? heldBy;
    private static int activeCells;
    private bool carrying;
    internal bool IsDragging=>drag!=null;
    internal bool HasSource=>isActiveAndEnabled && (MoveTo!=null || PrepareMove!=null) && CanStart?.Invoke()!=false;
    internal bool SuppressClick=>dragged || ended==Time.frameCount;

    // Real cells sit inside movable windows. Recheck both ends only once at
    // release; a newly raised panel may cover either end of a valid preview.
    internal void BindGridMove(Action<Transform> move)
    {
        withinGrid=true;
        MoveTo=move;
    }

    internal static Transform? FrontAt(EventSystem system,Vector2 point)
    {
        try
        {
            system.RaycastAll(new PointerEventData(system){position=point},hits);
            return hits.Count!=0 && hits[0].gameObject!=null ? hits[0].gameObject.transform:null;
        }
        finally { hits.Clear(); }
    }

    private bool StillOnGrid(PointerEventData e, Transform release)
    {
        var es=EventSystem.current;
        if(es==null || KitchenRelease.Blocked)return false;
        var press=FrontAt(es,e.pressPosition);
        return press!=null && press.IsChildOf(transform) && ReferenceEquals(release,FrontAt(es,e.position));
    }

    // The plate inside MachineryButton is itself a Unity drag handler. An
    // event that starts there never bubbles up to the surrounding column.
    internal void WireButton(MachineryButton button)
    {
        foreach(var node in button.rectTransform.GetComponentsInChildren<TreeNodeRender>(true))
        {
            // TreeNodeRender is a Unity drag handler even on an otherwise
            // empty text/face node. Keep existing native drag gestures intact.
            if(node.gameObject==gameObject || node.eventHandler is { } handlers &&
               (handlers.mouseBeginDragFunc.Count!=0 || handlers.mouseDragFunc.Count!=0 ||
                handlers.mouseEndDragFunc.Count!=0))continue;
            node.gameObject.AddComponent<KitchenCellPointer>().Cell=this;
        }
    }

    public void OnPointerEnter(PointerEventData e)=>Highlight?.Invoke(true);
    public void OnPointerExit(PointerEventData e)
    {
        // Switching from the row surface to its own native button or to a
        // button child is still the same cell, including during a drag.
        var hit=e.pointerCurrentRaycast.gameObject;
        if(hit==null || !hit.transform.IsChildOf(transform))Highlight?.Invoke(false);
    }

    private void PickUpImage()
    {
        var icon=SourceImage;
        var render=RenderHandler.current;
        if(icon==null || !icon.enabled || render==null || render.overlayRoot==null)return;
        var sprite=CompositeSprite?.Invoke()??icon.sprite;
        if(sprite==null)return;
        var layer=render.overlayRoot.rectTransform;
        if(floating==null)
        {
            var visual=new GameObject("KitchenCellPreview",typeof(RectTransform),typeof(Image));
            floating=visual.GetComponent<Image>();
            floating.raycastTarget=false;
            floating.preserveAspect=true;
        }
        var rect=floating.rectTransform;
        rect.SetParent(layer,false);
        rect.SetAsLastSibling();
        rect.sizeDelta=icon.rectTransform.sizeDelta;
        var color=icon.color;
        if(UISettings.current!=null)color.a*=UISettings.current.dragOpacity;
        floating.color=color;
        floating.sprite=sprite;
        carrying=true;
        floating.gameObject.SetActive(true);
    }

    private void DropImage()
    {
        if(!carrying)return;
        carrying=false;
        if(floating==null)return;
        floating.gameObject.SetActive(false);
        floating.sprite=null;
    }
    // overlayRoot is owned by the game and outlives every kitchen window.
    // Don't leave an invisible object under it after the mod unloads.
    internal static void ReleasePreview()
    {
        if(ReferenceEquals(heldBy,null) && ReferenceEquals(floating,null))return;
        DestroyPreview();
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void DestroyPreview()
    {
        if(heldBy!=null)heldBy.Cancel();
        heldBy=null;
        var image=floating;
        floating=null;
        if(image!=null)Destroy(image.gameObject);
    }
    private bool Available=>Application.isFocused && DoughCapture.HandFree && HasSource &&
        (drag==null || SourceIdentity==null || ReferenceEquals(source,SourceIdentity()));

    public void OnBeginDrag(PointerEventData e)
    {
        if(e.button!=PointerEventData.InputButton.Left || DoughCapture.Busy ||
            !Available || DoughCapture.Interrupted)return;
        source=SourceIdentity?.Invoke();
        if(SourceIdentity!=null && source==null)return;
        e.eligibleForClick=false;
        drag=e;
        dragged=true;
        heldBy=this;
        DoughCapture.Start(this,Cancel);
        Started?.Invoke();
        PickUpImage();
        OnDrag(e);
    }
    private bool Current(PointerEventData e)
    {
        if(!ReferenceEquals(drag,e) || e.button!=PointerEventData.InputButton.Left)return false;
        if(Available && !DoughCapture.CancelRequested(this))return true;
        Cancel();
        return false;
    }
    public void OnDrag(PointerEventData e)
    {
        if(!Current(e))return;
        // Like GameItemElement.MovePosition, use screen pixels in world
        // position. overlayRoot already supplies the inventory art scale.
        if(carrying && floating!=null)
            floating.rectTransform.position=new Vector3(e.position.x,e.position.y,0);
        var hit=e.pointerCurrentRaycast.gameObject;
        HoverTarget?.Invoke(hit!=null?hit.transform:null);
    }
    public void OnEndDrag(PointerEventData e)
    {
        if(!Current(e))return;
        var hit=e.pointerCurrentRaycast.gameObject;
        var prepare=PrepareMove;
        Action? commit=null;
        try
        {
            if(hit==null || !hit.activeInHierarchy)return;
            if(prepare!=null)commit=prepare(e,hit.transform);
            else if(withinGrid && !StillOnGrid(e,hit.transform))return;
        }
        finally { Cancel(); }
        if(hit==null || !hit.activeInHierarchy)return;
        if(prepare==null)MoveTo?.Invoke(hit.transform);
        else commit?.Invoke();
    }
    internal void Cancel()
    {
        if(drag==null)return;
        drag=null;
        source=null;
        if(ReferenceEquals(heldBy,this))heldBy=null;
        DropImage();
        DoughCapture.End(this);
        HoverTarget?.Invoke(null);
    }
    private void Update()
    {
        if(!dragged)return;
        if(drag!=null && (!Available || DoughCapture.CancelRequested(this)))Cancel();
        if(!KitchenInput.GetMouseButton(0))
        {
            ended=Time.frameCount;
            dragged=false;
        }
    }
    // EventSystem.Update may run after this component's Update. Only reclaim a
    // lost pointer at the end of that frame, never ahead of its real OnEndDrag.
    private void LateUpdate()
    {
        if(drag!=null && !KitchenInput.GetMouseButton(0))Cancel();
    }
    private void OnApplicationFocus(bool focused){if(!focused)Cancel();}
    private void OnEnable(){DoughCapture.Active++;activeCells++;}
    private void OnDisable()
    {
        DoughCapture.Active--;
        Cancel();
        if(--activeCells==0)ReleasePreview();
        dragged=false;
        Highlight?.Invoke(false);
    }
}

internal sealed class KitchenCellPointer:MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    internal KitchenCellDrag? Cell;
    public void OnBeginDrag(PointerEventData e){if(Cell!=null)Cell.OnBeginDrag(e);}
    public void OnDrag(PointerEventData e){if(Cell!=null)Cell.OnDrag(e);}
    public void OnEndDrag(PointerEventData e){if(Cell!=null)Cell.OnEndDrag(e);}
}
#endif
