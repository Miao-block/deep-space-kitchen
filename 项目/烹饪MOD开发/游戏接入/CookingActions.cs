using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string VesselStateTag = ModEntry.Id + ".carried_liquid.v1";
    private static bool CanDrop(GameItem wok, GameItem carried, bool lifted = false) =>
        // Native Target invokes the source callback and then the receiver.
        // The rack callback owns plating. The receiver only agrees to the target.
        carried!=null && (carried.identifier==PlateRackId ? CanPlateFromRack(carried,wok) : ResolveDrop(wok,carried,lifted,out _));

    // Drag calls both MayTarget and CanTarget at the pointer. Only the spatula
    // over an open pot has no bowl, dose, basket or receiver to resolve. Never
    // remember the previous owner or preview result: both may change in one frame.
    private static bool PreviewPanDrop(GameItem carried, GameItem wok)
    {
        if (carried==null || wok==null) return false;
        if (carried.identifier != SpatulaId || wok.identifier == SteamerId ||
            carried.IsTag("CAN_USE_ON_NON_OWNED_TAG") ||
            ItemMouseDragHandler.current is not {IsDraggingItem:true} drag ||
            !ReferenceEquals(drag.GetCurrentItem(),carried)) return CanDrop(wok,carried);
        return ReadyForDrop(wok,carried,out var binding) && !binding.Pan.IsCovered &&
            CanStir(binding.Pan) && PreviewOwned(carried) && PreviewOwned(wok);
    }

    private static class OwnershipPreview
    {
        // Check once at first real drag, after mods have registered. A patched
        // ownership policy must also be consulted by a directly invoked preview.
        internal static readonly bool Custom = HarmonyLib.Harmony.GetPatchInfo(
            HarmonyLib.AccessTools.Method(typeof(GeneralHelper),nameof(GeneralHelper.IsItemEffectivelyOwned)))!=null;
    }

    // Only simple single-parent native grids and stove slots qualify. For an
    // unfamiliar hierarchy, fall back to the full game graph walk. MayTarget,
    // CanTarget and commit still run their own independent native checks.
    private static bool PreviewOwned(GameItem item)
    {
        if (OwnershipPreview.Custom) return GeneralHelper.IsItemEffectivelyOwned(item);
        for(int depth=0; depth<2; depth++)
        {
            var grid=item.parentInventory;
            if (grid==null) break;
            if (grid.GetType()!=typeof(GameGridInventory) && grid.GetType()!=typeof(GameSlotInventory)) break;
            var parent=grid.parent;
            if (parent==null || parent is PixelWindow {parentItems.Count:0}) return GeneralHelper.IsItemOwned(item);
            var next=parent as GameItem ?? (parent is PixelWindow {parentItems.Count:1} window ? window.parentItems[0] : null);
            if (next==null) break;
            if (!GeneralHelper.IsItemOwned(item)) return false;
            item=next;
        }
        return GeneralHelper.IsItemEffectivelyOwned(item);
    }

    private static bool ReadyForDrop(GameItem wok,GameItem carried,out WokBinding binding) =>
        woks.TryGetValue(wok,out binding!) && !binding.Unreadable && binding.Servings.Count==0 &&
        !ReferenceEquals(carried,wok) && !ReferenceEquals(carried.parentInventory,binding.Storage);

    private static bool CanStir(Pan pan) => pan.IngredientCount>0 || pan.LiquidMicroliters>0;

    // A preview discards its target. Resolve it again exactly once on release.
    private static bool ResolveDrop(GameItem wok, GameItem carried, bool lifted, out GameItem? bowl)
    {
        bowl=null;
#if COOKING_WALL
        SubstituteBowlSource(ref carried);
#endif
        if (carried == null || !ReadyForDrop(wok,carried,out var binding) ||
            !GeneralHelper.IsItemEffectivelyOwned(carried) || !GeneralHelper.IsItemEffectivelyOwned(wok))
            return false;
        var pan = binding.Pan;
        if (Basket(wok) is { } basket)
            return PourToBase(carried)?SteamWater(wok,pan,basket,carried,false)=="":
                ResolveDrop(basket,carried,lifted,out bowl);
        if (pan.IsCovered) return false;
        if (carried.identifier==SteamerId) return CanFitBasket(wok,carried);
        if (wok.identifier==SteamerId && !BasketInput(carried)) return false;
        if (carried.identifier == SpatulaId) return CanStir(pan);
        if (IsDryFlour(carried)) return false;
        if (IsBatter(carried) && (carried.unitCount != 1 || pan.LiquidCapacityMicroliters - pan.LiquidMicroliters < BatterWater)) return false;
        if (carried.identifier == BoardId)
            return pan.Ingredients.Count < Pan.IngredientCapacity && boards.TryGetValue(carried, out var board)
                && board.CanPour;
        if (carried.identifier == LidId)
            return carried.unitCount == 1 && UtensilRules.CanFitLid(pan,wok.identifier==SteamerId || FindInstalledStove(wok)!=null);
        if (carried.identifier == LadleId)
        {
#if COOKING_WALL
            if (StarterGesture() && !pan.CanReserveStarter) return false;
#endif
            return CanUseLadle(wok,carried,out bowl);
        }
#if COOKING_WALL
        if (carried.identifier==DoughPieceKey)
            return pan.IngredientCount<Pan.IngredientCapacity && FreshForKitchen(carried) &&
                (carried.IsTag(RecoveredTag) || ReadDough(carried) is {Flour:>0} b && b.Water+b.Oil>0);
        if (spiceJars.TryGetValue(carried, out var jar))
            return JarDose(jar, out var dose) && CanDrop(wok, dose!);
#endif
        if (carried.identifier == "cooking_stolen_paste")
            return CanUsePaste(carried) && pan.Ingredients.Count < Pan.IngredientCapacity;
        if (IsWok(carried))
            return (!lifted || CanLiftPan(carried)) && !HasPendingServings(carried) && TryGetPan(carried, out var source) &&
                UtensilRules.CanTransfer(source,!lifted && AttachedToStove(carried),LiquidTool.Pour,false,false) &&
                pan.LiquidMicroliters < pan.LiquidCapacityMicroliters;
        if (LooseTrace(carried) != null) return CanPlaceLoose(carried,pan);
        if (carried.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))
        {
            long volume=WaterHelper.GetCurrentCapacityUL(carried);
            if (carried.unitCount!=1 || volume<=0 || pan.LiquidMicroliters>=pan.LiquidCapacityMicroliters) return false;
#if COOKING_WALL
            // Only a reserved starter must fit whole. Ordinary liquids may pour a partial dose.
            if (!pan.CanAddStarter(volume) && PendingStarter(carried)) return false;
#endif
            return IsCookingLiquid(carried);
        }
        if (carried.identifier == CharcoalId)
            return ReadCharcoal(carried) is { } charcoal && pan.CanAddCharcoalSeasoning(charcoal);
        if (IsFinishedFood(carried))
            return ReadProcessableMeal(carried, solid:false, keepObjects:true) is { } serving && pan.CanAddFinishedPortion(serving);
        if (IsSeasoning(carried))
            return pan.UsedSeasoningSlots < Pan.SeasoningCapacity ||
                IsSpicePack(carried.identifier) && pan.Measured(Seasonings[carried.identifier].Name)!=null;
        return IsFood(carried) && pan.Ingredients.Count < Pan.IngredientCapacity;
    }

    // Called only after a refused drop. Never use this as an admission check:
    // liquids can pour partially and a dry bottle is a loose object.
    internal static string ReheatFailure(GameItem wok, GameItem item, bool brief = false)
    {
        if (!TryGetPan(wok,out var pan)) return "锅内记录不可读";
        if (Basket(wok) is { } basket)
        {
            if(!PourToBase(item))return ReheatFailure(basket,item,brief);
            string reason=SteamWater(wok,pan,basket,item,true);
            return reason==""?"未添水，请检查下锅":reason;
        }
        if (pan.IsCovered) return "先取下锅盖";
        if (wok.identifier==SteamerId && !BasketInput(item)) return "蒸笼只放食材，下锅请先移开蒸笼";
        if (item.identifier==SteamerId)
        {
            if (wok.identifier is not (StewPotId or BoilingPotId)) return "蒸笼只架在炖锅或煮锅上";
            if (HasPendingServings(wok)) return "先盛完下锅的余份";
            if (InStack(item)) return "先从原锅取下蒸笼";
            if (!TryGetPan(item,out _)) return "蒸笼记录不可读";
            return "蒸笼未放稳，检查锅位和物品锁";
        }
#if COOKING_WALL
        if (item.identifier==DoughPieceKey && ReadDough(item) is {Water:0,Oil:0})return "干粉先回白案和面";
#endif
        if (IsDryFlour(item)) return brief ? "先加水和面" : FlourUse(item);
        if (HasPendingServings(wok)) return "先盛完余份";
        const string fullLiquid = "液体已满", fullFood = "食材位已满", fullSpice = "调料位已满";
        long free = pan.LiquidCapacityMicroliters - pan.LiquidMicroliters;
        bool foodFull = pan.Ingredients.Count >= Pan.IngredientCapacity;
        bool spiceFull = pan.UsedSeasoningSlots >= Pan.SeasoningCapacity;

        if (IsBatter(item) && free < BatterWater) return "锅里还需 50 mL 液体空间";
        if (item.identifier == LidId)
            return FindInstalledStove(wok)==null ? "先把锅放上灶" : "没盖上锅盖";
        if (item.identifier == LadleId)
        {
            if (pan.LiquidMicroliters==0) return "锅里没汤";
#if COOKING_WALL
            if (StarterGesture() && !pan.CanReserveStarter)
            {
                if (pan.StarterSlots>0 || pan.BrothTags.GetValueOrDefault(StarterBroth.Used)>0) return "已用底汤，不能再留底";
                if (pan.LooseItems.Count>0) return "请先捞出杂物再留底";
                return "缺少可留底的高汤来源";
            }
#endif
            return "缺可用的空搪瓷碗";
        }
        if (item.identifier == SpatulaId) return pan.IngredientCount==0 && pan.LiquidMicroliters==0 ? "没有食材可翻或汤汁可拌" : "没搅动";
        if (item.identifier == BowlId && WaterHelper.GetCurrentCapacityUL(item)==0)
            return brief ? "拖锅到碗上" : "舀汤拖汤勺，倒汤拖锅到碗上，装菜用空盘。";
        if (item.identifier == PackagerId) return "拖锅进包装机锅位";
        if (item.identifier == BoardId)
            return foodFull ? fullFood : BoardCount(item) == 0 ? "备菜板上没有食材" : "请检查食材能否取出或下锅";
        if (item.identifier == KnifeId) return "请在备菜板上切";
#if COOKING_WALL
        if (spiceJars.TryGetValue(item,out var jar))
        {
            if (!JarDose(jar,out _)) return jar.childItems.Count==0 ? "调料瓶空了" : "调料取不出";
            return spiceFull ? fullSpice : "没撒入调料";
        }
#endif
        if (item.identifier == "cooking_stolen_paste")
            return !CanUsePaste(item) ? "营养膏挤不出" : foodFull ? fullFood : "没挤进锅";
        if (IsWok(item))
        {
            if (HasPendingServings(item)) return "先盛完余份";
            if (!TryGetPan(item,out var source)) return "来源锅不可读";
            if (source.IsCovered) return "先揭开来源锅";
            if (source.LiquidMicroliters==0) return "来源锅没液体";
            return free<=0 ? fullLiquid : "没倒进锅";
        }
        if (LooseTrace(item)!=null)
        {
            if (item.unitCount!=1) return "请先分成单件";
            if (item.shape.width>6 || item.shape.height>6 || item.GetItemSize()>16) return "物件太大";
            return spiceFull ? "调料杂物位已满" : "物件放不进锅";
        }
        if (item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))
        {
            if (item.unitCount!=1) return "请先分成单件";
            if (WaterHelper.GetCurrentCapacityUL(item)<=0) return "容器是空的";
#if COOKING_WALL
            if (PendingStarter(item))
            {
                if (spiceFull) return "底汤需要一个空调料位";
                if (free<WaterHelper.GetCurrentCapacityUL(item)) return "整份底汤装不下";
            }
#endif
            if (free<=0) return fullLiquid;
            return !IsCookingLiquid(item) ? "液体成分未知" : "没倒进锅";
        }
        if (item.identifier == CharcoalId)
            return ReadCharcoal(item)==null ? "焦炭记录无效" : spiceFull ? fullSpice : "没放入焦炭";
        if (IsFinishedFood(item))
        {
            var serving = ReadServing(item);
            if (serving == null || serving.IsConsumed) return "成品记录无效";
            if (serving.IsEmpty) return "空份不能回锅";
            if (!ServingOriginalsMatch(item,serving)) return "随菜物件不符";
            if (foodFull) return fullFood;
            if (serving.LooseItems.Count > Pan.SeasoningCapacity - pan.UsedSeasoningSlots)
                return spiceFull ? "调料杂物位已满" : "杂物位不足";
            long required = serving.WaterMicroliters + serving.OilMicroliters;
            if (required > free) return free<=0 ? fullLiquid : "汤汁装不下";
            return "没能回锅";
        }
        if (IsSeasoning(item)) return spiceFull ? fullSpice : "没放入调料";
        if (IsFood(item)) return foodFull ? fullFood : "没放入食材";
        return "不能放进锅";
    }

    internal static bool DropWithFeedback(GameItem wok, GameItem carried, out string failure,
        bool reverse = false, bool lifted = false, bool brief = false)
    {
        if (carried.identifier == LadleId)
        {
            if (!ResolveDrop(wok,carried,lifted,out var bowl) || bowl==null)
            {
                failure=ReheatFailure(wok,carried,brief);
                return false;
            }
            bool served=TryUseLadle(wok,carried,bowl);
            failure=served ? "" : "没舀出汤，请检查碗和锅内记录";
            return served;
        }
        bool done=TryDrop(wok,carried,reverse,lifted);
        failure=done ? "" : ReheatFailure(wok,carried,brief);
        return done;
    }

    internal static bool TryDrop(GameItem wok, GameItem carried, bool reverse = false, bool lifted = false)
    {
#if COOKING_WALL
        SubstituteBowlSource(ref carried);
#endif
        var basket=Basket(wok);
        if (basket!=null&&!PourToBase(carried))return TryDrop(basket,carried,reverse,lifted);
        if (!ResolveDrop(wok, carried, lifted,out var bowl))
            return false;
        if (carried.identifier==SteamerId) return FitBasket(wok,carried);
        if (carried.identifier == BoardId)
            return boards.TryGetValue(carried, out var board) && board.Pour(wok);
        if (carried.identifier == LidId) return TryFitLid(wok,carried);
        if (carried.identifier == LadleId) return bowl!=null && TryUseLadle(wok,carried,bowl);
#if COOKING_WALL
        if (spiceJars.TryGetValue(carried, out var jar))
            return JarDose(jar, out var dose) && TryDrop(wok, dose!, reverse);
#endif
        if (carried.identifier == "cooking_stolen_paste") return DispensePaste(carried, wok);
        if (carried.identifier == SpatulaId)
        {
            bool stirred = Stir(wok, reverse);
            if (stirred) LastDropFrame = Time.frameCount;
            return stirred;
        }

        var binding = woks.GetValue(wok, _ => throw new InvalidOperationException("Wok storage is unavailable."));
        if (!CheckNativeParts(wok, binding))
            return false;
        var pan = binding.Pan;
        if (basket!=null && SteamWater(wok,pan,basket,carried,true)!="")return false;
        if (LooseTrace(carried) is { } trace)
        {
            bool placedLoose = TryPlaceLoose(wok, binding, carried, trace);
            if (placedLoose)
            {
                bool hot = binding.Pan.BodyTemperatureCelsius >= 85.0;
                if (hot) CookingAudio.PlaySizzleBurst(0.65f);
#if COOKING_WALL
                WallPreview.TriggerPanSplash(wok, hot);
#endif
            }
            return placedLoose;
        }
        if (IsWok(carried) && TryGetPan(carried, out var source))
        {
            if (!woks.TryGetValue(carried, out var sourceBinding) || !CheckNativeParts(carried, sourceBinding))
                return false;
            long transfer = Math.Min(source.LiquidMicroliters, pan.LiquidCapacityMicroliters - pan.LiquidMicroliters);
            MeasurePour(carried,wok,ref transfer);
            if(transfer<=0)return false;
            var stagedSource = StagePan(source);
            var stagedTarget = StagePan(pan);
            bool ok = stagedSource.TryTransferLiquid(stagedTarget, transfer, LiquidTool.Pour) &&
                CommitLiquidChange(carried, sourceBinding, stagedSource, wok, binding, stagedTarget);
            if (ok)
            {
                CookingAudio.PlayPour(oil: false);
                bool hot = stagedTarget.BodyTemperatureCelsius >= 90.0;
                if (hot) CookingAudio.PlaySizzleBurst(0.75f);
#if COOKING_WALL
                WallPreview.TriggerPanSplash(wok, hot);
#endif
            }
            return ok;
        }
        else if (carried.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))
        {
            var staged = StagePan(pan);
            var snapshot = new NativeVesselSnapshot(carried);
            if (!TryMeasuredPourIn(carried, staged, snapshot,wok))
                return false;
            if (CommitLiquidChange(wok, binding, staged))
            {
                LastDropFrame = Time.frameCount;
                bool isOil = Oils.ContainsKey(carried.identifier);
                CookingAudio.PlayPour(oil: isOil);
                bool hot = staged.BodyTemperatureCelsius >= 90.0;
                if (hot) CookingAudio.PlaySizzleBurst(isOil ? 0.88f : 0.72f);
#if COOKING_WALL
                WallPreview.TriggerPanSplash(wok, hot);
#endif
                return true;
            }
            snapshot.Restore(carried);
            return false;
        }
        else
        {
            var staged = StagePan(pan);
            if (IsBatter(carried) && !carried.IsTag(RecoveredTag) && !PreparationRules.AddBatterWater(carried.ReadTagString(BatterTag),staged)) return false;
            int part;
            if (carried.identifier == CharcoalId)
                part = ReadCharcoal(carried) is { } charcoal ? -(staged.AddCharcoalSeasoning(charcoal)?.Slot ?? 0) : 0;
            else if (IsSeasoning(carried))
                part = -(AddSeasoning(staged, carried)?.Slot ?? 0);
            else if (IsFinishedFood(carried))
                return ReturnServing(wok,binding,carried,staged);
            else
                part = TryLoadFood(staged, carried) is { } ingredient ? (int)ingredient.Slot + 1 : 0;
            if(part==0)return false;
            if(part<0 && IsSpicePack(carried.identifier) && pan.Seasonings.Any(s=>s.Slot==-part))
            {
                if(!UseExtraDose(carried,()=>CommitLiquidChange(wok,binding,staged)))return false;
                TraceProcessedDrop(wok,carried);
                return true;
            }
            if(!PlaceSinglePortion(carried,binding.Storage,part))return false;
            binding.Pan = pan = staged;
            binding.ExpectedParts = CaptureNativeParts(binding);
        }
        Save(wok, pan);
        TraceProcessedDrop(wok, carried);
        bool isHotPan = pan.BodyTemperatureCelsius >= 85.0;
        if (isHotPan) CookingAudio.PlaySizzleBurst(pan.OilMicroliters > 0 ? 0.92f : 0.70f);
