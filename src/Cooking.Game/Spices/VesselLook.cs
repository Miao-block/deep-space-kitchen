#if COOKING_WALL
using HarmonyLib;
using ProbablyStolenCooking.Core;
using System.Runtime.CompilerServices;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Full oil prices include one native 250 mL mini bottle. ComposeItemValue
    // charges the current shell separately, including its actual wear.
    private const int OriginalOilShell = 3;

    private sealed class OilQuote
    {
        internal string? Ledger;
        internal int Volume;
        internal long Contents;
    }
    private static readonly ConditionalWeakTable<GameItem,OilQuote> oilQuotes=new();

    private static long VerifiedOilPrice(GameItem bottle)
    {
        if (!bottle.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) || !bottle.IsTag(VesselStateTag)) return -1;
        string ledger=bottle.ReadTagString(VesselStateTag);
        if (string.IsNullOrEmpty(ledger)) return -1;
        int volume=WaterHelper.GetCurrentCapacityUL(bottle);
        if (volume<=0 || bottle.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_FAT))!=volume) return -1;
        var cached=oilQuotes.GetOrCreateValue(bottle);
        if (cached.Volume==volume && cached.Ledger==ledger) return cached.Contents;

        cached.Volume=volume;
        cached.Ledger=ledger;
        cached.Contents=-1;
        if (ReadVessel(bottle,new NativeVesselSnapshot(bottle)) is not { NativeParts:not null } state) return -1;
        decimal known=0,value=0;
        foreach (var (id,oil) in Oils)
        {
            decimal lots=state.Material.IngredientAmountsById.GetValueOrDefault(id);
            known+=lots*IngredientOrigin.LotUl;
            value+=lots*(oil.Value-OriginalOilShell);
        }
        // Round down once for the whole blend. Splitting a bottle cannot
        // earn a cent, and its exact source amounts survive recombination.
        if (known==volume) cached.Contents=(long)value;
        return cached.Contents;
    }

    [HarmonyPatch(typeof(GameItem),"ComposeItemValue")]
    private static class OilPrice
    {
        private static void Prefix(GameItem __instance,ref long __0,ref long __1,ref long __2,ref long __3)
        {
            long contents=VerifiedOilPrice(__instance);
            if (contents<0) return;
            __0+=contents-__instance.unitValue;
            // Leave the bottle and its chemistry untouched. Only remove the
            // water contributions to the current price calculation.
            if (__instance.FindItemFeatureByCategory("CATEGORY_WATER_PURITY") is {isDisabled:false} purity &&
                purity.GetValueStage()==ItemFeature.ValueStage.Innate)
                __1-=purity.GetCurrentValueMod();
            if (__3==0 || !__instance.IsTag("WATER") || StoreStation.Instance?.storeEventManager is not {} manager) return;
            var active=manager.GetActiveEventsForPricing();
            for (int i=0;i<active.Count;i++)
                foreach (var change in active[i].negociationDatas)
                    if (change.itemType=="WATER")
                    {
                        __2-=change.value;
                        __3-=change.value;
                    }
        }
    }

    // Allow any equipped liquid container (water bottles, oil bottles, bowls) to click-pour into woks.
    // InitLiquidContainerItem sets mayThisTargetItemFunc/canThisTargetItemFunc only for liquid containers,
    // which otherwise ANDs to false against a wok's mayItemTargetThisFunc in GameItem.MayTarget/CanTarget.
    [HarmonyPatch(typeof(WaterHelper), nameof(WaterHelper.InitLiquidContainerItem))]
    private static class LiquidContainerTargetWokPatch
    {
        private static void Postfix(GameItem __0)
        {
            if (__0 == null) return;
            BindNativeDrinkSprite(__0);
            __0.onLoaded += RestoreDrinkAppearance;
            __0.mayThisTargetItemFunc += (cur, target) => target != null && IsWok(target) && CanDrop(target, cur);
            __0.canThisTargetItemFunc += (cur, target) => target != null && IsWok(target) && CanDrop(target, cur);
        }
    }

    // The native helper updates the overlay of transparent water bottles, but
    // drops out on an unrecognized item id. Preserve all its normal side effects.
    [HarmonyPatch(typeof(SpriteHelper), nameof(SpriteHelper.UpdateWaterContainerSprite))]
    private static class VesselSpriteChanged
    {
        private static void Postfix(GameItem __0)
        {
            if (ChemicalHelper.IsNightSimulationRunning) return;
            RefreshVesselLook(__0);
        }
    }

    // OnLiquidChanged skips UpdateWaterContainerSprite for a held item.
    [HarmonyPatch(typeof(WaterFeatureHelper), nameof(WaterFeatureHelper.OnLiquidChanged))]
    private static class HeldVesselChanged
    {
        private static void Postfix(GameItem __0)
        {
            if (__0 == null || !__0.useSpriteFromMod || ChemicalHelper.IsNightSimulationRunning) return;
            if (ItemMouseDragHandler.current?.GetCurrentItem()==__0 ||
                (ItemMultiSelectHandler.current!=null && ItemMultiSelectHandler.current.IsGroupDraggingItem(__0)))
                RefreshVesselLook(__0);
        }
    }

    internal static void RestoreVanillaOilContainer(GameItem bottle)
    {
        if (bottle == null || !Oils.ContainsKey(bottle.identifier)) return;
        // Heal legacy saves where SyncOilPricingAndType stripped WATER and disabled
        // CATEGORY_WATER_PURITY (which broke ChemicalHelper.IsRecordCurrent cache).
        bool repaired = false;
        if (bottle.IsGameItemType("FOOD"))
        {
            bottle.RemoveGameItemType("FOOD");
            repaired = true;
        }
        ItemFeature? wf = bottle.FindItemFeatureByCategory("CATEGORY_WATER_PURITY");
        if (wf != null && wf.isDisabled)
        {
            wf.isDisabled = false;
            repaired = true;
        }
        if (repaired)
        {
            WaterHelper.UpdateContainerGoodType(bottle);
            if (wf != null) WaterFeatureHelper.UpdateWaterFeature(bottle, wf.IsExposed());
        }
    }

    internal static void RefreshVesselLook(GameItem item)
    {
        if (item == null) return;
        if (item.identifier is DrinkCupId or DrinkBottleId) RefreshDrinkContainer(item);
        else if (!item.useSpriteFromMod || item.spriteAtlasPath!=ModEntry.Id) return;
        else if (item.identifier==BowlId) RefreshBowl(item);
        else if (Oils.ContainsKey(item.identifier)) RefreshOilSkin(item);
    }

    private static void BottleSprite(GameItem item,string sprite)
    {
        bool changed=item.spritePath!=sprite || item.spriteAtlasPath!=ModEntry.Id || !item.useSpriteFromMod;
        if (changed)
        {
            item.SetSprite(ModEntry.Id,sprite);
            item.useSpriteFromMod=true;
        }
        // Only dynamic kitchen jars and bottles use this key family. Their two
        // images can be stale even when the recorded sprite path is correct.
        if ((sprite.StartsWith("cooking_jar_",StringComparison.Ordinal) ||
            item.identifier is DrinkCupId or DrinkBottleId or DrinkRackId or CupRackId or BottleRackId) && item is GameItemElement bottle)
        {
            BottleFirstPaint.Bind(bottle,sprite,force: changed);
            return;
        }
        if (!changed) return;
        // SetSprite only marks a dirty flag. Explicitly update both the item
        // and the mouse ghost now, without a grid reflow during a transfer.
        if (item is GameItemElement view && !view.IsDestroyed() &&
            view.background!=null && view.fakeBackground!=null)
            view.ValidatePartialSprite();
    }

    private static void RefreshOilSkin(GameItem bottle)
    {
        int volume=WaterHelper.GetCurrentCapacityUL(bottle);
        int level=BottleLook.Band(volume,WaterHelper.GetTotalCapacity(bottle));
        string id=bottle.identifier;
        string tone="clear";
        string title="空塑料瓶";
        // A complete native drain must also expire provenance. Otherwise a
        // different load of exactly the same volume of fat inherits old tastes.
        if (volume==0 && !string.IsNullOrEmpty(bottle.ReadTagString(VesselStateTag)))
            bottle.ModifyTag(VesselStateTag, tag=>tag.Enable().SetString(""), false);
        if (level>0)
        {
            var parts=WaterHelper.GetLiquidParts(bottle);
            int best=0;
            title="塑料瓶（已装液体）";
            for (int i=0;i<parts.Length;i++)
            {
                if (parts[i]<=best) continue;
                best=parts[i];
                string dominant=Liquid.Liquids[i].identifier;
                tone=BottleLook.LiquidTone("",dominant);
                if (dominant==Liquid.LIQUID_FAT && best==volume)
                {
                    var state=ReadVessel(bottle,new NativeVesselSnapshot(bottle));
                    var source=KnownOilSource(state,out bool mixed);
                    title=mixed ? "混合油脂" : source==null ? "油脂（来源不明）" : Oils[source].Name;
                    tone=BottleLook.LiquidTone(source??"",dominant);
                }
            }
        }
        if (bottle.name!=title) bottle.SetName(title);
        BottleSprite(bottle,BottleLook.Key(BottleLook.OilStyle(id, bottle.shape?.height ?? 2),tone,level));
    }

    private static string? KnownOilSource(VesselState? state,out bool mixed)
    {
        mixed=false;
        if (state==null) return null;
        // The user can pour the oil phase first. Amounts in the kitchen
        // ledger move by taste share, so quantity alone cannot identify
        // a blend. Use retained origins, with old identity tags as fallback.
        var sources=state.Material.SourceAmounts;
        bool unknown=sources.GetValueOrDefault(UnmarkedOil)>0;
        string? source=null;
        foreach (var pair in Oils)
        {
            string name=pair.Value.Name;
            if (sources.GetValueOrDefault(name)<=0 && state.Tags.GetValueOrDefault(name)<=0) continue;
            if (source!=null || unknown) { mixed=true; return null; }
            source=pair.Key;
        }
        return source;
    }
}
#endif
