#if COOKING_WALL
using UnityEngine;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    // A release can target a specific row only when the front ray belongs to
    // that visible window. The carried item is still a native inventory object.
    internal static Action? PortionRelease(GameItemElement held)
    {
        if(KitchenRelease.ActiveGroup!=null)return null;
        if(CookingGameplay.FilterCloth(held))
        {
            var place=KitchenInput.Position;
            GameItemElement? Receiver()=>FrontObjectAt(held,place)?.GetComponent<TreeNodeRender>()?.FindParentElement() as GameItemElement;
            var bowl=Receiver();
            if(bowl==null || bowl.identifier!=CookingGameplay.BowlId ||
                !WallPreview.AtPlayerGrid(bowl) || !GeneralHelper.IsItemEffectivelyOwned(bowl))return null;
            var origin=held.parentInventory;
            var destination=bowl.parentInventory;
            return ()=>
            {
                if(ReferenceEquals(Receiver(),bowl) && ReferenceEquals(held.parentInventory,origin) &&
                    ReferenceEquals(bowl.parentInventory,destination))CookingGameplay.MountCloth(held,bowl);
            };
        }
        if(held.identifier==CookingGameplay.SkewerId)
        {
            var place=KitchenInput.Position;
            GameItemElement? AtPlate()=>FrontObjectAt(held,place)?.GetComponent<TreeNodeRender>()?.FindParentElement() as GameItemElement;
            if(AtPlate() is { } plate && CookingGameplay.IsFinishedFood(plate))
                return CookingGameplay.PlanThread(held,plate,()=>ReferenceEquals(AtPlate(),plate));
        }
        if(OpenWindows.Count==0)return null;
        bool coating=CookingGameplay.CoatingTool(held);
        bool spatula=held.identifier==CookingGameplay.SpatulaId;
        bool collecting=spatula || held.identifier is CookingGameplay.LadleId or CookingGameplay.BoardId or CookingGameplay.BowlId or CookingGameplay.SkewerId;
        if(!coating && !collecting)return null;
        Vector2 point=KitchenInput.Position;
        var face=FrontObjectAt(held,point);
        if(face==null)return null;
        var from=held.parentInventory;
        int units=held.unitCount;
        bool used=false;
        bool Available()
        {
            if(used)return false;
            used=true;
            return !held.IsDestroyed() && ReferenceEquals(held.parentInventory,from) && units==held.unitCount &&
                KitchenDropTargets.CanTake(held);
        }
        if(coating)
        {
            var node=face.GetComponent<TreeNodeRender>();
            var slot=node?.FindParentElement<GameInventory>() as GameSlotInventory;
            if(slot==null && node?.FindParentElement() is GameItem item)
                slot=item.parentInventory as GameSlotInventory;
            if(slot?.childItem is not { } food)return null;
            var board=slot.GetParentItem();
            foreach(var window in OpenWindows)
                if(window is BoardView view && ReferenceEquals(view.Item,board) && view.Working &&
                    view.Window.IsVisible() && face.transform.IsChildOf(view.Window.rectTransform))
                    return ()=>
                    {
                        if(Available() && ReferenceEquals(slot.childItem,food) &&
                            FrontObjectAt(held,point) is { } now && now.transform.IsChildOf(view.Window.rectTransform) &&
                            now.GetComponent<TreeNodeRender>() is { } hit &&
                            (ReferenceEquals(hit.FindParentElement(),food) || ReferenceEquals(hit.FindParentElement<GameInventory>(),slot)))
                            view.Coat(slot,food,held);
                    };
            return null;
        }
        foreach(var window in OpenWindows)
        {
            if(window is not WokView view || view.HitRow(face.transform) is not { } row)continue;
            int slot=row.Slot;
            var food=row.Original;
            // A vacant line is still part of the layer list. Never fall back to
            // rotating the entire pan over that line.
            if(slot==0 || food==null)return spatula?()=>view.Report("这一层没有食材"):null;
            if(held.identifier==CookingGameplay.LadleId && !CookingGameplay.OnionRow(view.Item,slot,food))return null;
            bool bottom=spatula && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            return ()=>
            {
                if(!Available() || FrontObjectAt(held,point) is not { } now ||
                    !ReferenceEquals(row,view.HitRow(now.transform)) ||
                    row.Slot!=slot || !ReferenceEquals(food,row.Original))return;
                if(spatula)
                {
                    if(KitchenDropTargets.LockedPan(view.Item) || !GeneralHelper.IsItemEffectivelyOwned(view.Item))return;
                    bool ok=CookingGameplay.StirIngredient(view.Item,(IngredientSlot)(slot-1),bottom,food);
                    if(ok)WokView.CancelTransfer(view);
                    view.Report(ok?(bottom?"翻面 · 送到底层":"翻面 · 送到上层"):"这一层暂时不能翻动");
                    view.Refresh();
                    return;
                }
                if(CookingGameplay.RecoverTo(view.Item,slot,food,held,out string note))
                    WokView.CancelTransfer(view);
                view.Report(note);
                view.Refresh();
            };
        }
        return null;
    }
}

