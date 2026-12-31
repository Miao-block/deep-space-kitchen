#if COOKING_DINER && COOKING_WALL
using HarmonyLib;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Attach to the stock tablet's own button host. It is rebuilt and disposed
    // with that tablet. Do not reposition the player's windows or bind a key.
    internal static void DinnerButtons(StoreClient buyer,bool locked,NegotiationTabletFrame frame,
        ref TabletButton primary,ref TabletButton secondary)
    {
        if(TableFor(buyer) is not { } table||!Here(table)||frame==null||
            frame.buttonHost==null||frame.footer==null)return;
        var staged=ReadyToServe();
        var accepted=table.Bill;
        var draft=table.Draft;
        bool group=table.Guest.Terms.Booking!=null&&accepted?.CanCheckout!=true;
        string warning="";
        var shown=new List<PlaceSetting>();
        var preview=table.Closed||table.Busy||staged.Count==0?null:
            PreviewTable(table,staged,out shown,out warning);
        var quote=draft?.Quote??preview??accepted;
        bool leave=table.DismissAsked;
        bool live=!locked&&!table.Closed&&!table.Busy;
        bool single=accepted==null;
        int revision=table.Revision;
        bool SameTable()=>Here(table)&&revision==table.Revision&&!table.Closed&&!table.Busy;
        void Serve()
        {
            if(!SameTable())return;
            if(leave)
            {
                if(CancelTable(buyer))PlayerStore.Instance.TryPlayerDismissCurrentClient(false);
                return;
            }
            if(draft!=null){ConfirmDinnerBatch(buyer);return;}
            if(!staged.SequenceEqual(ReadyToServe())){table.Show("餐品已更换，请重新确认");return;}
            if(!SamePreview()){table.Show("餐品或价格已变，请重新确认");return;}
            ServeTable(buyer,staged);
        }
        bool SamePreview()=>preview!=null&&shown.All(row=>DishOnCounter(row.Item) is { } dish&&row.Matches(dish))&&
            SameBill(preview,PreviewTable(table,staged,out _,out _));
        void Pay()
        {
            if(!SameTable())return;
            if(!leave&&group)
            {
                if(draft!=null)ClearDinnerBatch(buyer);
                else PrepareDinnerBatch(buyer);
                return;
            }
            if(single&&(!staged.SequenceEqual(ReadyToServe())||!SamePreview()))
            {table.Show("请重新确认要结账的餐品");return;}
            PayTable(buyer,single?staged:null);
        }

        TabletUI.ClearChildren(frame.footer);
        TabletUI.ClearChildren(frame.buttonHost);
        int due=(draft?.Quote??accepted??preview)?.Total??0;
        string state=table.Closed?table.Status:leave?"放弃将退回原物":
            draft!=null?(draft.AwaitingPickup?"预选 · 冷藏餐品请先取出":"预选后合计"):warning.Length!=0?warning:
            table.Note==CollectBeforeService?table.Note:quote is {CanCheckout:false}&&!group?quote.Reason:
            preview!=null&&!single?$"追加后 {TabletUI.Credits(preview.Total)}":"本桌合计";
        string summary=quote==null?"放好餐品即可试算":
            $"胃口 {quote.UsedCapacity}/{table.Guest.Capacity}　餐费 {TabletUI.Credits(quote.Subtotal)}";
        string adjustment=quote==null?"":table.Guest.Terms.Booking!=null?
            $"整单 {TabletUI.Credits(table.Guest.Wallet)}":$"搭配 +{TabletUI.Credits(quote.Bonus)}";
        TabletUI.FooterLine(frame,frame.footer,0,summary,adjustment,null);
        string balance=accepted!=null&&draft==null&&preview!=null&&!leave&&!table.Closed
            ?$"已上 {TabletUI.Credits(due)}":TabletUI.Credits(due);
        TabletUI.FooterLine(frame,frame.footer,35,state,balance,null);
        string first=leave?"放弃整桌并送客":draft!=null?$"确认上菜 {draft.Items.Count} 件":"上菜";
        string second=group&&!leave?draft!=null?"清除预选":"从库存配餐":single?"直接结账":"结清已上餐品";
        bool undo=!single&&draft==null&&!table.Closed;
        primary=TabletUI.BigButton(frame,frame.buttonHost,16,0,first,Serve,undo?172:252);
        secondary=TabletUI.BigButton(frame,frame.buttonHost,undo?368:294,0,second,Pay,undo?178:252);
        if(undo)
        {
            var previous=TabletUI.BigButton(frame,frame.buttonHost,200,0,leave?"继续点餐":"撤回上批",()=>
            {
                if(!SameTable())return;
                if(leave){table.DismissAsked=false;table.Show("");}
                else WithdrawDinnerBatch(buyer);
            },156);
            previous.SetInteractable(live);
        }
        if(draft!=null)
            primary.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText=draft.List;
        else if(group&&!leave)
            secondary.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText=
                "先选柜台，再按低价选库存。钉住的物品会保留。\n核对清单后才能上菜，也可手放柜台分批上菜。";
        primary.SetInteractable(live&&(leave||draft!=null||preview!=null&&accepted?.CanTakeMore!=false));
        secondary.SetInteractable(live&&(group&&!leave||(accepted??preview)?.CanCheckout==true));
    }

    // The tablet, native sell shortcut and confirmation dialog may reach
    // different methods on different builds. A single gate owns all of them.
    internal static bool NativeDinnerSale(List<GameItem>? requested=null,bool one=false)
    {
        var guest=AtCounter();
        if(TableFor(guest) is not { } t)return true;
        if(t.Closed||t.Busy||guest==null)return false;
        if(one&&t.Bill==null)
        {
            var item=PlayerStore.Instance.currentNegociatedItem??NegociationUIManager.Instance?.currentNegociatedItem;
            if(item!=null)requested=new(){item};
            else if(ReadyToServe().Count!=1){t.Show("请在柜台选择要结账的餐品");return false;}
        }
        PayTable(guest,requested);
        return false;
    }

    internal static bool DinnerBell(PlayerStore store)
    {
        var buyer=store.currentClientInstance?.GetClientBlueprint();
        if(TableFor(buyer) is not { } t)return true;
        if(t.Busy||t.Fault)return false;
        if(t.Closed||t.Served.Count==0)return true;
        t.Draft=null;
        t.DismissAsked=true;
        t.Show("");
        var tablet=NegociationUIManager.Instance;
        if(tablet!=null&&!tablet.IsOpen)tablet.OpenUI();
        return false;
    }

    internal static bool EndTable()=>CancelTable(AtCounter());
}

