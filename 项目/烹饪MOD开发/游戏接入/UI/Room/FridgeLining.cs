#if COOKING_WALL

using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static bool FridgeObscured()
    {
        // Native machinery panels contain gaps with no raycast target. Use
        // the size of the actual window rather than the root's zero-size rect.
        var room = root!;
        var local = room.InverseTransformPoint(KitchenInput.Position);
        var point = new Vector2(960+local.x,540-local.y);
        bool Covers(PixelWindow? w)
        {
            if (w?.rectTransform==null || !w.IsVisible() || !w.rectTransform.gameObject.activeInHierarchy)
                return false;
            var t=w.rectTransform;
            if (t.parent==room.parent && t.GetSiblingIndex()<room.GetSiblingIndex()) return false;
            return Bounds(w).Contains(point);
        }

        if (Covers(fridge?.Window) || openTools.Any(Covers)) return true;
        if (WindowsHandler.current!=null)
            foreach (var w in WindowsHandler.current.visibleWindows)
                if (w!=null && w.canMove && Covers(w)) return true;
        return false;
    }

    static partial void CheckFridgeClick(ref bool blocked) =>
        blocked = root==null || Dragging || movingParts.Count!=0 || FridgeObscured();

    static partial void ShowFridgeLining()
    {
        if (root==null || fridge==null) return;
        var frame=fridge.Window.rectTransform;
        // Keep any movable instrument windows in front of the fixed storage.
        if (frame.parent==root.parent) frame.SetSiblingIndex(root.GetSiblingIndex()+1);

        // Cover the door only. Keep the oven bay, hinges and working door
        // switch independent of the inventory.
        var door=root.Find("fridge");
        if (door==null) return;
        var panel=root.Find("_fridgeInside")?.GetComponent<Image>();
        if (panel==null)
        {
            panel=Art("_fridgeInside",RoomGeometry.FridgeInside);
            panel.rectTransform.SetSiblingIndex(door.GetSiblingIndex()+1);
            panel.raycastTarget=false;
            panel.color=Color.white;
        }

        var h=FitRecess(fridge,RoomGeometry.FridgeGrid);
        var lining=frame.GetComponent<FridgeLining>() ?? frame.gameObject.AddComponent<FridgeLining>();
        lining.Show(panel,Mathf.CeilToInt(h/4));
    }

    private static float FitRecess(Bay bay,WallRect zone)
    {
        var grid=bay.Grid;
        var frame=bay.Window.rectTransform;
        var root=WallPreview.root!;
        var top=root.InverseTransformPoint(grid.rectTransform.TransformPoint(0,0,0));
        var bottom=root.InverseTransformPoint(grid.rectTransform.TransformPoint(0,-grid.heightPixels,0));
        var right=root.InverseTransformPoint(grid.rectTransform.TransformPoint(grid.widthPixels,0,0));
        // Fixed bays share their recess even on wide UI scales. Real grid
        // cells and their raycasts stay on one transform; loose windows do not move.
        float w=Mathf.Abs(right.x-top.x), h=Mathf.Abs(top.y-bottom.y);
        if (w>0 && h>0)
        {
            float fit=Mathf.Min(zone.W/w,zone.H/h);
            if (Mathf.Abs(fit-1f)>.001f)
            {
                var center=grid.rectTransform.TransformPoint(grid.widthPixels*.5f,-grid.heightPixels*.5f,0);
                frame.localScale*=fit;
                frame.position+=center-grid.rectTransform.TransformPoint(grid.widthPixels*.5f,-grid.heightPixels*.5f,0);
                h*=fit;
            }
        }
        return h;
    }
}

// A native window can be hidden independently of the kitchen button.
// Keep the texture for this one window only, not for every open/close cycle.
internal sealed class FridgeLining : MonoBehaviour
{
    private Image? panel;
    private Texture2D? texture;
    private Sprite? sprite;
    private int halfHeight=-1;

    internal void Show(Image target,int half)
    {
        panel=target;
        if (texture==null)
        {
            texture=new Texture2D(FridgePixels.Width,FridgePixels.Height,TextureFormat.RGBA32,false)
                { name="Kitchen fridge liner",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp };
            sprite=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(.5f,.5f),
                100,0,SpriteMeshType.FullRect);
        }
        if (halfHeight!=half)
        {
            texture.SetPixels32(FridgePixels.Draw(half));
            texture.Apply(false,false);
            halfHeight=half;
        }
        panel.sprite=sprite;
        panel.gameObject.SetActive(true);
    }

    private void OnDisable()
    {
        if (panel!=null) panel.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (sprite!=null) Destroy(sprite);
        if (texture!=null) Destroy(texture);
    }
}
#endif