internal static partial class CookingGameplay
{
    private sealed class SkewerNotice
    {
        private readonly GameItem tool,plate;
        private readonly GameInventory from,to;
        private readonly string meal,skewer;
        private readonly int x,y,mounted;
        internal readonly string Text;
        internal SkewerNotice(GameItem held,GameItem item,int onGrill=-1)
        {
            tool=held;plate=item;mounted=onGrill;
            from=tool.parentInventory;to=plate.parentInventory;
            x=plate.modifiedShape.minX;y=plate.modifiedShape.minY;
            meal=plate.ReadTagString(FinishedTag);
            skewer=mounted<0?tool.ReadTagString(SpitTag):"";
            Text="暂不能上签 · 食物留在原处";
            try
            {
                int count=mounted;
                if(count<0)
                {
                    var spit=ToolData<GrillPlace>(tool,SpitTag)??new GrillPlace{Skewer=true};
                    count=spit.Skewer && spit.CanLoad?spit.Surfaces.Count:4;
                }
                if(count>=4){Text="签已满或已经上火、刷酱";return;}
                if(ReadProcessableMeal(item) is not { } dish || dish.IsDrink || !DryHeatFood(item))return;
                long amount=dish.WaterMicroliters+dish.OilMicroliters;
                var where=amount>0 ? PlateCanLeaveSauce(plate)?"原盘留汁 "+(amount/1000m).ToString("0.###")+" mL":null :
                    plate.identifier==PlatedFoodId?"退空盘 · 请留空位":"用完整包";
                Text=where==null?"游离汤汁无处保留 · 不能上签":
                    "全部固料占 1 格 · 上签后 "+(count+1)+"/4\n"+where;
            }
            catch(Exception){Text="食物或烤签记录异常";}
        }

        internal bool Current(GameItem held,GameItem item,int onGrill=-1)=>
            ReferenceEquals(held,tool) && ReferenceEquals(plate,item) &&
            ReferenceEquals(from,held.parentInventory) && ReferenceEquals(to,item.parentInventory) &&
            x==item.modifiedShape.minX && y==item.modifiedShape.minY &&
            meal==item.ReadTagString(FinishedTag) && mounted==onGrill &&
            (mounted>=0 || skewer==held.ReadTagString(SpitTag));
    }

    private static SkewerNotice? notice;
    internal static bool PreviewSkewer(GameItem tool,GameItem? plate,int onGrill=-1)
    {
        if(plate!=null && IsFinishedFood(plate) && KitchenDropTargets.CanTake(tool) &&
            KitchenDropTargets.CanTake(plate))
        {
            if(notice==null || !notice.Current(tool,plate,onGrill))notice=new SkewerNotice(tool,plate,onGrill);
            WallPreview.ShowPour(onGrill>=0?plate:tool,notice.Text,null);
            return true;
        }
        HideSkewer();
        return false;
    }

    internal static void HideSkewer()
    {
        if(notice==null)return;
        notice=null;
        WallPreview.HidePour();
    }

    internal static Action PlanThread(GameItem tool,GameItem plate,Func<bool> same)
    {
        var view=notice??new SkewerNotice(tool,plate);
        bool used=false;
        return ()=>
        {
            if(used)return;
            used=true;
            if(!view.Current(tool,plate) || !same() || !KitchenDropTargets.CanTake(tool) ||
                !KitchenDropTargets.CanTake(plate))return;
            PrepareGrillTool(tool,plate);
        };
    }
}
#endif
