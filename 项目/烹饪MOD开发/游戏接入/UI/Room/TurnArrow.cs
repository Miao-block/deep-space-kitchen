#if COOKING_WALL
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static Image? turnIcon;
    private static RectTransform? expansionArrow;
    private static CanvasGroup? arrowMask,tooltipMask;
    private static RectTransform? screenCanvas;
    private static float nextSearch;
    private static void FindTurnControls()
    {
        if (screenCanvas==null) screenCanvas=GameObject.Find("CanvasScreen")?.transform as RectTransform;
        if (screenCanvas!=null && expansionArrow==null)
            expansionArrow=screenCanvas.Find("ShopExpansion_SegmentButton") as RectTransform;
    }
    private static void MaskForKitchen(Transform? target,ref CanvasGroup? mask)
    {
        if (target==null || mask!=null) return;
        // The only object removed on exit is our own temporary group.
        mask=target.gameObject.AddComponent<CanvasGroup>();
        if (mask==null) return;
        mask.alpha=0;
        mask.blocksRaycasts=false;
        mask.interactable=false;
    }
    private static void RestoreMask(ref CanvasGroup? mask)
    {
        if (mask!=null)
        {
            mask.alpha=1;
            mask.blocksRaycasts=true;
            mask.interactable=true;
            UnityEngine.Object.Destroy(mask);
        }
        mask=null;
    }
    private static void ReleaseArrow()
    {
        RestoreMask(ref arrowMask);
        RestoreMask(ref tooltipMask);
        turnIcon=null;
    }
    private static void UpdateArrow(bool force=false)
    {
        if (turnIcon==null || root==null) return;
        bool busy=movingParts.Count!=0;
        turnIcon.enabled=!busy;
        if (!force && !busy && TryTurnKey()) return;
        if (!force && Time.unscaledTime<nextSearch) return;
        nextSearch=Time.unscaledTime+.25f;
        var hint = turnIcon.GetComponent<CustomUITooltipTrigger>();
        if (hint != null) hint.tooltipText = TurnKeyOccupied() ? (InKitchen ? "左转" : "右转") : (InKitchen ? "按 A 左转" : "按 D 右转");
        FindTurnControls();
        if (InKitchen)
        {
            MaskForKitchen(expansionArrow,ref arrowMask);
            if (expansionArrow!=null)
                MaskForKitchen(screenCanvas!.Find("ShopExpansion_Tooltip"),ref tooltipMask);
        }
        var r=turnIcon.rectTransform;
        // Read the live overlay scale even if the two canvases scale differently.
        float width=80,height=128,inset=0,bottom=40;
        var reference=screenCanvas;
        if (reference!=null && expansionArrow!=null && expansionArrow.rect.width>0)
        {
            expansionArrow.GetWorldCorners(corners);
            Vector2 lo=reference.InverseTransformPoint(corners[0]);
            Vector2 hi=reference.InverseTransformPoint(corners[2]);
            width=Mathf.Abs(hi.x-lo.x);
            height=Mathf.Abs(hi.y-lo.y);
            inset=Mathf.Max(0,Mathf.Min(lo.x-reference.rect.xMin,reference.rect.xMax-hi.x));
            bottom=Mathf.Max(0,lo.y-reference.rect.yMin);
        }
        if (reference!=null)
        {
            var b=reference.rect;
            float x=InKitchen ? b.xMin+inset+width*.5f : b.xMax-inset-width*.5f;
            r.position=reference.TransformPoint(x,b.yMin+bottom+height*.5f,0);
            var extent=root.InverseTransformVector(reference.TransformVector(width,height,0));
            r.sizeDelta=new Vector2(Mathf.Abs(extent.x),Mathf.Abs(extent.y));
        }
        else r.anchoredPosition=new Vector2(InKitchen ? 40 : 1880,-976);
    }
    private static void Arrow(bool back)
    {
        turnIcon=Art("turn",0,0,80,128,Turn);
        turnIcon.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText =
            back ? "按 A 左转" : "按 D 右转";
        var t=turnIcon.rectTransform;
        t.pivot=new Vector2(.5f,.5f);
        t.localScale=new Vector3(back ? -1 : 1,1,1);
        UpdateArrow(true);
    }
}
#endif
