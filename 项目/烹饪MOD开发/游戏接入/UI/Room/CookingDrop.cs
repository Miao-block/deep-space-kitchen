#if COOKING_WALL
using HarmonyLib;
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private enum Target { Pan, Waste, SecondCore, Oven }
    private static readonly Dictionary<GameObject,(int Index,Target Target)> DropZones = new();
    private static readonly List<RaycastResult> Hits = new();

    // The notebook is a sibling of the order banner. It receives only an
    // unobstructed release. A higher native window keeps its own input.
    private static RecipeNotebook? BookAt(GameItemElement item,Vector2 point,out int row)
    {
        row=-1;
        if (OpenBook is not { } book || EventSystem.current==null) return null;
        Hits.Clear();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},Hits);
        foreach (var hit in Hits)
        {
            var t=hit.gameObject.transform;
            if (KitchenRelease.Preview(t,item)) continue;
            if (!book.Contains(t)) return null;
            row=book.Row(t);
            return book;
        }
        return null;
    }

    internal static Action? NotebookRelease(GameItemElement item)
    {
        Vector2 point=KitchenInput.Position;
        if (BookAt(item,point,out int row) is not { } book) return null;
        return book.Drop(item,row,()=>ReferenceEquals(BookAt(item,point,out int now),book) && now==row);
    }

    internal static bool RejectNotebookGroup(GameItemElement first)
    {
        if (BookAt(first,KitchenInput.Position,out _) is not { } book) return false;
        book.RejectGroup();
        return true;
    }

    internal static Action? RoomRelease(GameItemElement item,bool dragging,ref GameInventory? inventory,ref GameItem? target)
    {
        if (!ready || movingParts.Count!=0 || !ReferenceEquals(owner,PlayerStore.Instance)) return null;
        if (!InKitchen)
        {
            RoomDrop.Resolve(KitchenInput.Position,item);
            if (HeldPanRelease(item) is { } action) return action;
            if (dragging) RefreshPanTarget(item,ref inventory,ref target);
            else if (QuickUse(item) is { } use) return use;
            return null;
        }
        // A prior hover may still point at a hob under a new foreground window.
        for(int n=0;n<2;n++)
        {
            if (Stove(n) is not { } stove) continue;
            if (target!=null && ReferenceEquals(target,Wok(n))) target=null;
            if (inventory!=null && ReferenceEquals(inventory,CookingGameplay.NativeMount(stove))) inventory=null;
        }
        var origin=item.parentInventory;
        Vector2 point=KitchenInput.Position;
        var zone=RoomDrop.Resolve(point,item);
        // Dump filled woks (keeping the pan) and scrape plated trash dishes (keeping the 2x2 plate)
        // even on a real drag; ordinary items keep vanilla trashcan stack/container behavior.
        bool kitchenDump = CookingGameplay.KeepVessel(item);
        if (IsWasteTarget(target,inventory) && (kitchenDump || zone?.Target!=Target.Waste))
        {
            // The previous frame may still have the bin, even behind a new window.
            target=null;
            inventory=null;
        }
        if (dragging && zone?.Target==Target.Waste && !kitchenDump)
        {
            if (LoosePan(target) || RackPair(item,target)) target=null;
            return null;
        }
        if (!zone.HasValue)
        {
            if (HeldPanRelease(item) is { } pour) return pour;
            if (dragging) RefreshPanTarget(item,ref inventory,ref target);
            else if (QuickUse(item) is { } use) return use;
            if (CookingGameplay.IsWok(item))
            {
                var take=TakeFromHob(item,dragging);
                if (take!=null) return take;
                Debug.Log($"[KitchenDrag] native item={item.identifier} point={KitchenInput.Position} hits="+
                    string.Join(",",Hits.Take(6).Select(h=>h.gameObject.name)));
            }
            return null;
        }
        int index=zone.Value.Index;
        var before=zone.Value.Target==Target.Pan ? Wok(index) : null;
        bool reverse=item.identifier==CookingGameplay.SpatulaId &&
            (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
        return () =>
        {
            if (!ready || !InKitchen || movingParts.Count!=0 || !ReferenceEquals(owner,PlayerStore.Instance) ||
                !ReferenceEquals(origin,item.parentInventory) || KitchenRelease.Blocked ||
                RoomDrop.Resolve(point,item)!=zone) return;
            if (zone.Value.Target==Target.Waste)
            {
                StoreWaste(item);
                return;
            }
            if (zone.Value.Target==Target.Oven) { OvenDrop(item); return; }
            if (zone.Value.Target==Target.SecondCore) { InstallSecondCore(item); return; }
            if (!ReferenceEquals(before,Wok(index))) return;
            Debug.Log($"[CookingWall] drop stove={index+1} item={item.identifier} area=Pan reverse={reverse}");
            RoomDrop.Apply(item,index,reverse);
        };
    }

    // Correct a stale native hover only for loose kitchen pots and matching racks.
    // Stove slots, machinery, traders and storage owned by other mods keep their handlers.
    internal static bool AtPlayerGrid(GameItem item) =>
        item.parentInventory is { } parent && EmporiumEntry.Instance is { } shop && PlayerGrid(parent,shop);

    private static bool PlayerGrid(GameInventory grid, EmporiumEntry shop) =>
        ReferenceEquals(grid,shop.invElement) || ReferenceEquals(grid,pass?.Grid) ||
        (InKitchen ? ReferenceEquals(grid,bench?.Grid) || ReferenceEquals(grid,rack?.Grid) ||
            (wall.Has(Fixture.Hood) && ReferenceEquals(grid,hoodRail?.Grid))
            : ReferenceEquals(grid,shop.backInvinvElement));

    private static bool LoosePan(GameItem? item) =>
        CookingGameplay.IsWok(item) && item is GameItemElement pot && !pot.IsDestroyed() &&
        pot.parentInventory is { } grid && EmporiumEntry.Instance is { } shop && PlayerGrid(grid,shop) &&
        CookingGameplay.RegisteredPan(pot) && GeneralHelper.IsItemEffectivelyOwned(pot);

    // RoomDrop.Resolve has already sampled this release. A plain Image in front
    // of a pot is an obstruction even if it has no native TreeNodeRender.
    private static TreeNodeRender? ReleaseNode(GameItemElement held)
    {
        foreach (var hit in Hits)
            if (!KitchenRelease.Preview(hit.gameObject.transform,held))
                return hit.gameObject.GetComponent<TreeNodeRender>();
        return null;
    }

    // The host polls release before mouse movement. Correct only the stale hover
    // and let EndDrag perform its normal insertion, stacking or Target exactly once.
    private static void RefreshPanTarget(GameItemElement held,ref GameInventory? inventory,ref GameItem? target)
    {
        var node=ReleaseNode(held);
        var current=node?.FindParentElement() as GameItemElement;
        bool wasPan=LoosePan(target);
        bool same=ReferenceEquals(current,target);
        bool isPan=same ? wasPan : LoosePan(current);
        bool rack=RackPair(held,current);
        if (!wasPan && !isPan && !rack && !RackPair(held,target))
        {
            // A player's pot on the front counter may already be the native target.
            // Clear only that stale target. A visible counter trade stays native.
            if (target is GameItemElement old && old.parentInventory is { } grid &&
                ReferenceEquals(grid,EmporiumEntry.Instance?.frontInvinvElement) &&
                CookingGameplay.RegisteredPan(old) && GeneralHelper.IsItemEffectivelyOwned(old) &&
                (!same || KitchenDropTargets.LockedPan(old) || !KitchenDropTargets.CanTake(held)))
            {
                target=null;
                inventory=null;
            }
            return;
        }
        // Invalidate both native destinations before any refusal, even when only
        // the final hit is a pot. Unrelated native drags returned above.
        target=null;
        inventory=null;
        if (!KitchenDropTargets.CanTake(held)) return;
        if (current==null)
        {
            if (node!=null) inventory=node.FindParentElement<GameInventory>();
            return;
        }
        if (ReferenceEquals(held,current)) return;
        if (CookingGameplay.IsWok(current) && !isPan) return;
        if ((isPan || rack) && !ReadyReceiver(held,current,isPan,same)) return;
        target=current;
    }

    // Native group targeting ignores Images without a render node. Check the
    // first visible hit before the existing direct-pot branch consumes a batch.
    internal static bool BlockedPanGroup(GameItemElement first,GameItem target)
    {
        if (!ready || movingParts.Count!=0 || !ReferenceEquals(owner,PlayerStore.Instance)) return false;
        if (!InKitchen) RoomDrop.Resolve(KitchenInput.Position,first);
        if (!ReferenceEquals(ReleaseNode(first)?.FindParentElement(),target)) return true;
        return KitchenDropTargets.LockedPan(target) || !GeneralHelper.IsItemEffectivelyOwned(target) ||
            target.unitCount!=1 || !CookingGameplay.TryGetPan(target,out _) ||
            (LoosePan(target) && !KitchenDropTargets.CanTake(target));
    }

    private static bool IsWasteTarget(GameItem? item,GameInventory? inventory) =>
        waste!=null && ((item!=null && ReferenceEquals(item,wasteItem)) ||
        ReferenceEquals(inventory,waste.Grid));

    internal static bool TryGroupRoomDrop(List<GameItemElement> batch,GameItemElement first)
    {
        if (!ready || !InKitchen || movingParts.Count!=0 || !ReferenceEquals(owner,PlayerStore.Instance)) return false;
        var zone=RoomDrop.Resolve(KitchenInput.Position,first);
        if (!zone.HasValue)
        {
            // Native group placement may skip a blocking graphic without a tree node.
            var slot=RenderHandler.RaycastFindParentElement<GameInventory>(KitchenInput.Position);
            return BurnerAt(slot)>=0 || IsWasteTarget(RenderHandler.RaycastElement<GameItem>(KitchenInput.Position),slot);
        }
        if (zone.Value.Target==Target.Waste)
        {
            if (!batch.Any(i=>i!=null && !i.IsDestroyed() && CookingGameplay.KeepVessel(i))) return false;
            foreach (var item in batch)
            {
                if (item==null || item.IsDestroyed() || item.parentInventory==null || ItemPinHelper.IsPinned(item)) continue;
                StoreWaste(item);
            }
            return true;
        }
        if (zone.Value.Target==Target.Oven)
        {
            OvenNotice("请每次拖入一件物品");
            return true;
        }
        if (zone.Value.Target!=Target.Pan) return false;
        int index=zone.Value.Index;
        if (Wok(index) is { } receiver && KitchenDropTargets.LockedPan(receiver))
        {
            ReportAt(index,"请先解除固定");
            return true;
        }
        int plated=0;
        string lastMsg="";
        bool plateStopped=false;
        foreach (var item in batch)
        {
            if (!KitchenDropTargets.CanTake(item)) continue;
            if (CookingGameplay.IsPlateSource(item))
            {
                if (plateStopped) continue;
                if (Wok(index) is not { } wok)
                {
                    if (plated==0) ReportAt(index,"请先放锅");
                    break;
                }
                if (CookingGameplay.TryFinish(wok,false,item,out var text))
                {
                    plated++;
                    lastMsg=text;
                    nextRead=0;
                }
                else
                {
                    if (plated==0) ReportAt(index,text);
                    plateStopped=true;
                }
                continue;
            }
            RoomDrop.Apply(item,index,false);
            nextRead=0;
        }
        if (plated>0)
            ReportAt(index,plated>1 ? $"批量装盘 {plated} 份。{lastMsg}" : lastMsg);
        return true;
    }

    // A one-frame gesture may have no native lastItem. Take only the first
    // visible receiver from the release raycast, never a deeper obstructed one.
    private static Action? HeldPanRelease(GameItemElement held)
    {
        bool holdingPan=CookingGameplay.IsWok(held);
        if (!holdingPan && !CookingGameplay.IsPlateSource(held)) return null;
        foreach (var hit in Hits)
        {
            if (KitchenRelease.Preview(hit.gameObject.transform,held)) continue;
            var rendered=hit.gameObject.GetComponent<TreeNodeRender>();
            if (rendered==null || rendered.FindParentElement() is not GameItemElement receiver ||
                ReferenceEquals(held,receiver) || held.parentInventory is not { } from ||
                receiver.parentInventory is not { } to) return null;
            bool otherPan=CookingGameplay.IsWok(receiver);
            bool plate=holdingPan ? receiver.identifier==CookingGameplay.PlateId : otherPan;
            if (!plate && (!holdingPan || (!otherPan && !receiver.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)))) return null;
            bool kitchen=InKitchen;
            var shop=EmporiumEntry.Instance;
            // Leave merchant trays, machines and other mods' grids to vanilla.
            if (!PlayerGrid(to,shop)) return null;
            Vector2 point=KitchenInput.Position;
            return () =>
            {
                if (!ready || InKitchen!=kitchen || movingParts.Count!=0 || !ReferenceEquals(owner,PlayerStore.Instance) ||
                    !ReferenceEquals(shop,EmporiumEntry.Instance) || ItemPinHelper.IsPinMode || ItemPinHelper.BlocksClicks ||
                    !StillAt(held,receiver,point) ||
                    !CanHandle(held,from) || !CanHandle(receiver,to) ||
                    (otherPan && KitchenDropTargets.LockedPan(receiver))) return;
                string pair=held.identifier+"->"+receiver.identifier;
                bool success;
                string message;
                if (plate)
                    success=CookingGameplay.TryFinish(holdingPan?held:receiver,false,holdingPan?receiver:held,out message);
                else
                {
                    success=otherPan ? CookingGameplay.TryDrop(receiver,held,lifted:true) :
                        CookingGameplay.TryPourOut(held,receiver,LiquidTool.Pour,lifted:true);
                    message=success ? "已倒入容器。" :
                        otherPan ? CookingGameplay.ReheatFailure(receiver,held,brief:true) :
                        CookingGameplay.HasPendingServings(held) ? "先盛完余份" :
                        !CookingGameplay.TryGetPan(held,out var source) ? "锅内记录无法读取。" :
                        source.IsCovered ? "先取下锅盖。" :
                        source.LiquidMicroliters==0 ? "锅里没液体" : "没倒进容器";
                }
                if (kitchen && holdingPan)
                    for (int i=0;i<2;i++)
                        if (ReferenceEquals(Wok(i),held)) ReportAt(i,message);
                Debug.Log($"[KitchenDrag] direct {pair} success={success}");
                if (success) nextRead=0;
            };
        }
        return null;

        static bool CanHandle(GameItemElement item,GameInventory grid) =>
            !item.IsDestroyed() && item.rectTransform!=null && item.rectTransform.gameObject.activeInHierarchy &&
            item.unitCount==1 && ReferenceEquals(grid,item.parentInventory) && grid.childItems.Contains(item) &&
            !grid.IsRemoveLocked() && !ItemPinHelper.IsPinned(item) && GeneralHelper.IsItemEffectivelyOwned(item) &&
            item.MayRemove() && item.MaxNumRemove()>=1;
    }

    private static class RoomDrop
    {
        internal static (int Index,Target Target)? Resolve(Vector2 point,GameItemElement? dragged)
        {
            var pointer = new PointerEventData(EventSystem.current) { position=point };
            Hits.Clear();
            EventSystem.current.RaycastAll(pointer,Hits);
            // Confirm the pointer lies inside the actual, scaled artwork. A
            // drag highlight or preview sprite can precede its target in Unity.
            // Keep modal windows and visible containers ahead of the room.
            foreach (var hit in Hits)
            {
                var t=hit.gameObject.transform;
                if (KitchenRelease.Preview(t,dragged)) continue;
                if (DropZones.TryGetValue(hit.gameObject,out var zone))
                {
                    if (!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)t,pointer.position,null)) return null;
                    return zone;
                }
                for (int n=0;n<hobs.Length;n++)
                    if (hobs[n]?.Node is { } node && t.IsChildOf(node))
                        return (n,Target.Pan);
                var rendered=hit.gameObject.GetComponent<TreeNodeRender>();
                if (rendered!=null && InKitchen)
                {
                    // A native pan can be the first hit before its holder is
                    // attached. Only the actual installed item represents a hob.
                    if (rendered.FindParentElement() is GameItemElement pot && CookingGameplay.IsWok(pot))
                        for (int i=0;i<mounts.Length;i++)
                            if (ReferenceEquals(pot,Wok(i))) return (i,Target.Pan);
                    int burner=BurnerAt(rendered.FindParentElement<GameSlotInventory>());
                    if (burner>=0) return (burner,Target.Pan);
                }
                // A non-room result ahead of the surface is an obstruction.
                return null;
            }
            return null;
        }

        // Diagnostic only. Query Unity's real raycaster, without sending events or changing inventory.
        internal static void CheckSurface(int n,RectTransform surface)
        {
            if (EventSystem.current==null) return;
            var r=surface.rect;
            var passed=0;
            for (int i=0;i<5;i++)
            {
                Vector2 local=r.center;
                if (i==1 || i==2) local.x+=(i==1?-1:1)*r.width*.35f;
                if (i==3 || i==4) local.y+=(i==3?-1:1)*r.height*.35f;
                var match=Resolve(RectTransformUtility.WorldToScreenPoint(null,surface.TransformPoint(local)),null);
                if (match.HasValue && match.Value.Index==n && match.Value.Target==Target.Pan) passed++;
                else Debug.Log($"[CookingWall] blocked sample={i} hits="+string.Join(",",Hits.Take(5).Select(h=>h.gameObject.name)));
            }
            int pickups=0;
            var pot=Wok(n);
            if (pot!=null)
            {
                // Same lookup the game performs on mouse-down. No clicks are sent.
                for (int row=-2;row<=2;row++)
                for (int column=-2;column<=2;column++)
                {
                    var sample=r.center+new Vector2(column*30,row*30);
                    var point=RectTransformUtility.WorldToScreenPoint(null,surface.TransformPoint(sample));
                    if (ReferenceEquals(RenderHandler.RaycastElement<GameItemElement>(point,null),pot)) pickups++;
                }
            }
            Debug.Log($"[CookingWall] stove={n+1} mounted={pot!=null} raycasts={passed}/5 pickup={pickups}/25");
        }

