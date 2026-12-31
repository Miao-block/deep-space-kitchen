#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    private static SlotBorder PanBorder(TreeNodeRender parent,int width,int height)
    {
        var node=TreeNodeRender.Instantiate().SetParent(parent);
        MachineryStyle.Place(node,0,0,width,height);
        return new SlotBorder(node.image);
    }

    private sealed partial class WokView
    {
        private readonly SlotBorder dropEdge;
        private bool VisiblePot=>Window.IsVisible() && Window.rectTransform!=null &&
            Window.rectTransform.gameObject.activeInHierarchy && OpenWindows.Contains(this);

        // A title, a close button, an unrelated window or its background is
        // opaque. Only the hit control's own panel can receive a food layer.
        internal static GameItem? TargetAt(Transform front,out WokView? display)
        {
            display=null;
            foreach(var view in OpenWindows)
            {
                if(view is not WokView pot || !pot.VisiblePot ||
                    !front.IsChildOf(pot.Window.rectTransform))continue;
                if(!front.IsChildOf(pot.Body.rectTransform) && !front.IsChildOf(pot.Serving.rectTransform) &&
                   !front.IsChildOf(pot.Liquids.rectTransform) && !front.IsChildOf(pot.Spices.rectTransform))return null;
                display=pot;
                return pot.Item;
            }

            // The same first-hit test as pouring from a bottle. A stove body,
            // burner socket or object behind another window isn't a pot.
            var target=WallPreview.PourTarget(front.gameObject);
            if(target==null || !CookingGameplay.IsWok(target))return null;
            foreach(var view in OpenWindows)
                if(view is WokView shown && ReferenceEquals(shown.Item,target) && shown.VisiblePot)
                {
                    display=shown;
                    break;
                }
            return target;
        }

        internal bool Offers(IngredientSlot slot, GameItem food)=>
            VisiblePot && Item.parentInventory!=null && !KitchenDropTargets.LockedPan(Item) &&
            !KitchenDropTargets.Pinned(food) && ReferenceEquals(food.parentInventory,storage) &&
            ReferenceEquals(CookingGameplay.FindTransferableIngredient(Item,slot),food);

        internal static bool CanAccept(GameItem source,GameItem target)=>
            target.parentInventory!=null && !KitchenDropTargets.LockedPan(target) &&
            !(target is GameItemElement obj && obj.IsDestroyed()) &&
            CookingGameplay.CanReceiveIngredient(source,target);

        internal void MarkDrop(RenderHandler.BackgroundColor color)=>dropEdge.Preview(color);
    }

    private sealed partial class LayerRow
    {
        private KitchenCellDrag drag=null!;
        private SlotBorder rim=null!;
        private bool movable,hovered;
        private Transform? previewHit;
        private GameItem? target;
        private WokView? preview;

        internal void EndPanDrag()
        {
            hovered=selected=false;
            drag.Cancel();
            if(Line.rectTransform!=null)
            {
                rim.Hover(false);
                PaintActions();
            }
        }

        private void WirePanLayer(WokView owner)
        {
            var rect=Line.rectTransform;
            // Cover the 1px seam and the space of the two folded commands.
            // This belongs to the row, behind both native buttons. The main
            // drag plate still sits above text and never covers the commands.
            var commands=new GameObject("PotCommands",typeof(RectTransform),typeof(Image));
            var strip=(RectTransform)commands.transform;
            strip.SetParent(rect,false);
            strip.SetAsFirstSibling();
            strip.anchorMin=strip.anchorMax=strip.pivot=new Vector2(0,1);
            strip.anchoredPosition=new Vector2(148,0);
            strip.sizeDelta=new Vector2(43,16);
            var gap=commands.GetComponent<Image>();
            gap.color=Color.clear;
            gap.raycastTarget=true;
            var surface=new GameObject("PotIngredient",typeof(RectTransform),typeof(Image));
            var plate=(RectTransform)surface.transform;
            plate.SetParent(rect,false);
            plate.anchorMin=plate.anchorMax=plate.pivot=new Vector2(0,1);
            plate.anchoredPosition=Vector2.zero;
            plate.sizeDelta=new Vector2(148,16);
            var area=surface.GetComponent<Image>();
            area.color=Color.clear;
            area.raycastTarget=true;
            rim=PanBorder(Line.handler,191,16);
            drag=rect.gameObject.AddComponent<KitchenCellDrag>();
            drag.SourceImage=icon.Picture;
            drag.CanStart=()=>movable && current is { } slot && original!=null && owner.Offers(slot,original);
            drag.SourceIdentity=()=>original;
            drag.Started=()=>{
                WokView.CancelTransfer();
                owner.Dismiss();
                PaintActions();
            };
            drag.Highlight=hover=>{
                hovered=hover;
                rim.Hover(hover && movable);
                PaintActions();
            };
            drag.HoverTarget=front=>PreviewDrop(owner,front);
            drag.PrepareMove=(e,front)=>PreparePanMove(owner,e,front);
            // A short click on the stock action is still a valid fallback.
            drag.WireButton(action);
            drag.WireButton(recover);
        }

        private void PreviewDrop(WokView source,Transform? front)
        {
            var next=RenderHandler.BackgroundColor.None;
            var old=preview;
            previewHit=front;
            preview=null;
            target=front==null?null:WokView.TargetAt(front,out preview);
            if(old!=null && !ReferenceEquals(old,preview))old.MarkDrop(RenderHandler.BackgroundColor.None);
            if(preview!=null && !ReferenceEquals(old,preview) && !ReferenceEquals(preview,source))
                preview.Dismiss();
            if(front==null)PaintActions();
            if(front!=null)
            {
                next=RenderHandler.BackgroundColor.Blue;
                if(target!=null && !ReferenceEquals(target,source.Item))
                {
                    var color=WokView.CanAccept(source.Item,target)?
                        RenderHandler.BackgroundColor.Green:RenderHandler.BackgroundColor.Red;
                    if(preview!=null)preview.MarkDrop(color);
                    else next=color;
                }
            }
            rim.Preview(next);
        }

        private Action? PreparePanMove(WokView source,PointerEventData e,Transform front)
        {
            var es=EventSystem.current;
            if(es==null || KitchenRelease.Blocked || !DoughCapture.HandFree || current is not { } slot ||
                original is not { } food || !source.Offers(slot,food))return null;
            var press=KitchenCellDrag.FrontAt(es,e.pressPosition);
            if(press==null || !Hit(press))return null;
            var release=KitchenCellDrag.FrontAt(es,e.position);
            if(release==null || !ReferenceEquals(front,release))return null;
            var destination=WokView.TargetAt(release,out var receiver);
            if(destination==null || ReferenceEquals(front,previewHit) && !ReferenceEquals(target,destination) ||
                !WokView.CanAccept(source.Item,destination))return null;
            var from=source.Item.parentInventory;
            var to=destination.parentInventory;
            // Only the native transfer commits. There is no temporary game
            // item, clone, inventory detachment, or fallback whole-pot drop.
            return ()=>
            {
                if(!ReferenceEquals(source.Item.parentInventory,from) || !ReferenceEquals(destination.parentInventory,to) ||
                   !source.Offers(slot,food) || !WokView.CanAccept(source.Item,destination) ||
                   !CookingGameplay.TryTransferIngredient(source.Item,slot,food,destination))return;
                source.Dismiss();
                receiver?.Dismiss();
                WokView.CancelTransfer();
                source.Refresh();
                receiver?.Refresh();
            };
        }
    }
}
#endif
