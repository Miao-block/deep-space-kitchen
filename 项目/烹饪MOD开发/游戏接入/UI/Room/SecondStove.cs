#if COOKING_WALL
using HarmonyLib;
using UnityEngine;
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string CoreKey = PrefixKey+"k02_issued";

    // The fixed K01 and restored K02 are stove items too. Don't count K01 as
    // the one portable unit, or a shop will never be offered a second burner.
    internal static bool SecondCoreIssued() => CoreBlockReason(out _)!=null;

    private static string? CoreBlockReason(out GameItem? loose)
    {
        loose=null;
        if (!ready) return "room-not-ready";
        if (owner==null || !ReferenceEquals(owner,PlayerStore.Instance)) return "store-mismatch";
        if (KitchenTier(owner)<3) return "tier-locked";
        if (wall.Has(Fixture.SecondStove)) return "installed";
        if (owner.ModData().ContainsKey(CoreKey)) return "already-issued";
        loose=CookingGameplay.FindLooseCore(Stove(0),Stove(1),
            owner.playerLocation==PlayerStore.PlayerLocation.INVENTOR);
        return loose==null ? null : "owned-portable";
    }

    private static string CoreDetails(GameItem item) =>
        $"id={item.uniqueId} size={item.shape.width}x{item.shape.height}";

    internal static void MarkSecondCoreIssued()
    {
        owner!.ModData()[CoreKey]="1";
        dirty=true;
    }

    private sealed class CoreHintOnHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler
    {
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
        {
            var hint = GetComponent<CustomUITooltipTrigger>();
            if (hint != null) hint.tooltipText = SecondCoreHint();
        }
    }

    private static string SecondCoreHint()
    {
        const string title = "K02 空灶位\n";
        var core = AwaitingPickup ? pickup!.Grid.childItems[0] :
            CookingGameplay.FindLooseCore(Stove(0), Stove(1), owner?.playerLocation == PlayerStore.PlayerLocation.INVENTOR);
        if (core != null)
        {
            string location = AwaitingPickup ? "灶芯在下方提货格。 " : "已有可移动灶芯。 ";
            if (!wall.Has(Fixture.Hood)) return title + location + $"先拨 {Repairs.Phone} 改造排风。";
            if (CookingGameplay.NativeMount(core)?.childItem != null) return title + location + "先卸下锅具，再把灶芯拖到这里。";
            return title + location + "把空灶芯拖到这里安装。";
        }
        if (owner?.ModData().ContainsKey(CoreKey) == true) return title + "灶芯已发售，请检查收货位置。";
        if (KitchenTier(owner) < 3) return title + "先通过协会考核取得高级厨师证（III级）。";
        return title + $"打烊后到杰克逊博士的店里买灶芯。{Repairs.CorePrice} 信用点起。";
    }

    // Both normal and special stock invoke this hook while stocking ahead.
    // The argument is the list of OWNED goods, never append merchandise to it.
    // The inventor also visits the player by day. Keep this sale in his shop.
    private static GameItem? jacksonOffer;
    private static long lastCoreQuote;
    [HarmonyPatch(typeof(DrJacksonLocation),nameof(DrJacksonLocation.Arrive))]
    private static class CoreShopArrival
    {
        private static void Postfix()
        {
            var store=PlayerStore.Instance;
            Debug.Log($"[KitchenK02] arrive location={store.playerLocation} ready={ready} cash={store.GetCash()} offered={jacksonOffer!=null}");
        }
    }

    internal static void OfferJacksonCore(List<GameItem> owned)
    {
        var store=PlayerStore.Instance;
        if (store==null || store.playerLocation!=PlayerStore.PlayerLocation.INVENTOR) return;
        if (CoreBlockReason(out var loose) is { } reason)
        {
            Debug.Log($"[KitchenK02] stock skip={reason}"+(loose==null ? "" : " "+CoreDetails(loose)));
            return;
        }
        if (jacksonOffer!=null)
        {
            Debug.Log("[KitchenK02] stock skip=already-offered");
            return;
        }

        var part=ModHelper.SpawnItem(CookingGameplay.StoveId);
        if (part==null)
        {
            Debug.LogWarning("[KitchenK02] stock failed=spawn");
            return;
        }
        part.SetValue(Repairs.CorePrice);
        part.unitBaseValue=Repairs.CorePrice;
        // The vanilla shop owns placement, overflow pages, checkout and payment.
        if (!store.TryAddDirectSellingItemToTable(part,false,false,false,0))
        {
            Debug.LogWarning("[KitchenK02] stock failed=placement");
            return;
        }
        jacksonOffer=part;
        lastCoreQuote=Repairs.CorePrice;
        Debug.Log($"[KitchenK02] stock offered {CoreDetails(part)} floor={Repairs.CorePrice}");
    }

    // The same value feeds the quote, affordability check and debit. Markups
    // still apply. Never alter the price of the K01 fixture or a player's gear.
    [HarmonyPatch(typeof(GameItem),nameof(GameItem.GetNegociatedValue))]
    private static class CoreQuote
    {
        private static void Postfix(GameItem __instance,ref long __result)
        {
            if (!ReferenceEquals(__instance,jacksonOffer)) return;
            if (__result<Repairs.CorePrice) __result=Repairs.CorePrice;
            lastCoreQuote=__result;
        }
    }

    private static void CheckCorePurchase(PlayerStore store,string source)
    {
        if (jacksonOffer is not { } item || !ready || !ReferenceEquals(store,owner) ||
            !ReferenceEquals(store,PlayerStore.Instance) || item is GameItemElement view && view.IsDestroyed() ||
            !GeneralHelper.IsItemOwned(item)) return;
        MarkSecondCoreIssued();
        purchasedCore=item;
        jacksonOffer=null;
        Debug.Log($"[KitchenK02] purchased {CoreDetails(item)} via={source} quote={lastCoreQuote} issued=1");
    }

    [HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.OnItemBought))]
    private static class CoreSale
    {
        private static void Postfix(PlayerStore __instance,GameItem __0)
        {
            if (ReferenceEquals(jacksonOffer,__0)) CheckCorePurchase(__instance,"single");
        }
    }

    // BuyAll sets ownership directly, without invoking OnItemBought.
    [HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.BuyAllItemFromTable))]
    private static class CoreBatchSale
    {
        private static void Postfix(PlayerStore __instance) => CheckCorePurchase(__instance,"batch");
    }

    [HarmonyPatch(typeof(DrJacksonLocation),nameof(DrJacksonLocation.Leave))]
    private static class CoreShopLeft
    {
        private static void Prefix()
        {
            var store=PlayerStore.Instance;
            CheckCorePurchase(store,"leave");
            deliveringCore=purchasedCore;
            if (jacksonOffer is not { } item) return;
            jacksonOffer=null;
            int cash=store.GetCash();
            string reason=item is GameItemElement view && view.IsDestroyed() ? "removed" :
                !ready || !ReferenceEquals(store,owner) ? "store-changed" :
                cash<lastCoreQuote ? "insufficient-funds" : "not-purchased";
            Debug.Log($"[KitchenK02] leave unsold={reason} cash={cash} lastQuote={lastCoreQuote}");
        }

        // Keep the overflow hook confined to this call, including exceptions.
        private static void Finalizer() => purchasedCore=deliveringCore=null;
    }

    private static void InstallSecondCore(GameItem item)
    {
        if (item.identifier!=CookingGameplay.StoveId || item.unitCount!=1 || item.parentInventory==null ||
            item.parentInventory.IsRemoveLocked() || !item.parentInventory.childItems.Contains(item) ||
            ItemPinHelper.IsPinned(item) || !item.MayRemove() || item.MaxNumRemove()<1 ||
            (AwaitingPickup && !ReferenceEquals(item.parentInventory,pickup!.Grid)) ||
            !GeneralHelper.IsItemEffectivelyOwned(item) || ReferenceEquals(item,Stove(0)) ||
            CookingGameplay.NativeMount(item) is not { childItem:null } ||
            mounts[1] is not { } seat || seat.Grid.childItems.Count!=0) return;
        wall.TryInstall(Fixture.SecondStove,next =>
        {
            // Transfer the actual item. A stale drop cannot create another stove.
            if (!CookingGameplay.BindBurner(item) || !CookingGameplay.RoomMove(item,seat.Grid)) return false;
            if (item.contentWindow?.IsVisible()==true) item.contentWindow.Hide();
            CookingGameplay.ResetCoreHeat(item);
            owner!.ModData()[PrefixKey+"installed"]=((int)next).ToString();
            MarkSecondCoreIssued();
            Debug.Log("[KitchenK02] installed "+CoreDetails(item));
            return true;
        });
    }
}

internal static partial class CookingGameplay
{
    internal static GameItem? FindLooseCore(GameItem? first,GameItem? second,bool atJackson)
    {
        bool Portable(GameItem i) => i.identifier==StoveId &&
            !ReferenceEquals(i,first) && !ReferenceEquals(i,second);
        if (OwnedItems().FirstOrDefault(Portable) is { } item) return item;
        // Arrive parks the home counter before firing the inventory hook.
        // EmporiumEntry.GetAllItems does not include that temporary grid.
        if (!atJackson || EmporiumEntry.Instance?.backInvinvElementCounter is not { } counter ||
            counter.childItems.Count==0) return null;
        var parked=new List<GameItem>();
        GraphUtils.CollectAllChildrenType<GameItem>(counter,parked);
        return parked.FirstOrDefault(i=>Portable(i) && GeneralHelper.IsItemEffectivelyOwned(i));
    }

    internal static void ResetCoreHeat(GameItem item) =>
        item.ModifyTag(HeatTag,tag=>tag.Enable().SetInt(0),false);
}
#endif
