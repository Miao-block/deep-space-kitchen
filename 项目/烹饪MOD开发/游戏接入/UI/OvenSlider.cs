#if COOKING_WALL
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

// This room control has no TreeNodeRender. Advertise the same drag surface
// as a MachinerySlider and keep Unity's own pointer-to-track calculations.
internal sealed class OvenSlider : Slider
{
    private PointerEventData? adjusting;
    private bool Available=>IsActive() && IsInteractable() && WallPreview.CanUseOven && DoughCapture.HandFree;

    protected override void OnEnable()
    {
        base.OnEnable();
        DoughCapture.Active++;
    }
    protected override void OnDisable()
    {
        DoughCapture.Active--;
        Stop();
        base.OnDisable();
    }
    public override void OnPointerDown(PointerEventData e)
    {
        if(e.button!=PointerEventData.InputButton.Left || DoughCapture.Busy || !Available || DoughCapture.Interrupted)return;
        adjusting=e;
        DoughCapture.Start(this,Stop);
        base.OnPointerDown(e);
    }
    public override void OnDrag(PointerEventData e)
    {
        if(!ReferenceEquals(e,adjusting))return;
        if(!Available || DoughCapture.CancelRequested(this)){Stop();return;}
        base.OnDrag(e);
    }
    public override void OnPointerUp(PointerEventData e)
    {
        if(!ReferenceEquals(e,adjusting))return;
        DoughCapture.CancelRequested(this);
        Stop();
    }
    protected override void Update()
    {
        base.Update();
        if(adjusting!=null && (!Available || DoughCapture.CancelRequested(this) || !KitchenInput.GetMouseButton(0))) Stop();
    }
    private void Stop()
    {
        if(adjusting==null)return;
        var e=adjusting;
        adjusting=null;
        DoughCapture.End(this);
        base.OnPointerUp(e);
    }
}
#endif
