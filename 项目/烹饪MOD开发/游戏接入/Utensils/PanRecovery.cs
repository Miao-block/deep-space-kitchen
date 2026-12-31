using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string RecoveredTag = ModEntry.Id + ".recovered.v1";

    // Categories determine eligibility. Recognized identifiers refine the
    // trace. A vessel with even one microliter still has to pour first.
    private static string? LooseTrace(GameItem item)
    {
        bool vessel = item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG);
        if (vessel && WaterHelper.GetCurrentCapacityUL(item) != 0) return null;
        if (item.identifier is "water_purifier" or "portable_water_purifier" or "wire_spool" or
            BowlId or PlateId or PlateRackId or PlateChipId or ChefStorageBayId or PackagerId or StoveId or
            KnifeId or BoardId or SpatulaId or LadleId or LidId or CharcoalId or "cooking_stolen_paste" ||
            IsWok(item) || IsFinishedFood(item) || IsSeasoning(item) || IsPantryPack(item)) return null;
#if COOKING_WALL
        if (item.identifier is DoughPieceKey or JuicerId or MixerId or MincerId or GrillId or SkewerId or BrushId or TrashModuleId or TemperId or DrinkRackId or CupRackId or BottleRackId or DrinkChipId or DrinkCupId or DrinkBottleId) return null;
        if (spiceJars.TryGetValue(item, out _)) return null;
