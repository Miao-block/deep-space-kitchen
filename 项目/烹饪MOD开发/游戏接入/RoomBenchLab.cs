#if COOKING_ROOM_LAB && COOKING_WALL && COOKING_PLAYTEST
using UnityEngine;
namespace ProbablyStolenCooking.Integration;

// Built only with CookingRoomLab=true. Exercise the same post-raycast dispatch
// as a drop, with fresh items from this session's F8 delivery. No simulated input.
internal static partial class WallPreview
{
    private static readonly Dictionary<int,GameItem> testDelivery=new();
    private static (int width,int height,FullScreenMode mode)? previousSize;
    private static void TestViewport()
    {
        if (!Input.GetKeyDown(KeyCode.F5)) return;
        if (previousSize is { } old)
        {
            Screen.SetResolution(old.width,old.height,old.mode);
            previousSize=null;
        }
        else
        {
            previousSize=(Screen.width,Screen.height,Screen.fullScreenMode);
            Debug.Log($"[KitchenLab] viewport {previousSize}");
            Screen.SetResolution(1280,720,FullScreenMode.Windowed);
        }
    }
    // Passive trace for fast pointer releases. Does not change the mouse, input manager, or inventories.
    internal static void TracePointer()
    {
        TestViewport();
        if (!InKitchen || !ready) return;
        bool down=KitchenInput.GetMouseButtonDown(0), up=KitchenInput.GetMouseButtonUp(0);
        if (!down && !up && !KitchenInput.GetMouseButton(0)) return;
        var drag=ItemMouseDragHandler.current;
        var xy=KitchenInput.Position;
        var hit=RenderHandler.RaycastElement<GameItemElement>(xy,null);
        var food=Wok(0);
        var state=food!=null && CookingGameplay.TryGetPan(food,out var pan)
            ? $"{food.identifier}/{pan.Ingredients.Count}/{pan.Seasonings.Count}/{pan.LiquidMicroliters}/{pan.Heat}" : "empty";
        Debug.Log($"[KitchenPointer] frame={Time.frameCount} down={down} up={up} at={xy} hit={hit?.identifier} drag={drag?.IsDraggingItem} hand={drag?.GetCurrentItem()?.identifier} hob={state}");
    }
    internal static void TrackNewKit(int index,GameItem item)
    {
        if (ReceivingInKitchen && ReferenceEquals(item.parentInventory,bench!.Grid)) testDelivery[index]=item;
    }
    internal static void InspectDelivery()
    {
        if (!ReceivingInKitchen || !InKitchen || movingParts.Count>0 || Dragging || !AtShop()) return;
        CheckKitchenComponents();
        if(Wok(0)!=null) return;
        foreach(int i in new[]{0,4,6,8})
        {
            if (!testDelivery.TryGetValue(i,out var item) || !ReferenceEquals(item.parentInventory,bench!.Grid)) return;
            RoomDrop.BenchSample(item);
            Debug.Log($"[KitchenLab] index={i} pot={Wok(0)?.identifier} onBench={ReferenceEquals(item.parentInventory,bench.Grid)}");
            if(!ReferenceEquals(Wok(0),testDelivery[0])) return;
        }
        Details(0);
    }
}
#endif
