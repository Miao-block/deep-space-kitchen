#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    // On a click there is no drag ghost to skip. Require the actual item at
    // both positions; do not trigger the optional inventory activation action.
    internal static Action? FillingClick(GameItemElement item,Vector2 down)
    {
        if(item.parentInventory?.identifier!=ModEntry.Id+".dough_filling" ||
            KitchenInput.Covered || DoughCapture.Busy ||
            Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
            Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ||
            Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
            !Application.isFocused || ItemSelectHandler.current?.IsEquipped==true ||
            Input.GetKey(KeyBindHelper.Get("quick_move_inventory")) ||
            Input.GetKey(KeyBindHelper.Get("quick_move_showcase")) ||
            Input.GetKey(KeyBindHelper.Get("quick_move_storage")))
            return null;
        var up=(Vector2)KitchenInput.Position;
        bool Hit(Vector2 p)
        {
            var obj=FrontObjectAt(null,p);
            return obj!=null && (obj.transform.IsChildOf(item.rectTransform) ||
                ReferenceEquals(obj.GetComponent<TreeNodeRender>()?.FindParentElement(),item));
        }
        foreach(var window in OpenWindows)
        {
            if(window is not DoughView view || !view.CanPick(item) || !Hit(down) || !Hit(up))continue;
            return view.GuardPick(item,()=>Hit(up));
        }
        return null;
    }

    // The native release works from the previous hover. Only take over a fresh
    // hit inside the visible filling grid, at the exact release coordinates.
    private static Action? FillingDrop(DoughView view, GameItemElement item, Transform front, Vector2 point)
    {
        var station=view.Station;
        var grid=station.Filling;
        var target=grid.rectTransform;
        if(!view.Active || !station.MaterialsOpen || station.Batch.HandMode ||
            target==null || !target.gameObject.activeInHierarchy || !front.IsChildOf(target) ||
            !target.rect.Contains(target.InverseTransformPoint(point)) || ReferenceEquals(item.parentInventory,grid))
            return null;
        var origin=item.parentInventory;
        var shape=new GridShapeBuilder(ItemMouseDragHandler.current?.IsDraggingItem==true?item.tempShape:item.modifiedShape);
        return view.GuardDrop(item,target,point,()=>
        {
            if(!station.MaterialsOpen || station.Batch.HandMode || !ReferenceEquals(target,grid.rectTransform) ||
                !ReferenceEquals(grid,station.Filling))return;
            string message=StoreAt();
            Debug.Log($"[DOUGH_STOCK] {item.identifier} count={item.unitCount} point={point} result={message}");
            view.Report(message);
        });

        string StoreAt()
        {
            if(!station.CanStoreFilling(item) || grid.IsInsertLocked() || !GeneralHelper.MayPlayerInsertInto(grid))
                return "请放入可取用的食物";
            bool split=item.unitCount>1;
            var oldShape=item.modifiedShape;
#pragma warning disable CS0618
            var one=split?item.CloneLinked().SetUnitCount(1):item;
#pragma warning restore CS0618
            bool kept=false;
            try
            {
                var slot=grid.TryInventorySlot(one,1,point,shape,one.modifiedState);
                if(slot==null || !slot.IsValid() || slot.targetItem!=null ||
                    !ReferenceEquals(slot.inventory,grid) || !ReferenceEquals(slot.item,one))
                    return "请在馅料格内留出足够空位";
                if(!split && !origin.Expel(one))return "暂时不能取出这份馅";
                if(slot.AcceptUnchecked()<=0 || !ReferenceEquals(one.parentInventory,grid))
                    return "放入失败，馅料已保留";
                if(split)item.SetUnitCount(item.unitCount-1);
                kept=true;
                one.Validate();
                return station.ManualShape?"馅料已暂存 · 拖到面皮上":"馅料已暂存 · 点击选馅";
            }
            finally
            {
                if(!kept)
                {
                    if(ReferenceEquals(one.parentInventory,grid))grid.Expel(one);
                    if(split)one.Destroy();
                    else if(one.parentInventory==null)
                    {
                        one.modifiedShape=oldShape;
                        if(!origin.UncheckedAccept(one))throw new InvalidOperationException("无法退回馅料");
                    }
                }
            }
        }
    }
}
#endif
