using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    private static Harmony? dropHarmony;
    private static readonly List<RaycastResult> PointerHits = new();

    private enum DropOperation { Add, StirReverse, Plate }

    private sealed class PendingDrop
    {
        internal PendingDrop(WokView view, GameItemElement held, DropOperation operation,Vector2 point)
        {
            View = view;
            Held = held;
            Origin = held.parentInventory;
            Units = held.unitCount;
            Point = point;
            Window = view.Window;
            Operation = operation;
        }

        internal WokView View { get; }
        internal PixelWindow Window { get; }
        internal GameInventory Origin { get; }
        internal GameItemElement Held { get; }
        internal Vector2 Point { get; }
        internal int Units { get; }
        internal bool Used;
        internal DropOperation Operation { get; }
    }

    private static void InstallDropHook(string modId)
    {
        dropHarmony = new Harmony(modId + ".cooking-ui");
        var mayStack = AccessTools.Method(typeof(GameItem), nameof(GameItem.MayStack), new[] { typeof(GameItem) });
        dropHarmony.Patch(mayStack, postfix: new HarmonyMethod(typeof(CookingUi), nameof(PreserveCutWhenStacking)));
    }

    private static void RemoveDropHook()
    {
        if (dropHarmony != null)
        {
            dropHarmony.UnpatchAll(dropHarmony.Id);
            dropHarmony = null;
        }
    }

    // Native Cancel clears its drag renderer between release and commit. Reuse the
    // same hit test on both sides so a newly exposed panel cannot inherit the drop.
    private static GameObject? FrontObjectAt(GameItemElement? held, Vector2 point)
    {
        var events=EventSystem.current;
        if(events==null)return null;
        PointerHits.Clear();
        events.RaycastAll(new PointerEventData(events) { position=point },PointerHits);
        foreach(var hit in PointerHits)
            if(hit.gameObject!=null && !KitchenRelease.Preview(hit.gameObject.transform,held))
                return hit.gameObject;
        return null;
    }

    private static Transform? FrontAt(GameItemElement held,Vector2 point) =>
        FrontObjectAt(held,point)?.transform;

    internal static bool VisibleBoardSlot(GameItemElement held,GameSlotInventory slot)
    {
        var front=FrontObjectAt(held,KitchenInput.Position);
        var node=front==null ? null : front.GetComponent<TreeNodeRender>();
        return node!=null && ReferenceEquals(node.FindParentElement<GameInventory>(),slot);
    }

    internal static Action? WindowRelease(GameItemElement held)
    {
        if(KitchenRelease.Blocked)return null;
#if COOKING_WALL
        bool grillTool=held.identifier is CookingGameplay.BrushId or CookingGameplay.SkewerId;
        if (OpenWindows.Count==0 && !grillTool) return null;
#else
        if (OpenWindows.Count==0) return null;
#endif
        Vector2 point=KitchenInput.Position;
        var front=FrontAt(held,point);
#if COOKING_WALL
        if(front!=null)
        {
            foreach(var grill in OpenWindows.OfType<GrillView>())
                if(grill.DropAt(held,front) is { } grillPlan)return grillPlan;
            if(grillTool && CookingGameplay.GrillToolDrop(held,front) is { } toolPlan)return toolPlan;
        }
        if(front!=null)
            foreach(var view in OpenWindows.OfType<DoughView>())
                if(view.Active && front.IsChildOf(view.Window.rectTransform) &&
                    (FillingDrop(view,held,front,point) ?? view.DropAt(held,front,point)) is { } plan)return plan;
#endif
        var winner=WokAt(front,point);
        if (winner==null) return null;
        if (ReferenceEquals(winner.Item,held)) return ()=>{};
        var operation=CookingGameplay.IsPlateSource(held) ? DropOperation.Plate :
            held.identifier==CookingGameplay.SpatulaId &&
                (Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)) ?
            DropOperation.StirReverse : DropOperation.Add;
        var request=new PendingDrop(winner,held,operation,point);
        return ()=>CompleteWindowDrop(request);
    }

    private static WokView? WokAt(Transform? front,Vector2 point)
    {
        // A bare rectangle is not a drop target. In particular, a hole in
        // the background must not turn a release on a different slot into food.
        if(front==null)return null;
        foreach (var view in OpenWindows.OfType<WokView>())
        {
            var window=view.Window;
            var t=window.rectTransform;
            if (t==null || !window.IsVisible() || !t.gameObject.activeInHierarchy) continue;
            if(!front.IsChildOf(t))continue;
            // Respect the native title drag strip and close cross.
            if(window.titleHeight>0 && -t.InverseTransformPoint(point).y<window.titleHeight)return null;
            return view;
        }
        return null;
    }

    private static void CompleteWindowDrop(PendingDrop? __state)
    {
        if (__state is not { } request || request.Used)
            return;
        request.Used=true;

        var item=request.Held;
        Debug.Log($"[KitchenDrag] window={request.View.Item.identifier} item={item.identifier} op={request.Operation}");
        if (KitchenRelease.Blocked || !ReferenceEquals(request.View.Window,request.Window) ||
            !ReferenceEquals(item.parentInventory,request.Origin) || item.unitCount!=request.Units ||
            item.IsDestroyed() || (request.View.Item is GameItemElement pot && pot.IsDestroyed()) ||
            !ReferenceEquals(request.View,WokAt(FrontAt(item,request.Point),request.Point)) ||
            !GeneralHelper.IsItemEffectivelyOwned(request.View.Item)) return;
        if (KitchenDropTargets.Pinned(item) || KitchenDropTargets.LockedPan(request.View.Item))
        {
            request.View.Report("请先解除固定。");
            return;
        }
        if (!KitchenDropTargets.CanTake(item)) return;

        if (request.Operation == DropOperation.Plate)
        {
            CookingGameplay.TryFinish(request.View.Item, false, request.Held, out string message);
            request.View.Report(message);
            request.View.Refresh();
            return;
        }
        if (CookingGameplay.HasPendingServings(request.View.Item))
        {
            request.View.Report("先盛完余份");
            return;
        }

        bool accepted=CookingGameplay.DropWithFeedback(request.View.Item, request.Held, out var failure, request.Operation == DropOperation.StirReverse,
            lifted: CookingGameplay.IsWok(request.Held));
        Debug.Log($"[KitchenDrag] window result={accepted}");
        string feedback = accepted ? item.identifier switch
        {
            CookingGameplay.SpatulaId => CookingGameplay.TryGetPan(request.View.Item,out var stirred) ?
                CookingGameplay.StirResult(stirred,request.Operation==DropOperation.StirReverse) : "已搅动",
            CookingGameplay.LadleId => "已舀到碗里。",
            CookingGameplay.LidId => "已盖锅。",
            CookingGameplay.BoardId => CookingGameplay.BoardResult(item),
            _ => "已入锅。"
        } : failure;
        request.View.Report(feedback);
        request.View.Refresh();
    }

    private static void PreserveCutWhenStacking(GameItem __instance, GameItem __0, ref bool __result)
    {
        if (__result && (CookingGameplay.IsBatter(__instance) || CookingGameplay.IsBatter(__0) ||
            CookingGameplay.ReadCut(__instance) != CookingGameplay.ReadCut(__0) ||
            CookingGameplay.BladeName(__instance) != CookingGameplay.BladeName(__0)))
            __result = false;
    }
}