#if COOKING_WALL
        WallPreview.TriggerPanSplash(wok, isHotPan);
#endif
        return true;
    }

    static partial void TraceProcessedDrop(GameItem wok, GameItem carried);

    internal static GameItem? FindTransferableIngredient(GameItem wok, IngredientSlot slot)
    {
        if (!GeneralHelper.IsItemEffectivelyOwned(wok) || !woks.TryGetValue(wok, out var source) ||
            source.Unreadable || source.Servings.Count != 0 || source.Pan.IsCovered)
            return null;
        if (!source.Pan.CanTransferIngredient(slot))
            return null;
        return source.Storage.childItems.Find(item => item.ReadTagInt(PartTag) == (int)slot + 1);
    }

    internal static bool CanReceiveIngredient(GameItem wok, GameItem other) =>
        !ReferenceEquals(wok, other) && GeneralHelper.IsItemEffectivelyOwned(other) &&
        woks.TryGetValue(other, out var target) && !target.Unreadable && target.Servings.Count == 0 &&
        !target.Pan.IsCovered && target.Pan.Ingredients.Count < Pan.IngredientCapacity;

    internal static bool TryTransferIngredient(GameItem wok, IngredientSlot slot, GameItem native, GameItem other)
    {
        if (!ReferenceEquals(FindTransferableIngredient(wok, slot), native) || !CanReceiveIngredient(wok, other) ||
            !woks.TryGetValue(wok, out var source) || !woks.TryGetValue(other, out var target) ||
            !CheckNativeParts(wok, source) || !CheckNativeParts(other, target))
            return false;
        var stagedSource = StagePan(source.Pan);
        var stagedTarget = StagePan(target.Pan);
        var stagedIngredient = stagedSource.Ingredients.First(item => item.Slot == slot);
        if(!stagedSource.TryTransferIngredient(slot,stagedTarget))return false;
        return WithRetiredSpices(source,stagedSource,()=>
        {
            if(!MoveIntoPan(native,target.Storage,(int)stagedIngredient.Slot+1))return false;
            source.Pan=stagedSource;
            target.Pan=stagedTarget;
            source.ExpectedParts=CaptureNativeParts(source);
            target.ExpectedParts=CaptureNativeParts(target);
            Save(wok,source.Pan);
            Save(other,target.Pan);
            TraceProcessedDrop(other,native);
            return true;
        });
    }

    private static bool IsFood(GameItem item) =>
        !IsPantryPack(item) && FreshForKitchen(item) && (item.IsGameItemType(TypeHelper.FOOD) || item.IsTag(FoodItemHelper.CALORIE_VALUE_TAG) || NativeFoodProfiles.CulinaryItem(item));

    // In 1.0.1.5 SetValue writes unitValue only. This path is for raw food and spices.
    private static decimal BaseCost(GameItem item) => ServingPlan.IngredientCost(item.unitBaseValue, item.unitValue);

    private static Pan StagePan(Pan pan)
    {
        var staged = Pan.RestoreState(pan.Kind, pan.CaptureState());
        staged.IsOnStove = pan.IsOnStove;
        return staged;
    }

    private static bool PlaceSinglePortion(GameItem item, GameGridInventory storage, int part)
    {
        if (part < 0 && IsSpicePack(item.identifier))
            return PlaceSpice(item, storage, part);
        if (item.unitCount <= 1)
            return MoveIntoPan(item, storage, part);
        if (item.contentWindow != null || item.examineWindow != null)
            return false;

        // CloneLinked copies instance tags and quality on 1.0.1.5. Creating by ID would lose them.
#pragma warning disable CS0618
        var single = item.CloneLinked().SetUnitCount(1);
#pragma warning restore CS0618
        if (!MoveIntoPan(single, storage, part))
        {
            single.Destroy();
            return false;
        }
        item.SetUnitCount(item.unitCount - 1);
        return true;
    }

    private static bool MoveIntoPan(GameItem item, GameGridInventory storage, int part)
    {
        bool hadPart = item.IsTag(PartTag);
        int originalPart = item.ReadTagInt(PartTag);
        item.ModifyTag(PartTag, tag => tag.Enable().SetInt(part), false);
        bool wasLocked = storage.overrideLockInsert;
        storage.overrideLockInsert = false;
        try
        {
            if (MoveItem(item, storage))
            {
                item.ModifyTag(PartIdentityTag, tag => tag.Enable().SetString(Guid.NewGuid().ToString("N")), false);
                return true;
            }
            item.ModifyTag(PartTag, tag =>
            {
                tag.SetInt(originalPart);
                if (!hadPart) tag.Disable();
            }, false);
            return false;
        }
        finally
        {
            storage.overrideLockInsert = wasLocked;
        }
    }

    private static bool MoveItem(GameItem item, GameInventory? destination)
    {
        var origin = item.parentInventory;
        if (destination == null || ReferenceEquals(origin, destination))
            return false;
        bool unlockOrigin = origin?.identifier == ModEntry.Id + ".pan_storage" && origin.overrideLockRemove;
        if (unlockOrigin)
            origin!.overrideLockRemove = false;
        try
        {
            return MoveItemUnlocked(item, destination, origin);
        }
        finally
        {
            if (unlockOrigin)
                origin!.overrideLockRemove = true;
        }
    }

    private static bool MoveItemUnlocked(GameItem item, GameInventory destination, GameInventory? origin)
    {
        var oldPlacement = item.modifiedShape;
        var slot = destination.TryFindOneValidInventorySlot(item);
        if (slot == null || slot.inventory != destination || !ReferenceEquals(slot.item, item) ||
            slot.itemGridShape == null || slot.targetItem != null || slot.numTransfer < item.unitCount ||
            (origin != null && !origin.Expel(item)))
            return false;
        // The native slot copies the transform to modifiedShape before inventory callbacks run.
        // SetShape would replace the base sprite footprint and keep the old grid position.
        if (slot.AcceptUnchecked() > 0)
            return true;
        item.modifiedShape = oldPlacement;
        origin?.UncheckedAccept(item);
        return false;
    }


    private static bool IsCookingLiquid(GameItem vessel)
    {
        int[] parts = WaterHelper.GetLiquidParts(vessel);
        bool cookingCarrier = false;
        for (int index = 0; index < parts.Length; index++)
        {
            if (parts[index] <= 0)
                continue;
            string id = Liquid.Liquids[index].identifier;
            if (!NativeLiquidProfiles.All.ContainsKey(id))
                return false;
            cookingCarrier = true;
        }
        return cookingCarrier;
    }

    // One sealed MOD oil lot is 250 mL. Unknown native fat has provenance
    // too, but it must not count as a solid, taste tag, price or seasoning.
    private const string UnmarkedOil = "未标来源油脂";
    private static MaterialState NativeOilMaterial(long oil)
    {
        var material = new MaterialState();
        if (oil > 0) material.SourceAmounts[UnmarkedOil] = oil / 250000m;
        return material;
    }

    private static PortionContents RawLiquid(IEnumerable<KeyValuePair<string,int>> parts)
    {
        var raw = parts.Where(p => p.Value > 0).GroupBy(p => p.Key)
            .ToDictionary(g => g.Key, g => g.Sum(p => (long)p.Value));
        var material = NativeOilMaterial(raw.GetValueOrDefault(Liquid.LIQUID_FAT));
        DrinkBatch.AddRawProperties(material, raw);
        return new PortionContents(cost: DrinkBatch.RawWaterCost(raw), material: material);
    }

    private static bool TryPourIn(GameItem vessel, Pan pan, NativeVesselSnapshot snapshot) =>
        TryMeasuredPourIn(vessel,pan,snapshot,null);

    private static long PourLimit(GameItem vessel,long before,long free)
    {
        long fat=vessel.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_FAT));
        bool shift=Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        return fat>0 && fat*2>=before ? shift?50_000L:20_000L : shift?free:100_000L;
    }

    private static bool TryMeasuredPourIn(GameItem vessel,Pan pan,NativeVesselSnapshot snapshot,GameItem? destination)
    {
        if (vessel.unitCount != 1 || (vessel.identifier == BowlId && vessel.parentInventory != null &&
            ReferenceEquals(vessel.parentInventory, EmporiumEntry.Instance?.soldElement)))
            return false;
        long before = snapshot.Volume;
        long free = pan.LiquidCapacityMicroliters - pan.LiquidMicroliters;
        if (before <= 0 || free <= 0)
            return false;
#if COOKING_WALL
        var starter=ReadVessel(vessel,snapshot);
        bool useStarter=starter?.Tags.GetValueOrDefault(StarterBroth.Pending)>0;
        if(useStarter && !pan.CanAddStarter(before))return false;
#endif
        long stepLimit=PourLimit(vessel,before,free);
        if(destination!=null)MeasurePour(vessel,destination,ref stepLimit);
#if COOKING_WALL
        if(useStarter)stepLimit=before;
#endif
        int amount = (int)Math.Min(before, Math.Min(free, stepLimit));
        if (amount <= 0)
            return false;
        double temperature = NativeLiquidTemperature(vessel);
#if (COOKING_WALL || VESSEL_TEST)
        using var ownLedger = new KitchenVesselWrite(vessel);
        snapshot.RememberWaterLabel(vessel);
#endif
        var saved = ReadVessel(vessel, snapshot);
        try
        {
            var removed = WaterHelper.RemoveAndReturn(vessel, amount);
            long oil = removed.Where(part => part.Key == Liquid.LIQUID_FAT).Sum(part => (long)part.Value);
            long water = removed.Sum(part => (long)part.Value) - oil;
            if (water < 0 || oil < 0 || water + oil != amount ||
                WaterHelper.GetCurrentCapacityUL(vessel) != before - amount ||
                !snapshot.DebitsMatch(vessel, removed) ||
                !ReceiveFromVessel(vessel, pan, snapshot, temperature, saved, removed, water, oil))
            {
                snapshot.Restore(vessel);
                return false;
            }
            return true;
        }
        catch (Exception error)
        {
            snapshot.Restore(vessel);
            log?.Log($"[COOKING_LIQUID_IN_FAILED] {error.Message}");
            return false;
        }
    }

    private static bool ReceiveFromVessel(GameItem vessel, Pan pan, NativeVesselSnapshot snapshot, double temperature,
        VesselState? saved, IEnumerable<KeyValuePair<string, int>> removed, long water, long oil)
    {
        long before = snapshot.Volume;
        decimal share = saved == null ? 0 : Math.Min(1m, (decimal)(water + oil) / Math.Max(before, saved.Volume));
        long beforeOil = snapshot.Parts.Where((_, i) => Liquid.Liquids[i].identifier == Liquid.LIQUID_FAT).Sum();
        var contents = saved?.ShareLiquid(before - beforeOil, beforeOil, water, oil) ?? RawLiquid(removed);
        var carried = saved == null ? NativeLiquidProfiles.Tastes(removed) : saved.TasteShare(contents,share);
        var solutes = removed.Where(x => x.Value > 0 && x.Key != Liquid.LIQUID_WATER && x.Key != Liquid.LIQUID_FAT)
            .GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Sum(x => (long)x.Value));
