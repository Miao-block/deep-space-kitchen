#if COOKING_WALL
using HarmonyLib;
using ProbablyStolenCooking.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static MarketScreen? shopping;
    private static StoreDoor? doorClick;
    private static bool nativeTrip;
    private static int shelfPage;
    private static TMP_Text? pageText;
    private static readonly Dictionary<Transform,CanvasGroup> marketMasks=new();
    internal static bool MarketActive=>shopping!=null;
    private static bool MarketHandsFree()=>!Dragging && ItemMultiSelectHandler.current?.IsGroupDragging!=true &&
        !DoughCapture.Busy && movingParts.Count==0 && !KitchenInput.Covered;
    private static bool MarketDoorReady()=>
        !receiving && !InKitchen && root!=null && market!=null && owner is { } store &&
        MarketAtRest(store) && AtShop() && MarketHandsFree() && !HealthData.IsSeriouslyWounded() &&
        !StartingPerkContent.IsAgoraphobiaResting() &&
        StoreStation.Instance?.storeEventManager?.IsEventActive("crackdown")==false &&
        MapUIManager.Instance?.IsShowingGoOutsideConfirm()!=true;

    // Only the shop's physical door can give this one-shot capability. Neither
    // the phone nor a second copy of a button can open a route into the market.
    internal static bool TryOpenMarket()
    {
        if(doorClick==null || shopping!=null || !MarketDoorReady())return false;
        var trip=shopping=new MarketScreen(doorClick,owner!,market!);
        try
        {
            MaskShopWindows();
            trip.Open();
            return true;
        }
        catch(Exception e)
        {
            Debug.LogError("[CookingMarket] opening: "+e);
            CloseMarket();
            return false;
        }
    }
    internal static void CloseMarket()
    {
        var old=shopping;
        shopping=null;
        foreach(var pair in marketMasks)
        {
            CanvasGroup? group=pair.Value;
            RestoreMask(ref group);
        }
        marketMasks.Clear();
        old?.Dispose();
    }

    private static void MaskShopWindows()
    {
        // Native raycasters can look through plain Images. Mask only live
        // counter windows and interactables. Never reparent a player's window.
        void Mask(Transform? target)
        {
            if(target==null || root==null || root.IsChildOf(target) || marketMasks.ContainsKey(target))return;
            CanvasGroup? created=null;
            MaskForKitchen(target,ref created);
            if(created!=null)marketMasks.Add(target,created);
        }
        var store=EmporiumEntry.Instance;
        Mask(store.storeInteractables?.transform);
        Mask(StoreUIManager.Instance?.worldInteractCanvas?.transform);
        Mask(inventory);
        Mask(expansionArrow);
        if(WindowsHandler.current is { } windows)
            foreach(var window in windows.visibleWindows)Mask(window?.rectTransform);
    }

    internal static void MarketTick()
    {
        if(owner==null || receiving || awaitingInventory)return;
        try
        {
            if(shopping is { } trip)
            {
                // Holding our own drag image, a modal or a momentary pause is
                // only an input barrier. Never throw away an uncommitted cart.
                if(!trip.Current || !MarketAtRest(owner) || InKitchen){CloseMarket();return;}
                MaskShopWindows();
                if(MarketHandsFree())trip.ReadKeys();
                return;
            }
            if(market==null && marketRaw==null && !string.IsNullOrWhiteSpace(owner.runID) &&
                ShelfCount==0 && !owner.ModData().ContainsKey(MarketKey))
                market=new MarketLedger{ Run=owner.runID };
            if(market!=null && marketReceiptDay!=StoreStation.GetDayCounter() && MarketHandsFree())
                ReceiveMarketDay(owner);
        }
        catch(Exception e)
        {
            CloseMarket();
            Debug.LogError("[CookingMarket] visit: "+e);
        }
    }

    private static void OrdinaryOuting(StoreDoor door)
    {
        if(door==null || !MarketDoorReady() || shopping?.Current!=true)return;
        CloseMarket();
        nativeTrip=true;
        try{door.OnClick();}
        finally{nativeTrip=false;}
    }
    [HarmonyPatch(typeof(StoreDoor),nameof(StoreDoor.OnClick))]
    private static class MarketDoorEntry
    {
        private static bool Prefix(StoreDoor __instance)
        {
            if(nativeTrip)return true;
            if(MarketActive || receiving)return false;
            doorClick=__instance;
            try
            {
                if(!TryOpenMarket())return true;
                return false;
            }
            finally{doorClick=null;}
        }
    }
    [HarmonyPatch(typeof(StoreDoor),nameof(StoreDoor.GetTooltip))]
    private static class MarketDoorHint
    {
        private static void Postfix(ref string __result)
        {
            if(!MarketActive && MarketDoorReady())
                __result=owner!.storeState==PlayerStore.StoreState.CLOSED && owner.isAfterhoursIntroduced &&
                    owner.visitLeftTonight>0?"前往食品集散层 / 夜间外出":"前往食品集散层";
        }
    }
    [HarmonyPatch(typeof(StoreShutterButton),nameof(StoreShutterButton.OnClick))]
    private static class ShopShutter
    {
        private static bool Prefix()=>!MarketActive && !receiving;
    }
    [HarmonyPatch(typeof(MapUIManager),nameof(MapUIManager.Sleep))]
    private static class ShopSleep
    {
        private static bool Prefix()=>!MarketActive && !receiving;
    }
    [HarmonyPatch(typeof(ItemMultiSelectHandler),"IsPointerOverDragSurface")]
    private static class MarketPointerGate
    {
        private static void Postfix(ref bool __result){if(MarketActive)__result=true;}
    }
    [HarmonyPatch(typeof(StoreUIManager),"CloseTopmostEscapeTarget")]
    private static class LeaveMarket
    {
        private static bool Prepare()=>AccessTools.DeclaredMethod(typeof(StoreUIManager),"CloseTopmostEscapeTarget",
            Type.EmptyTypes)?.ReturnType==typeof(bool);
        private static bool Prefix(ref bool __result)
        {
            if(!MarketActive || KitchenInput.Covered)return true;
            if(!receiving)shopping?.Back();
            __result=true;return false;
        }
    }

    internal static bool OpenMarketWarehouse(int index)
    {
        if(index<0 || index>=ShelfCount || !InKitchen || MarketActive || receiving || !FixtureClickAllowed())return false;
        var bay=EnsureMarketShelf(index);
        if(bay.Window.IsVisible())bay.Window.Hide();
        else
        {
            bay.Window.Validate();
            bay.Window.Show();
        }
        return true;
    }

    private static void BuildMarketShelves()
    {
        int pages=ShelfCount;
        if(pages==0 || root==null)return;
        shelfPage=Math.Min(shelfPage,pages-1);
        // Cabinet under the shared tray, above the return arrow and waste bin.
        void UpdatePage()
        {
            if(pageText==null)return;
            pageText.text=$"食品仓 {shelfPage+1}/{pages}";
        }
        void Key(string name,string text,int x,int w,Action click,string hint)
        {
            var button=Art(name,x,880,w,54,click);
            button.color=new Color32(65,53,44,248);
            button.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText=hint;
            var caption=Label(text,x,880,w,54,21);
            if(name=="_marketShelf")pageText=caption;
        }
        Key("_marketPrev","<",40,48,()=>{shelfPage=(shelfPage+pages-1)%pages;UpdatePage();},"上一架");
        Key("_marketShelf","",92,184,()=>OpenMarketWarehouse(shelfPage),
            "打开或收起这架货物。每架都能单独拖动，也可同时打开多架。");
        Key("_marketNext",">",280,48,()=>{shelfPage=(shelfPage+1)%pages;UpdatePage();},"下一架");
        UpdatePage();
    }
}
#endif
