#if COOKING_WALL
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Empty cookware can be discarded. A lid, a basket or an unreadable
    // record protects the entire item even when no contents can be emptied.
    internal static bool KeepVessel(GameItem item) =>
        item.identifier == PlatedFoodId || IsWok(item) &&
        (!woks.TryGetValue(item, out var binding) || binding.Unreadable ||
         binding.Pan.IsCovered || binding.Storage.childItems.Count != 0 ||
         !GeneralHelper.IsItemEffectivelyOwned(item) || CanDumpPan(item));
}

internal static partial class WallPreview
{
    private static PixelWindow? wasteAnchor;
    private static GameItemElement? wasteItem;
    private static Image? wasteLevel;

    // DirectoryMaster.Item("trashcan") would overwrite the game's trashcanInvElement.
    // Give the kitchen its own fixed GameItem and slot instead. Only the contents save.
    private static void PrepareWaste(Bay bay)
    {
        var item = wasteItem = (GameItemElement)ItemDirectory.CreateEmptyItem(PrefixKey+"waste_fixture");
        item.SetName("厨余桶").SetSpriteAndShapeFromMod(ModEntry.Id,"cooking_wall_waste")
            .SetContentWindow(bay.Window).SetValue(0);
        item.uniqueId=owner!.GetUniqueID();
        GeneralHelper.SetItemOwned(item,true);
        ContainerHelper.InitContainerItemTagOnly(item);
        AudioHelper.InitTrashcan(item);
        item.EnableTag("IMPORTANT_TAG",false);
        item.mayInventoryRemoveItemFunc=(_,_)=>false;
        item.onUnloadChildItemFunc=(_,child)=>GraphUtils.EmporiumTryAdd(EmporiumEntry.Instance.backInvinvElement,child);
        var slot=new GameSlotInventory();
        slot.SetTransparency(1);
        wasteAnchor=new PixelWindow(false);
        wasteAnchor.SetTransparency(1);
        wasteAnchor.Attach(slot);
        wasteAnchor.Validate();
        // TryAcceptAll returns the *remaining* amount.
        if (GraphUtils.TryAcceptAll(slot,item,-1)!=0 || !ReferenceEquals(slot.childItem,item))
            throw new InvalidOperationException("Kitchen bin didn't fit its fixture slot");
        wasteAnchor.Validate();
        wasteAnchor.Hide();
        bay.Grid.onSlotAddItemEndFunc+=(_,_,_)=>UpdateWaste();
        bay.Grid.onSlotRemoveItemEndFunc+=(_,_,_)=>UpdateWaste();
        UpdateWaste();
    }

    private static void UpdateWaste()
    {
        if (wasteItem==null || waste==null) return;
        int fill=Math.Clamp(SpriteHelper.GetInventoryCapacity(waste.Grid),0,100);
        wasteItem.shortDescription=$"已占用 {fill}% · 点击查看桶内物品\n拖入菜肴会直接倒掉，留下空锅或空盘。\n支付清洁服务费后，夜间永久清除普通垃圾。";
        if (wasteLevel==null) return;
        wasteLevel.color=fill>=90 ? new Color32(220,85,52,255) : new Color32(149,190,101,255);
        wasteLevel.rectTransform.sizeDelta=new Vector2(fill*.86f,5);
    }

    private static void BuildWaste()
    {
        var item=wasteItem!;
        var window=wasteAnchor!;
        window.Show();
        var t=window.rectTransform;
        t.SetAsLastSibling();
        // Mesh width/height are grid-rounded. Align the native item, not the zero-size window.
        t.localScale=Vector3.one*scale;
        var node=item.rectTransform;
        t.localScale=Vector3.Scale(t.localScale,new Vector3(176f/Math.Max(1,item.widthPixels),
            294f/Math.Max(1,item.heightPixels),1));
        t.position+=root!.TransformPoint(444-960,540-881,0)-
            node.TransformPoint(item.widthPixels*.5f,-item.heightPixels*.5f,0);
        DropZones[item.background.gameObject]=(-1,Target.Waste);
        var bar=Box("Bin gauge",node,0,0,86,5);
        // The native slot may round a frame to whole cells. Use room pixels for
        // the gauge even if that grid or the canvas is scaled.
        var extent=node.InverseTransformVector(root.TransformVector(1,1,0));
        bar.localScale=new Vector3(Mathf.Abs(extent.x),Mathf.Abs(extent.y),1);
        bar.position=root.TransformPoint(396-960,540-819,0);
        wasteLevel=bar.gameObject.AddComponent<Image>();
        wasteLevel.raycastTarget=false;
        UpdateWaste();
    }

    private static void StoreWaste(GameItem item)
    {
        if (waste==null || ReferenceEquals(item,wasteItem) || !KitchenDropTargets.CanTake(item) ||
            item.MaxNumRemove()<item.unitCount) return;
        if (CookingGameplay.KeepVessel(item))
        {
            if (item.unitCount != 1) return;
            string message;
            bool ok = CookingGameplay.IsWok(item)
                ? CookingGameplay.TryDumpPan(item, out message)
                : CookingGameplay.TryScrapePlateToTrash(item, out message);
            for (int i = 0; i < 2; i++)
                if (ReferenceEquals(Wok(i), item)) ReportAt(i, message);
            if (!ok && wasteItem != null)
            {
                UpdateWaste();
                wasteItem.shortDescription += "\n" + message;
            }
            nextRead = 0;
            return;
        }
        if (waste.Grid.IsInsertLocked() || !GeneralHelper.MayPlayerInsertInto(waste.Grid)) return;
        CookingGameplay.RoomMove(item,waste.Grid);
    }

    private static void CloseWasteWindow()
    {
        if (waste?.Window.rectTransform!=null && waste.Window.IsVisible()) wasteItem?.CloseContentWindow(true);
    }

    private static void ResetWaste()
    {
        CloseWasteWindow();
        if (wasteAnchor?.rectTransform!=null && wasteAnchor.IsVisible()) wasteAnchor.Hide();
        if (wasteLevel!=null) UnityEngine.Object.Destroy(wasteLevel.gameObject);
        wasteLevel=null;
    }

    private static void DestroyWaste()
    {
        if (wasteAnchor?.rectTransform!=null) wasteAnchor.Destroy();
        if (waste?.Window.rectTransform!=null) waste.Window.Destroy();
        wasteAnchor=null;
        wasteItem=null;
        waste=null;
    }

    // The game invokes ClearTrash from HandleJanitorial only after the service check.
    // Preserve the base game's nested protection logic. Skip cleanup on API drift.
    [HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.ClearTrash))]
    private static class EmptyKitchenBin
    {
        private static readonly Func<GameItem,bool>? Keep =
            AccessTools.Method(typeof(PlayerStore),"IsKeptInTrash")?.CreateDelegate(typeof(Func<GameItem,bool>)) as Func<GameItem,bool>;
        private static void Postfix(PlayerStore __instance)
        {
            if (!ready || !ReferenceEquals(owner,__instance) || waste==null || Keep==null) return;
            var service=StoreService.GetJanitorialService();
            if (service==null || !service.unlocked || !service.isUsing) return;
            var items=new List<GameItem>();
            waste.Collect(items);
            for (int i=items.Count-1;i>=0;i--)
            {
                var item=items[i];
                if (GeneralHelper.IsHazardousWaste(item) || Keep(item) ||
                    GraphUtils.FindAllChildrenType<GameItem>(item).Any(GeneralHelper.IsHazardousWaste)) continue;
                item.CloseContentWindow(true);
                item.Destroy();
            }
            UpdateWaste();
        }
    }
}
#endif