[HarmonyPatch(typeof(NegociationUIManager),"BuildBuying")]
internal static class DinnerTablet
{
    private static void Postfix(StoreClient __0,bool __1,NegotiationTabletFrame ___frame,
        ref TabletButton ___primaryButton,ref TabletButton ___secondaryButton)=>
        CookingGameplay.DinnerButtons(__0,__1,___frame,ref ___primaryButton,ref ___secondaryButton);
}

[HarmonyPatch(typeof(NegociationUIManager),"BuildSignature")]
internal static class DinnerSignature
{
    private static void Postfix(StoreClient __0,ref string __result)
    {
        if(CookingGameplay.TableFor(__0) is { } table)__result+="|kitchen.table."+table.Revision;
    }
}

[HarmonyPatch(typeof(NegociationUIManager),nameof(NegociationUIManager.OnSellAllClick))]
internal static class DinnerSellButton { private static bool Prefix()=>CookingGameplay.NativeDinnerSale(); }

[HarmonyPatch(typeof(NegociationUIManager),nameof(NegociationUIManager.SellMultiple))]
internal static class DinnerSellGroup
{
    private static bool Prefix(List<GameItem> __0)=>CookingGameplay.NativeDinnerSale(__0);
}

[HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.SellItemFromTable))]
internal static class DinnerSellOne { private static bool Prefix()=>CookingGameplay.NativeDinnerSale(one:true); }

[HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.SellAllItemFromTable))]
internal static class DinnerSellAll { private static bool Prefix()=>CookingGameplay.NativeDinnerSale(); }

[HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.TryPlayerDismissCurrentClient))]
internal static class DinnerBellChoice
{
    private static bool Prefix(PlayerStore __instance)=>CookingGameplay.DinnerBell(__instance);
}

[HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.DismissCurrentClient))]
internal static class DinnerDeparture { private static bool Prefix()=>CookingGameplay.EndTable(); }

[HarmonyPatch(typeof(StoreShutterButton),nameof(StoreShutterButton.EndAndClose))]
internal static class DinnerShutter { private static bool Prefix()=>CookingGameplay.EndTable(); }

[HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.EndDay))]
internal static class DinnerClosing { private static bool Prefix()=>CookingGameplay.EndTable(); }

[HarmonyPatch(typeof(GameItem),nameof(GameItem.MayRemove))]
internal static class DinnerHeldItem
{
    private static void Postfix(GameItem __instance,ref bool __result)
    { if(__result&&CookingGameplay.HeldForDinner(__instance))__result=false; }
}

[HarmonyPatch(typeof(GameItem),nameof(GameItem.CanActivateSlotItem))]
internal static class DinnerHeldAction
{
    private static void Postfix(GameItem __instance,ref bool __result)
    { if(__result&&CookingGameplay.HeldForDinner(__instance))__result=false; }
}

[HarmonyPatch(typeof(GameGridInventory),nameof(GameGridInventory.Expel))]
internal static class DinnerGridLock
{
    private static bool Prefix(GameItem __0,ref bool __result)
    {
        if(!CookingGameplay.HeldForDinner(__0))return true;
        __result=false;
        return false;
    }
}
#endif