#endif
        if (Oils.ContainsKey(item.identifier)) return vessel ? "塑料味" : null;
        if (item.IsGameItemType(TypeHelper.FOOD) || item.IsTag(FoodItemHelper.CALORIE_VALUE_TAG) || NativeFoodProfiles.CulinaryItem(item)) return null;
        return item.identifier switch
        {
            "bottled_water" or "small_bottled_water" or "large_bottled_water" or "bottled_water_premium" or
            "mini_bottle" => vessel ? "塑料味" : null,
            "empty_beer_bottle" or "glass_cullet" or "glass_shard" => "碎玻璃味",
            "wire" => "胶皮味",
            "printer_plastic" => "塑料味",
            "nuts_metal" or "scrap_metal" or "common_ore" or "rare_ore" or "metal_ingot" => "铁锈味",
            "paper_towel" or "toilet_paper" => "纸浆味",
            "junk" or "kotton_fiber" or "kotton_fabric" => "杂物味",
            _ => ClassifyAnyLooseObject(item, vessel)
        };
    }

    private static string? ClassifyAnyLooseObject(GameItem item, bool vessel)
    {
        if (ProtectedTypes.Any(t => item.IsGameItemType(t))) return null;
        if (item.IsTag("IMPORTANT_TAG") || item.IsTag("BACKPACK_TAG")) return null;
        if (vessel) return "塑料味";
        if (item.IsGameItemType(TypeHelper.MEDICAL_TOOL)) return "消毒药水味";
        if (item.IsGameItemType(TypeHelper.WEAPON) || item.IsGameItemType(TypeHelper.AMMUNITION) ||
            item.IsGameItemType(TypeHelper.MUNITION)) return "硝烟枪油味";
        if (item.IsGameItemType(TypeHelper.MODULE) || item.IsGameItemType(TypeHelper.ENERGY_CELL)) return "电路焦糊味";
        if (item.IsGameItemType(TypeHelper.TOOL)) return "机油铁锈味";
        if (item.IsGameItemType(TypeHelper.DOCUMENT) || item.IsGameItemType(TypeHelper.ACCESS_CARD)) return "油墨纸浆味";
        if (item.IsGameItemType("CHEMICAL")) return "刺鼻化学味";
        return "杂物味";
    }

    // Only block items that would softlock containers/machines/quest progress.
    private static readonly string[] ProtectedTypes = {
        TypeHelper.MACHINE, TypeHelper.NOT_FOR_RESALE, TypeHelper.STORAGE, TypeHelper.SUPPLY_CRATE
    };

    private static bool CanPlaceLoose(GameItem item, Pan pan) =>
        item.unitCount == 1 && !pan.IsCovered && pan.UsedSeasoningSlots < Pan.SeasoningCapacity &&
        item.contentWindow == null && item.examineWindow == null &&
        !ProtectedTypes.Any(t => item.IsGameItemType(t)) &&
        !ItemPinHelper.IsPinned(item) && !item.IsTag("IMPORTANT_TAG") && !item.IsTag("BACKPACK_TAG") &&
        !item.IsTag(PartTag) &&
        item.parentInventory != null && !item.parentInventory.IsRemoveLocked() && item.MayRemove() && item.MaxNumRemove() > 0 &&
        item.shape.width <= 6 && item.shape.height <= 6 && item.GetItemSize() is > 0 and <= 16;

    private static bool TryPlaceLoose(GameItem wok,WokBinding binding,GameItem item,string trace)
    {
        var staged=StagePan(binding.Pan);
        int slot=staged.AddLooseItem(trace,item.identifier);
        if (slot==0 || !MoveIntoPan(item,binding.Storage,slot)) return false;
        binding.Pan=staged;
        binding.ExpectedParts=CaptureNativeParts(binding);
        Save(wok,staged);
        return true;
    }

    // A one-solid snapshot preserves the share of pooled flavor and cooking
    // history. Re-adding a recovered solid never mints a fresh raw portion.
    private static int ReturnIngredient(Pan staged,GameItem native)
    {
        if (native.unitCount!=1) return 0;
        try
        {
            var state=JsonConvert.DeserializeObject<PanState>(native.ReadTagString(RecoveredTag));
            if (state==null) return 0;
            var source=Pan.RestoreState(PanKind.Wok,state);
            if (source.Ingredients.Count!=1 || source.UsedSeasoningSlots!=0) return 0;
#if COOKING_WALL
            if(native.identifier==PulpId && native.IsTag(OnionSpoonTag))
            {
                var onion=source.Ingredients.Single();
                if(onion.Name!="管葱" || source.WaterMicroliters!=0 ||
                    source.OilMicroliters>0 && !source.TryTransferLiquid(staged,source.OilMicroliters,LiquidTool.Pour) ||
                    !source.TryTransferIngredient(onion.Slot,staged))return 0;
                return (int)onion.Slot+1;
            }
#endif
            if(source.LiquidMicroliters!=0)return 0;
            var part=source.Ingredients.Single();
            var cut=ReadCut(native);
            bool same=part.Name==IngredientDisplay.Canonical(native.name);
#if COOKING_WALL
            if(BoardPatty(native))cut=part.Cut;
            if(part.IsPrepared && part.PreviousPreparation.Count==1 &&
                part.PreviousPreparation[0].Dough?.Form is "裹浆奶冻" or "奶冻块")
            {
                same=native.identifier==PulpId && native.IsTag(CubeTag);
                cut=part.Cut;
            }
            else if(part.IsPrepared)same=native.identifier==DoughPieceKey && native.IsTag(DoughRecord);
            else if(native.identifier==DoughPieceKey)return 0;
#else
            if(part.IsPrepared)return 0;
#endif
            if (!same || cut<part.Cut ||
                !source.TryTransferIngredient(part.Slot,staged)) return 0;
            staged.TrySetCut(part.Slot,cut);
            return (int)part.Slot+1;
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException or OverflowException)
        {
            return 0;
        }
    }

    internal static bool TryRecover(GameItem wok,int slot,GameItem? expected,out string message) =>
        RecoverTo(wok,slot,expected,null,out message);

    internal static bool RecoverTo(GameItem wok,int slot,GameItem? expected,GameItem? tool,out string message)
    {
        message="锅里物件已变动，请重新选择。";
        if (expected==null || !GeneralHelper.IsItemEffectivelyOwned(wok) || KitchenDropTargets.LockedPan(wok) ||
            ItemPinHelper.IsPinned(expected) || expected.unitCount!=1 || IsFinishedFood(expected) ||
            (tool!=null && (!KitchenDropTargets.CanTake(tool) || tool.unitCount!=1)) ||
            !woks.TryGetValue(wok,out var binding) || binding.Unreadable || binding.Servings.Count!=0 ||
            binding.Pan.IsCovered || !ReferenceEquals(expected.parentInventory,binding.Storage) ||
            expected.ReadTagInt(PartTag)!=slot || !CheckNativeParts(wok,binding)) return false;
        var staged=StagePan(binding.Pan);
        string? record=null;
        IngredientPortion? recoveredFrame=null,detachedFood=null;
        if (Pan.IsLooseSlot(slot))
        {
            if (tool!=null || !staged.TakeLooseItem(slot)) return false;
        }
        else
        {
            if (slot<1 || slot>Pan.IngredientCapacity ||
                !ReferenceEquals(FindTransferableIngredient(wok,(IngredientSlot)(slot-1)),expected)) return false;
#if COOKING_WALL
            if(tool?.identifier==LadleId)
                return ScoopOnion(wok,binding,staged,(IngredientSlot)(slot-1),expected,tool,out message);
            if(tool?.identifier==SkewerId)
                return SkewerFromPot(wok,binding,staged,(IngredientSlot)(slot-1),expected,tool,out message);
#endif
            var detached=new Pan(PanKind.Wok);
            if (!staged.TryTransferIngredient((IngredientSlot)(slot-1),detached)) return false;
            detachedFood=detached.Ingredients.Single();
            if(detachedFood.Frame!=null)recoveredFrame=detachedFood;
            record=JsonConvert.SerializeObject(detached.CaptureState());
        }
        bool moved=WithRetiredSpices(binding,staged,()=>
        {
            if(tool==null)
            {
                if(!AccessibleUtensilGrids(wok).Any(grid=>MoveItem(expected,grid)))return false;
            }
            else if(tool.identifier==BoardId)
            {
                if(!boards.TryGetValue(tool,out var line) || !line.Receive(expected))return false;
            }
#if COOKING_WALL
            else if(tool.identifier==BowlId)
            {
                if(!EmptyBowl(tool) || !doughStations.TryGetValue(tool,out var dst) || !dst.StoreFromPan(expected))return false;
            }
#endif
            else return false;
            if(recoveredFrame?.Frame is { } frame)
            {
                long value=(long)decimal.Floor(recoveredFrame.Cost);
                expected.SetValue(value);
                expected.unitBaseValue=value;
                expected.ModifyTag(FoodItemHelper.CALORIE_VALUE_TAG,t=>t.Enable().SetInt(recoveredFrame.Calories),false);
                expected.ModifyTag(ModEntry.Id+".fish_frame_pale",t=>t.Enable().SetInt(frame.Pale?1:0),false);
            }
            if (record!=null) expected.ModifyTag(RecoveredTag,t=>t.Enable().SetString(record),false);
            expected.ModifyTag(PartTag,t=>t.Disable(),false);
            expected.ModifyTag(PartIdentityTag,t=>t.Disable(),false);
            binding.Pan=staged;
            binding.ExpectedParts=CaptureNativeParts(binding);
            Save(wok,staged);
            return true;
        });
        if(moved && detachedFood!=null)BoardHeat(expected,detachedFood);
        if(!moved)
        {
            message=tool?.identifier==BoardId?"备菜板已满或不能切这份食材。":
                tool?.identifier==BowlId?"请用空碗，先腾出取用格。":"没有空位，物件仍在锅里。";
            return false;
        }
#if COOKING_WALL
        if(tool?.identifier==BowlId)RefreshBowl(tool);
#endif
        message=tool?.identifier==BowlId?"已入碗 · 拖到下一锅或打开取用":
            tool?.identifier==BoardId?"已放回备菜板。":"已捞回"+expected.name+"。";
        if (staged.Residues.Count>0) message+="留下"+string.Join("、",staged.Residues)+"。";
        return true;
    }
}

[HarmonyLib.HarmonyPatch(typeof(GameItem),nameof(GameItem.MayStack))]
internal static class RecoveredStackGuard
{
    private static void Postfix(GameItem __instance,GameItem __0,ref bool __result)
    {
        if (__result && (__instance.IsTag(CookingGameplay.RecoveredTag) || __0.IsTag(CookingGameplay.RecoveredTag)))
            __result=false;
    }
}