#if COOKING_ROOM_LAB && COOKING_PLAYTEST
        internal static void BenchSample(GameItem item) => Apply(item,0,false);
#endif
        internal static void Apply(GameItem item,int n,bool reverse)
        {
            if (KitchenDropTargets.Pinned(item) || (Wok(n) is { } panItem && KitchenDropTargets.LockedPan(panItem)))
            { ReportAt(n,"请先解除固定"); return; }
            if (!KitchenDropTargets.CanTake(item) || !wall.CanHeat(n) || Stove(n) is not { } stove)
            { ReportAt(n,"只能使用可取出的自有物品"); return; }
            if (Wok(n) is not { } wok)
            {
                bool mounted=CookingGameplay.Mount(stove,item);
                Debug.Log($"[KitchenDrag] mount stove={n+1} item={item.identifier} success={mounted}");
                if (mounted) nextRead=0;
                if (!mounted) ReportAt(n,item.identifier==CookingGameplay.SteamerId?"请先放炖锅或煮锅":CookingGameplay.IsWok(item) ? "锅未放入，请检查锅位" : "请先放锅");
                return;
            }
            if (ReferenceEquals(item,wok)) return;
            if (!CookingGameplay.TryGetPan(wok,out var pan))
            { ReportAt(n,"锅内记录无法读取"); return; }
            if (pan.IsCovered && CookingGameplay.Basket(wok)==null)
            { ReportAt(n,"请先取下锅盖"); return; }
            if (CookingGameplay.IsPlateSource(item))
            {
                CookingGameplay.TryFinish(wok,false,item,out var text);
                ReportAt(n,text);
                return;
            }
            string id=item.identifier;
            bool done=CookingGameplay.DropWithFeedback(wok,item,out var failure,reverse,lifted:CookingGameplay.IsWok(item),brief:true);
            Debug.Log($"[KitchenDrag] add stove={n+1} item={id} success={done}");
            if (!done)
                ReportAt(n,failure);
            else if (id==CookingGameplay.BoardId)
                ReportAt(n,CookingGameplay.BoardResult(item));
            else if (id==CookingGameplay.SpatulaId)
                ReportAt(n,CookingGameplay.StirResult(pan,reverse));
            else if (id==CookingGameplay.LadleId)
                ReportAt(n,"已舀到碗里。");
        }
    }
}
#endif


