#if COOKING_WALL
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyStolenCooking.Integration;

// Legacy Input reports only the final pointer position when both edges land in
// one frame. Unity's event queue may still contain the actual press position.
internal sealed class KitchenPointerEvents : MonoBehaviour
{
    private static int pressFrame=-1;
    private static Vector2 start;
    private static Transform? pressView;
    // Only remember a release the active handler actually received with no
    // press to finish. A quick second click must not replay the previous drag.
    private static ItemMouseDragHandler? earlyUp;
    private sealed class Gesture
    {
        internal readonly int Frame=Time.frameCount;
        internal readonly ItemMouseDragHandler Handler;
        internal readonly GameItemElement Item;
        internal readonly GameInventory Origin;
        internal readonly Transform View;
        internal bool MissedUp;
        internal bool DeferOneFrame;
        internal Vector3 ReleasePoint;
        internal Gesture(ItemMouseDragHandler handler,GameItemElement item,GameInventory origin,Transform view)
        {
            Handler=handler; Item=item; Origin=origin; View=view;
            MissedUp=ReferenceEquals(handler,earlyUp);
        }
    }
    private static Gesture? gesture;

    private void OnGUI()
    {
        if (KitchenInput.Overridden) return;
        var e=Event.current;
        if (e.button!=0 || e.rawType!=EventType.MouseDown || !WallPreview.SamePressView(transform)) return;
        pressFrame=-1;
        earlyUp=null;
        gesture=null;
        if (!WallPreview.TrackFastDrag || !Application.isFocused || KitchenInput.Covered || DoughCapture.Busy) return;
        pressView=transform;
        pressFrame=Time.frameCount;
        start=new Vector2(e.mousePosition.x,Screen.height-e.mousePosition.y);
        if (((Vector2)KitchenInput.Position-start).sqrMagnitude>=144)
            Debug.Log($"[KitchenDrag] queued press frame={pressFrame} from={start} now={KitchenInput.Position}");
    }