#if COOKING_WALL
        bool starter=saved?.Tags.GetValueOrDefault(StarterBroth.Pending)>0;
        if(starter)
        {
            if(water+oil!=before || !pan.CanAddStarter(before))return false;
            var tags=new Dictionary<string,decimal>(contents.Tags);
            tags.Remove(StarterBroth.Pending);
            tags[StarterBroth.Used]=1;
            contents=new PortionContents(tags,contents.Effects,contents.Cost,contents.Calories,contents.Sources,
                contents.WasIrradiated,contents.ProcessingHistory,contents.Material);
        }
#endif
        var incoming = new LiquidPortion(water, oil, temperature, temperature, carried, contents)
            { NativeSolutes = Pan.ValidateSolutes(solutes, water) };
        if (!pan.TryReceiveLiquid(incoming))
            return false;
#if COOKING_WALL
        if(starter){pan.CountStarter();SaveVessel(vessel,null);return true;}
#endif
        saved?.Consume(water + oil, carried, contents);
        SaveVessel(vessel, saved);
        return true;
    }

    // Only release of a physically dragged pot authorizes a momentary lift.
    // Leave the live stove slot and heat alone, including on transaction failure.
    private static bool CanLiftPan(GameItem wok) =>
        wok.unitCount == 1 && wok.parentInventory is { } origin && !origin.IsRemoveLocked() &&
        origin.childItems.Contains(wok) && wok.MayRemove() && wok.MaxNumRemove() >= 1;

    private static bool CanPourOut(GameItem wok, GameItem vessel) =>
        !AttachedToStove(wok) && CanFillVessel(wok,vessel);

    private static bool CanFillVessel(GameItem wok, GameItem vessel) =>
        !HasPendingServings(wok) && GeneralHelper.IsItemEffectivelyOwned(wok) &&
        vessel != null && vessel.unitCount == 1 && vessel.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) &&
#if COOKING_WALL
        !DoughInBowl(vessel) &&
#endif
        GeneralHelper.IsItemEffectivelyOwned(vessel) && WaterHelper.GetFreeCapacity(vessel) > 0 &&
        (WaterHelper.GetCurrentCapacityUL(vessel) == 0 || IsCookingLiquid(vessel)) &&
        woks.TryGetValue(wok, out var binding) && !binding.Unreadable && !binding.Pan.IsCovered && binding.Pan.LiquidMicroliters > 0;

    internal static bool TryPourOut(GameItem wok, GameItem vessel, LiquidTool tool, bool lifted = false) =>
        tool == LiquidTool.Pour && (!lifted || CanLiftPan(wok)) && TransferToVessel(wok,vessel,tool,null,lifted);

    private static bool TransferToVessel(GameItem wok, GameItem vessel, LiquidTool tool, GameItem? ladle, bool lifted = false) =>
        TransferLiquidToVessel(wok,vessel,tool,ladle,lifted,false);
#if COOKING_WALL
    static partial void SubstituteBowlSource(ref GameItem carried);
#endif
    static partial void MeasurePour(GameItem from,GameItem to,ref long amount);
    private static bool TransferLiquidToVessel(GameItem wok,GameItem vessel,LiquidTool tool,GameItem? ladle,bool lifted,bool starter,long requested=long.MaxValue)
    {
        if (!CanFillVessel(wok, vessel) || !woks.TryGetValue(wok, out var binding) ||
            !UtensilRules.CanTransfer(binding.Pan,!lifted && AttachedToStove(wok),tool,ladle?.identifier == LadleId,EmptyBowl(vessel)) ||
            !CheckNativeParts(wok, binding))
            return false;
        var pan = StagePan(binding.Pan);
        var snapshot = new NativeVesselSnapshot(vessel);
        long before = snapshot.Volume;
        var previous = ReadVessel(vessel, snapshot);
        if (previous == null)
        {
            var raw = snapshot.Parts.Select((n,i) => new KeyValuePair<string,int>(Liquid.Liquids[i].identifier,n)).ToArray();
            var contents = RawLiquid(raw);
            previous = new VesselState { Volume = before, Material = contents.Material,
                Cost = contents.Cost, Tastes = NativeLiquidProfiles.Tastes(raw) };
        }
        long amount = Math.Min(requested,UtensilRules.Amount(pan,WaterHelper.GetFreeCapacity(vessel),tool));
        if(tool==LiquidTool.Pour)MeasurePour(wok,vessel,ref amount);
        if(amount<=0)return false;
        if(starter && (!pan.CanReserveStarter || before!=0 || vessel.identifier!=BowlId))return false;
        if (!pan.TryTakeLiquid(amount, tool, out var liquid))
            return false;
#if COOKING_WALL
        using var pass=BowlFilter.At(vessel);
#endif
        try
        {
#if (COOKING_WALL || VESSEL_TEST)
            using var ownLedger = new KitchenVesselWrite(vessel);
            snapshot.RememberWaterLabel(vessel);
#endif
#if COOKING_WALL
            if(pass!=null)
            {
                if(!pass.Apply(ref liquid))return false;
                amount=liquid!.TotalMicroliters;
            }
#endif
            previous.Receive(liquid!);
            if(starter)
            {
                if(StarterBroth.Name(previous.Tags)=="" || previous.Material.DustUnits>0 || previous.Material.OreWaterUl>0 ||
                    previous.Tags.GetValueOrDefault(StarterBroth.Used)>0)return false;
                if(previous.Material.IngredientAmountsById.Any(p=>p.Value>0 && p.Key.StartsWith("cooking_earth_",StringComparison.Ordinal)))
                    return false;
                previous.Material.IngredientAmountsById.Clear();
                previous.Material.SolidTags.Clear();
                previous.Material.FishExtract=previous.Material.BoiledFishExtract=0;
                previous.Tags[StarterBroth.Pending]=1;
            }
            long pureWater = liquid!.WaterMicroliters - liquid.NativeSolutes.Values.Sum();
            if (pureWater > 0)
                WaterHelper.AddLiquid(vessel, Liquid.LIQUID_WATER, (int)pureWater);
            foreach (var part in liquid.NativeSolutes)
                WaterHelper.AddLiquid(vessel, part.Key, checked((int)part.Value));
            if (liquid.OilMicroliters > 0)
                WaterHelper.AddLiquid(vessel, Liquid.LIQUID_FAT, (int)liquid.OilMicroliters);
            var after = WaterHelper.GetLiquidParts(vessel);
            if (WaterHelper.GetCurrentCapacityUL(vessel) != before + amount ||
                after.Length != snapshot.Parts.Length || after.Where((part,index) =>
                {
                    string id = Liquid.Liquids[index].identifier;
                    long expected = id == Liquid.LIQUID_WATER ? pureWater : id == Liquid.LIQUID_FAT
                        ? liquid.OilMicroliters : liquid.NativeSolutes.GetValueOrDefault(id);
                    return (long)part - snapshot.Parts[index] != expected;
                }).Any())
            {
                snapshot.Restore(vessel);
                return false;
            }
            double finalTemperature = (snapshot.Temperature * before + liquid.MixedTemperatureCelsius * amount) / (before + amount);
#if COOKING_WALL
            if (vessel.identifier==DrinkCupId)
                finalTemperature=CupTemperature(snapshot.Temperature,before,liquid.MixedTemperatureCelsius,amount);
            else if (vessel.IsTag(TemperedTag))
                finalTemperature=TemperPhysics.Receive(snapshot.Temperature,before,liquid.MixedTemperatureCelsius,amount);
#endif
            vessel.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG, tag => tag.Enable().SetDouble(finalTemperature), false);
#if (COOKING_WALL || VESSEL_TEST)
            RefreshFilledWaterLabel(vessel);
#endif
            SaveVessel(vessel, previous);
        }
        catch (Exception error)
        {
            snapshot.Restore(vessel);
            log?.Log($"[COOKING_LIQUID_OUT_FAILED] {error.Message}");
            return false;
        }
        if (CommitLiquidChange(wok, binding, pan))
        {
#if COOKING_WALL
            if(pass!=null)pass.Committed=true;
#endif
            return true;
        }
        snapshot.Restore(vessel);
        return false;
    }

    private static double NativeLiquidTemperature(GameItem vessel)
    {
        double value = vessel.IsTag(ChemicalHelper.CONTAINER_TEMP_TAG) ?
            vessel.ReadTagDouble(ChemicalHelper.CONTAINER_TEMP_TAG) : 26;
        return double.IsNaN(value) || double.IsInfinity(value) ? 26 : Math.Clamp(value, -273.15, 1000);
    }

    private static VesselState? ReadVessel(GameItem vessel, NativeVesselSnapshot snapshot)
    {
        string stored = vessel.ReadTagString(VesselStateTag);
        if (string.IsNullOrEmpty(stored))
            return null;
        try
        {
            var state = JsonConvert.DeserializeObject<VesselState>(stored);
            return state is { } && state.IsCurrent(snapshot) ? state : null;
        }
        catch (JsonException error)
        {
            log?.Log($"[COOKING_LIQUID_RESTORE_FAILED] {error.Message}");
            return null;
        }
    }

    private static void SaveVessel(GameItem vessel, VesselState? state)
    {
        long volume = WaterHelper.GetCurrentCapacityUL(vessel);
        if (volume > 0 && state != null)
        {
            state.Volume = volume;
            state.NativeParts = WaterHelper.GetLiquidParts(vessel).ToArray();
        }
        vessel.ModifyTag(VesselStateTag, tag => tag.Enable().SetString(
            volume > 0 && state != null ? JsonConvert.SerializeObject(state) : ""), false);
        RefreshBowl(vessel);
#if COOKING_WALL
        CheckOvernightLedger(vessel);
        // Native liquid callbacks fire before the new source ledger exists.
        // Refresh again at the transaction boundary after both are committed.
        if (vessel.identifier is DrinkCupId or DrinkBottleId || Oils.ContainsKey(vessel.identifier)) RefreshVesselLook(vessel);
#endif
    }

    private sealed partial class NativeVesselSnapshot
    {
        private readonly bool hadTemperature;
        private readonly double rawTemperature;
        private readonly string metadata;
#if COOKING_WALL
        private readonly OvernightStamp overnight;
        internal void RestoreOvernight(GameItem vessel) => WriteOvernight(vessel, overnight);
#endif

        internal NativeVesselSnapshot(GameItem vessel)
        {
            Parts = WaterHelper.GetLiquidParts(vessel).ToArray();
            Volume = WaterHelper.GetCurrentCapacityUL(vessel);
            hadTemperature = vessel.IsTag(ChemicalHelper.CONTAINER_TEMP_TAG);
            rawTemperature = vessel.ReadTagDouble(ChemicalHelper.CONTAINER_TEMP_TAG);
            Temperature = NativeLiquidTemperature(vessel);
            metadata = vessel.ReadTagString(VesselStateTag);
#if COOKING_WALL
            overnight = ReadOvernight(vessel);
#endif
        }

        internal int[] Parts { get; }
        internal long Volume { get; }
        internal double Temperature { get; }

        // A native pour can trigger container callbacks. Check the measured
        // debit of each ID, not just the net capacity, before importing flavor.
        internal bool DebitsMatch(GameItem vessel, IEnumerable<KeyValuePair<string,int>> removed)
        {
            var after = WaterHelper.GetLiquidParts(vessel);
            if (after.Length != Parts.Length) return false;
            var debit = new Dictionary<string,long>(StringComparer.Ordinal);
            foreach (var part in removed)
            {
                if (part.Value < 0) return false;
                if (part.Value > 0) debit[part.Key] = debit.GetValueOrDefault(part.Key) + part.Value;
            }
            for (int i = 0; i < after.Length; i++)
            {
                string id = Liquid.Liquids[i].identifier;
                if (after[i] < 0 || (long)Parts[i] - after[i] != debit.GetValueOrDefault(id)) return false;
                debit.Remove(id);
            }
            return debit.Count == 0;
        }

        internal void Restore(GameItem vessel)
        {
#if (COOKING_WALL || VESSEL_TEST)
            using var ownLedger = new KitchenVesselWrite(vessel);
#endif
            WaterHelper.EmptyContainer(vessel);
            for (int i = 0; i < Parts.Length; i++)
                if (Parts[i] != 0)
                    WaterHelper.AddLiquid(vessel, Liquid.Liquids[i].identifier, Parts[i]);
#if (COOKING_WALL || VESSEL_TEST)
            RestoreWaterLabel(vessel);
#endif
            vessel.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG,
                tag => { if (hadTemperature) tag.Enable().SetDouble(rawTemperature); else tag.Disable(); }, false);
            vessel.ModifyTag(VesselStateTag, tag => tag.Enable().SetString(metadata), false);
#if COOKING_WALL
            RestoreOvernight(vessel);
#endif
            RefreshBowl(vessel);
#if COOKING_WALL
            if (vessel.identifier is DrinkCupId or DrinkBottleId || Oils.ContainsKey(vessel.identifier)) RefreshVesselLook(vessel);
#endif
        }
    }

    private sealed class VesselState : VesselLedger
    {
        internal bool IsCurrent(NativeVesselSnapshot snapshot) =>
            snapshot.Volume > 0 && Volume == snapshot.Volume &&
            (NativeParts == null || NativeParts.SequenceEqual(snapshot.Parts)) &&
            Cost >= 0 && Calories >= 0 && Tastes != null && Tags != null && Effects != null &&
            Sources != null && Processing != null && Material != null &&
            Material.OreWaterUl >= 0 && Material.FoodWaterUl >= 0 && Material.DustUnits >= 0 &&
            Material.AddedSaltUnits >= 0 && Material.OilCost >= 0 && Material.OilCost <= Cost &&
            Material.SourceAmounts != null && Material.DrinkWeights != null &&
            IngredientOrigin.Valid(Material,snapshot.Parts.Where((_,i)=>Liquid.Liquids[i].identifier==Liquid.LIQUID_FAT).Sum()) &&
            (NativeParts != null || (!Soup.IsSoup(Volume, Material, Tags) && Material.DustUnits == 0 && Material.AddedSaltUnits == 0)) &&
            Tastes.All(pair => pair.Value >= 0 && !string.IsNullOrWhiteSpace(pair.Key)) &&
            Tags.All(pair => pair.Value >= 0 && !string.IsNullOrWhiteSpace(pair.Key)) &&
            Effects.All(pair => pair.Value >= 0 && !string.IsNullOrWhiteSpace(pair.Key));
    }
}