    // When the pointer has already travelled by the time the host polls Input,
    // correct its press position. The host still drives drag, cancel and release.
    [HarmonyLib.HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventPress")]
    private static class RestorePress
    {
        [HarmonyLib.HarmonyPriority(HarmonyLib.Priority.Last)]
        private static void Postfix(ItemMouseDragHandler __instance,ISet<KeyCode> __0,
            ref GameItemElement? ___currentItem, KeyCode ___lastMouseClickedKey, ref Vector3 ___lastMouseClickedPosition)
        {
            if (pressFrame!=Time.frameCount || !WallPreview.SamePressView(pressView) ||
                __instance.key!=KeyCode.Mouse0 || ItemPinHelper.BlocksClicks ||
                ___lastMouseClickedKey!=KeyCode.Mouse0 ||
                !__0.Contains(KeyCode.Mouse0) || !KitchenInput.GetMouseButtonDown(0) ||
                __instance.IsDraggingItem || ((Vector2)KitchenInput.Position-start).sqrMagnitude<144) return;
            pressFrame=-1;
            var src=WallPreview.QuickSource(start);
            if (src==null) return;
            ___currentItem=src;
            ___lastMouseClickedPosition=start;
            if (src.parentInventory is GameInventory origin && pressView!=null)
                gesture=new Gesture(__instance,src,origin,pressView);
            Debug.Log($"[KitchenDrag] press {src.identifier} from={start} origin={src.parentInventory?.identifier} earlyUp={gesture?.MissedUp}");
        }
    }

    // InputActionManager polls Release, Press, MouseMove, Update, in that
    // order. The final Update would cancel a drag if the key is no longer held.
    [HarmonyLib.HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventRelease")]
    private static class ObserveRelease
    {
        [HarmonyLib.HarmonyPriority(HarmonyLib.Priority.First+1)]
        private static void Prefix(ItemMouseDragHandler __instance,ISet<KeyCode> __0,KeyCode ___lastMouseClickedKey,
            GameInventory? ___lastInventory,GameItem? ___lastItem,out Gesture? __state)
        {
            __state=null;
            if (!__0.Contains(KeyCode.Mouse0)) return;
            if (pressFrame==Time.frameCount && __instance.key==KeyCode.Mouse0 &&
                ___lastMouseClickedKey==KeyCode.None && !__instance.IsDraggingItem &&
                __instance.GetCurrentItem()==null && KitchenInput.GetMouseButtonUp(0) && KitchenInput.GetMouseButtonDown(0))
                earlyUp=__instance;
            if (gesture is not { } g || !ReferenceEquals(g.Handler,__instance)) return;
            gesture=null;
            if (___lastMouseClickedKey!=KeyCode.Mouse0 || !ReferenceEquals(__instance.GetCurrentItem(),g.Item) ||
                g.Item.IsDestroyed()) return;
            __state=g;
            var ghost=__instance.IsDraggingItem && g.Item.fakeRotator?.rectTransform!=null
                ? g.Item.GetFakeRotatorCenteredPosition().ToString() : "-";
            Debug.Log($"[KitchenDrag] drop pressFrame={g.Frame} frame={Time.frameCount} item={g.Item.identifier} drag={__instance.IsDraggingItem} mouse={KitchenInput.Position} ghost={ghost} grid={___lastInventory?.identifier} over={___lastItem?.identifier}");
        }

        [HarmonyLib.HarmonyPriority(HarmonyLib.Priority.Last)]
        private static void Postfix(Gesture? __state)
        {
            if (__state is not { } g) return;
            var destination=g.Item.IsDestroyed() ? "consumed" : g.Item.parentInventory?.identifier ?? "-";
            Debug.Log($"[KitchenDrag] drop result pressFrame={g.Frame} from={g.Origin.identifier} to={destination}");
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventUpdate")]
    private static class FinishFastDrag
    {
        private static void Prefix(ItemMouseDragHandler __instance,KeyCode ___lastMouseClickedKey)
        {
            if (gesture is not { MissedUp:true } g || !ReferenceEquals(g.Handler,__instance)) return;
            g.MissedUp=false;
            // Sometimes Unity reports down, up AND held together. The next
            // Update clears held without emitting another release. Remember
            // only this one ambiguous frame, never a later drag or new click.
            bool edge=KitchenInput.GetMouseButtonUp(0) && KitchenInput.GetMouseButtonDown(0);
            bool held=KitchenInput.GetMouseButton(0) || KitchenInput.LeftKey;
            bool validFrame=g.DeferOneFrame
                ? Time.frameCount==g.Frame+1 && !KitchenInput.GetMouseButtonDown(0) &&
                  !KitchenInput.GetMouseButtonUp(0) && !held && KitchenInput.Position.Equals(g.ReleasePoint)
                : g.Frame==Time.frameCount && edge;
            if (!validFrame || !Application.isFocused || KitchenInput.Covered || DoughCapture.Busy ||
                !WallPreview.SamePressView(g.View) || EventSystem.current==null ||
                !ReferenceEquals(ItemMouseDragHandler.current,__instance) || __instance.key!=KeyCode.Mouse0 ||
                ___lastMouseClickedKey!=KeyCode.Mouse0 || !__instance.IsDraggingItem ||
                !ReferenceEquals(__instance.GetCurrentItem(),g.Item) || g.Item.IsDestroyed() ||
                g.Item.rectTransform==null || !ReferenceEquals(g.Item.parentInventory,g.Origin) ||
                !g.Origin.childItems.Contains(g.Item) || g.Origin.IsRemoveLocked() ||
                ItemPinHelper.BlocksClicks || ItemPinHelper.IsPinMode || ItemPinHelper.IsPinned(g.Item))
            {
                Debug.Log($"[KitchenDrag] early up skipped pressFrame={g.Frame} drag={__instance.IsDraggingItem} held={KitchenInput.GetMouseButton(0)}");
                return;
            }
            if (held)
            {
                g.DeferOneFrame=true;
                g.MissedUp=true;
                g.ReleasePoint=KitchenInput.Position;
                Debug.Log($"[KitchenDrag] awaiting clear pressFrame={g.Frame} point={g.ReleasePoint}");
                return;
            }
            // Re-enter this handler only. Native permissions, kitchen drop
            // handling, slot selection, failed drops and payment are unmodified.
            Debug.Log($"[KitchenDrag] finish early up pressFrame={g.Frame} item={g.Item.identifier}");
            __instance.UpdateRelease(new HashSet<KeyCode>{KeyCode.Mouse0});
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventReset")]
    private static class ClearGesture
    {
        private static void Prefix(ItemMouseDragHandler __instance)
        {
            if (gesture is not { } g || !ReferenceEquals(g.Handler,__instance)) return;
            gesture=null;
            Debug.Log($"[KitchenDrag] reset without drop pressFrame={g.Frame} frame={Time.frameCount} drag={__instance.IsDraggingItem}");
        }
    }
}

internal static partial class WallPreview
{
    internal static bool TrackFastDrag => ready && !failed && movingParts.Count==0;
    // The normal kitchen root is removed on leaving the pawnshop. Jackson's
    // store reuses the native front and back counters but has no kitchen root.
    private static KitchenPointerEvents? inventorPress;
    private static bool AtInventorCounter() => owner!=null && PlayerStore.HasInstance &&
        ReferenceEquals(owner,PlayerStore.Instance) && owner.playerLocation==PlayerStore.PlayerLocation.INVENTOR &&
        jacksonOffer!=null && EmporiumEntry.Instance!=null;

    [HarmonyLib.HarmonyPatch(typeof(DrJacksonLocation),nameof(DrJacksonLocation.Arrive))]
    private static class ListenAtInventor
    {
        private static void Postfix()
        {
            if (!AtInventorCounter() || inventorPress!=null) return;
            var host=EmporiumEntry.Instance.frontInvWindow?.rectTransform;
            if (host!=null) inventorPress=host.gameObject.AddComponent<KitchenPointerEvents>();
        }
    }

    [HarmonyLib.HarmonyPatch(typeof(DrJacksonLocation),nameof(DrJacksonLocation.Leave))]
    private static class StopAtInventor
    {
        private static void Prefix()
        {
            if (inventorPress==null) return;
            inventorPress.enabled=false;
            UnityEngine.Object.Destroy(inventorPress);
            inventorPress=null;
        }
    }

    internal static bool SamePressView(Transform? view) => view!=null && TrackFastDrag &&
        (AtInventorCounter() ? inventorPress!=null && view==inventorPress.transform : view==root);

    // Only recognize unowned merchandise in one of the two live trade grids.
    // Selecting a product for purchase does not change who owns it. Dragging
    // it back therefore takes exactly the same path. Native StartDrag and
    // EndDrag retain all permission, placement and payment decisions.
    private static bool CurrentOffer(GameItemElement item,GameInventory inv)
    {
        var shop=EmporiumEntry.Instance;
        if (!ReferenceEquals(inv,shop.frontInvinvElement) && !ReferenceEquals(inv,shop.backInvinvElement))
            return false;
        if (owner==null || !PlayerStore.HasInstance || !ReferenceEquals(owner,PlayerStore.Instance) ||
            GeneralHelper.IsItemOwned(item) || !owner.isClientArrived ||
            owner.currentClientInstance?.GetClientBlueprint() is not { } client || client.isBusinessComplete)
            return false;
        if (AtInventorCounter())
            return ReferenceEquals(item,jacksonOffer) && item.identifier==CookingGameplay.StoveId &&
                client.identifier=="inventor" && client.clientIntent==StoreClient.ClientIntent.SELLNBUY;
        return !InKitchen && owner.playerLocation==PlayerStore.PlayerLocation.IN_STORE &&
            client.isIntroduced && client.clientIntent==StoreClient.ClientIntent.SELL &&
            CookingGameplay.SuppliesProduct(client,item.identifier);
    }

    // Only fill in a lost press. The original handler alone chooses the
    // destination, tests grid occupancy and resolves a cancellation or sale.
    private static bool QuickKitchenItem(GameItemElement item,GameInventory inv)
    {
        var shop=EmporiumEntry.Instance;
        bool offer=!GeneralHelper.IsItemEffectivelyOwned(item);
        if (offer)
        {
            if (!CurrentOffer(item,inv)) return false;
        }
        else if (AtInventorCounter()) return false;
        else if (inv is GameSlotInventory slot)
        {
            // Old portable stoves can be saved with a pan still in the socket.
            // The player must be able to remove it before installing K02.
            if (!CookingGameplay.InVisiblePotSocket(item,slot)) return false;
        }
        else if (InKitchen || (!ReferenceEquals(inv,shop.invElement) && !ReferenceEquals(inv,shop.backInvinvElement)
            && !ReferenceEquals(inv,shop.showcaseElement))) return false;

        // Match ModSourceHelper's factory lookup without instantiating a
        // blueprint. A similarly named item from another mod is not ours.
        if (DirectoryMaster.GetFactory<GameItem>(item.identifier)?.Method.DeclaringType?.Assembly
            != typeof(ModEntry).Assembly) return false;
        if (ItemPinHelper.IsPinMode || ItemPinHelper.IsPinned(item) || !inv.childItems.Contains(item) ||
            inv.IsRemoveLocked() || !item.MayRemove() || (offer && item.MaxNumRemove()<1)) return false;
        var dialog=DialogUIManager.Instance;
        var phone=PhoneUIManager.Instance;
        return (dialog==null || (dialog.GetCurrentDialog()==null && !dialog.HasPausedConversation)) &&
            (phone==null || phone.phonePanel==null || !phone.phonePanel.activeInHierarchy);
    }
    private static bool QuickReady() => TrackFastDrag && !Dragging && !KitchenInput.Covered && !DoughCapture.Busy &&
        (AtInventorCounter() || AtShop()) && EventSystem.current!=null && Application.isFocused;
    internal static GameItemElement? QuickSource(Vector2 point)
    {
        if(!QuickReady()) return null;
        if(RoomDrop.Resolve(point,null) is { Target:Target.Pan } zone && InKitchen && !AtInventorCounter())
            return Wok(zone.Index) is GameItemElement wok && GeneralHelper.IsItemEffectivelyOwned(wok) ? wok : null;
        var item=RenderHandler.RaycastElement<GameItemElement>(point,null);
        if(item?.parentInventory is not GameInventory inv) return null;
        if(item.IsDestroyed() || item.rectTransform==null || !item.rectTransform.gameObject.activeInHierarchy ||
            Hits.Count==0 || !Hits[0].gameObject.transform.IsChildOf(item.rectTransform)) return null;
        if(AtInventorCounter() || inv is GameSlotInventory || !InKitchen && !ReferenceEquals(inv,pass?.Grid))
            return QuickKitchenItem(item,inv) ? item : null;
        if(inv is not GameGridInventory || !GeneralHelper.IsItemEffectivelyOwned(item)) return null;
        // Cold storage is a native grid shown inside the door. Its contents
        // also need press recovery when a quick drop crosses to a hotplate.
        if(fridge != null && ReferenceEquals(inv,fridge.Grid))
            return fridge.Window.IsVisible() && wall.Has(Fixture.Fridge) ? item : null;
        if (hoodRail != null && ReferenceEquals(inv,hoodRail.Grid))
            return hoodRail.Window.IsVisible() && wall.Has(Fixture.Hood) ? item : null;
        if(!ReferenceEquals(inv,bench?.Grid) && !ReferenceEquals(inv,pass?.Grid) &&
            !ReferenceEquals(inv,waste?.Grid) && !ReferenceEquals(inv,pickup?.Grid) && !ReferenceEquals(inv,rack?.Grid) && !ReferenceEquals(inv,EmporiumEntry.Instance.invElement)) return null;
        return item;
    }
}

internal static partial class CookingGameplay
{
    internal static bool SuppliesProduct(StoreClient client,string id) =>
        client.sourceModId==ModEntry.Id && Routes.Any(route=>client.identifier==ModEntry.Id+".supplier."+route.Key &&
            (route.Loads.Any(batch=>batch.Items.Contains(id)) || route.Key=="salvage" && id==MortuaryCargoId));

    internal static bool InVisiblePotSocket(GameItem item,GameSlotInventory slot) =>
        IsWok(item) && ReferenceEquals(slot.childItem,item) &&
        slot.GetParentItem() is { } machine && machine.contentWindow?.IsVisible()==true &&
        GeneralHelper.IsItemEffectivelyOwned(machine) &&
        ((machine.identifier==PackagerId && packagers.TryGetValue(machine,out var realSlot) &&
          ReferenceEquals(realSlot,slot)) ||
         (machine.identifier==StoveId && ReferenceEquals(NativeMount(machine),slot)));
}
#endif
