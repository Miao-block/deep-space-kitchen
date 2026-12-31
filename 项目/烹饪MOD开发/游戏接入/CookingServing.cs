using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string FinishedTag = ModEntry.Id + ".finished.v1";
    private const string ServingQueueTag = ModEntry.Id + ".servings.v1";
    private const string PortionChoiceTag = ModEntry.Id + ".portions";
    private const string ServingDayTag = ModEntry.Id + ".servings_day";
    private const string MadeDayTag = ModEntry.Id + ".made_day";

    internal static bool IsFinishedFood(GameItem item) => item.identifier is PlatedFoodId or PackagedFoodId;

    private static GameItem MakeFinishedFood(string id, string name)
    {
        const string description = "待出锅的批次。";
        var item = id == PackagedFoodId ? MakeFood(id, name, description, id) : MakeTool(id, name, description);
        if (id == PlatedFoodId)
            item.SetGameItemType(TypeHelper.NOT_FOR_RESALE);
        AttachServingStorage(item);
        item.onLoaded += loaded =>
        {
            // Old packaged and plated descriptions are saved independently of the recipe.
            if (loaded.shortDescription?.Contains(IngredientDisplay.LegacyApple) == true)
                loaded.shortDescription = loaded.shortDescription.Replace(IngredientDisplay.LegacyApple, IngredientDisplay.Apple);
            if (ReadServing(loaded) is { } portion)
            {
                EnsurePlatedMarketType(loaded, portion);
#if COOKING_WALL
                if (OvernightProduct(loaded) is ColdRecipe.Pudding or ColdRecipe.Root)
                    loaded.SetName("盘装" + portion.Name);
#endif
                if (loaded.shortDescription is { } text)
                {
                    text = ServingPlan.RefreshReview(text, portion);
                    if (loaded.identifier == PlatedFoodId && loaded.IsTag(FoodItemHelper.CALORIE_VALUE_TAG) &&
                        loaded.ReadTagInt(FoodItemHelper.CALORIE_VALUE_TAG) == portion.Calories)
                        text = ServingPlan.RemoveLegacyPlateCalories(text, portion);
                    loaded.shortDescription = text;
                }
                ApplyServingIcon(loaded, loaded.identifier == PackagedFoodId, portion);
            }
        };
        return item.SetStack(1);
    }

    internal static IEnumerable<GameItem> AvailableWoks() => OwnedItems().Where(IsWok);

    internal static bool HasPendingServings(GameItem wok) =>
        woks.TryGetValue(wok, out var binding) && binding.Servings.Count != 0;

    internal static int AvailablePortionCount(GameItem wok) =>
        woks.TryGetValue(wok, out var binding) && !binding.Unreadable
            ? ServingPlan.Count(binding.Pan, binding.PortionChoice, binding.Servings.Count)
            : 0;

    internal static void SetPortionCount(GameItem wok, int choice)
    {
        if (!woks.TryGetValue(wok, out var binding) || binding.Unreadable ||
            !GeneralHelper.IsItemEffectivelyOwned(wok) ||
            !ServingPlan.CanSelect(binding.Pan, choice, binding.Servings.Count))
            return;
        binding.PortionChoice = choice;
        Save(wok, binding.Pan);
    }

    internal static bool TryFinish(GameItem wok, bool package, GameItem? receiver, out string message,
        bool allRemaining = false)
    {
        if (!package && Basket(wok) is { } basket) return TryFinish(basket,false,receiver,out message,allRemaining);
        message = "这口锅现在不能出餐。";
        if (receiver == null || !GeneralHelper.IsItemEffectivelyOwned(receiver) ||
            !GeneralHelper.IsItemEffectivelyOwned(wok) || !woks.TryGetValue(wok, out var binding) ||
            binding.Unreadable)
            return false;
        if (binding.Pan.IsCovered) { message = "先拿开锅盖。"; return false; }
        if (package && (!packagers.TryGetValue(receiver, out var slot) || !IsCounter(receiver) ||
            !ReferenceEquals(slot.childItem, wok)))
        {
            message = "请把机器摆上柜台，再把锅具放入机器锅位。";
            return false;
        }
        bool fromRack = !package && receiver.identifier == PlateRackId;
        if (fromRack && !CanPlateFromRack(receiver, wok))
        {
            message = "请检查盘架余量和锅内成品。";
            return false;
        }
        if (!package && !fromRack && (receiver.identifier != PlateId || receiver.unitCount != 1 ||
            receiver.parentInventory == null))
        {
            message = "请拖入一只空盘。";
            return false;
        }

        bool freezeBatch = binding.Servings.Count == 0;
        if (!CheckNativeParts(wok, binding) || freezeBatch && !binding.Pan.CanFinish)
        {
            message = "锅里没有可出餐的菜，或锅内记录不完整。";
            return false;
        }
        var pan = freezeBatch ? StagePan(binding.Pan) : binding.Pan;
        var queue = ServingPlan.Stage(pan, wok.name, binding.PortionChoice, binding.Servings);
        var shop = EmporiumEntry.Instance;
        if (shop == null || queue.Count == 0)
            return false;
        int count = package && allRemaining ? queue.Count : 1;
#if COOKING_WALL
        MachineDrive? drive=null;
        int seal=0;
        if (package)
        {
            if (!kitchenDrives.TryGetValue(receiver,out drive)) { message="未识别包装机"; return false; }
            if (drive.Problem(count) is { } error) { message=error; return false; }
            seal=MachineDrive.SealBonus(drive.Quality);
        }
#endif
        int madeDay = freezeBatch ? BatchProductionDay(binding) : binding.ServingDay;
        var outputs = new List<GameItem>(count);
        for (int i = 0; i < count; i++)
        {
            var serving = FinishedPortion.RestoreState(queue[i]).ForServing(package);
#if COOKING_WALL
            if(!package)serving=fromRack?TouchPlate(serving,26):ApplyPlate(serving,receiver);
            if (seal!=0)
            {
                var copy=serving.CaptureState();
                copy.Value=MachineDrive.SealValue(serving,seal);
                serving=FinishedPortion.RestoreState(copy);
            }
#endif
            var item = ModHelper.SpawnItem(package ? PackagedFoodId : PlatedFoodId);
            if (item == null)
            {
                DiscardOutputs(outputs);
                return false;
            }
            outputs.Add(item);
            WriteServing(item, serving, package, madeDay);
#if COOKING_WALL
            if (seal!=0) item.shortDescription+=$"\n封口品相 {seal:+0;-0}%（已计入本袋价值）";
#endif
            ModHelper.SetItemOwnerShip(item, true);
#if COOKING_WALL
            if (WallPreview.TryPlaceOnBench(wok, item)) continue;
#endif
            if (!MoveItem(item, shop.backInvinvElement) && !MoveItem(item, shop.invElement))
            {
                DiscardOutputs(outputs);
                message = "后柜台和背包空间不足，未取餐。";
                return false;
            }
        }

        var removed = new List<GameItem>();
        if (freezeBatch && !TryDetachNativeParts(binding, removed))
        {
            RollBackServings(binding, removed, outputs);
            return false;
        }
        bool AcceptPlate()
        {
#if COOKING_WALL
            if (package) return drive!.Draw(count);
#endif
            if (fromRack)
            {
                // No spare 2x2 slot is needed for an intermediate plate. Commit
                // exactly once, after placing the dish and checking its originals.
                if (!CanPlateFromRack(receiver, wok)) return false;
                SetPlateRackCount(receiver, GetPlateRackCount(receiver) - 1);
                return true;
            }
            return package || receiver.parentInventory?.Expel(receiver)==true;
        }
        bool accepted=freezeBatch && binding.Pan.LooseItems.Count!=0 ?
            ServeOriginals(binding,outputs[0],queue[0],AcceptPlate) : AcceptPlate();
        if (!accepted)
        {
            RollBackServings(binding, removed, outputs);
            message="装盘或封装失败，物件仍在原锅。";
            return false;
        }

        // Retain only the 1–4 released snapshot references until the commit succeeds.
        var issued = log == null ? null : queue.GetRange(0, count);
        // Stage() empties its copy only. The live pan still has every slot's
        // final readings until this commit swaps in that staged copy.
        var finishedPan = freezeBatch ? binding.Pan : null;
        queue.RemoveRange(0, count);
        binding.Pan = pan;
        binding.Servings = queue;
        binding.PortionChoice = 0;
        binding.ServingDay = madeDay;
        binding.ExpectedParts = CaptureNativeParts(binding);
        // Only commit the shutoff after accepting the plate and placing all outputs.
        // Single portions never entered the serving lock and retain continuous heat.
        if (!freezeBatch || queue.Count != 0)
            StopServingHeat(wok, pan);
        Save(wok, pan);
#if COOKING_WALL
        drive?.Completed();
#endif
        if (issued != null)
        {
            TraceProcessedRelease(wok, removed, issued, queue, outputs);
            TraceServingHeat(wok, finishedPan, removed, issued, queue, outputs);
        }
        foreach (var item in removed)
            item.Destroy();
        if (fromRack) PlayRackSound(merge: false);
        else if (!package) receiver.Destroy();
        message = package ? $"已封装 {count} 份。锅内余 {queue.Count} 份。" : $"已装盘。锅内余 {queue.Count} 份。";
        log?.Log($"[COOKING_SERVINGS] packaged={package}, released={count}, remaining={queue.Count}");
        if (issued != null)
            for (int i = 0; i < count; i++)
                TraceReleasedPortion(outputs[i], issued[i]);
        CookingAudio.PlayPlate(package);
        return true;
    }

    static partial void TraceProcessedRelease(GameItem wok, List<GameItem> removed,
        List<FinishedPortionState> issued, List<FinishedPortionState> pending, List<GameItem> outputs);
    static partial void TraceServingHeat(GameItem wok, Pan? finishedPan, List<GameItem> removed,
        List<FinishedPortionState> issued, List<FinishedPortionState> pending, List<GameItem> outputs);
    static partial void StopServingHeat(GameItem wok, Pan pan);
    static partial void TraceReleasedPortion(GameItem item, FinishedPortionState portion);

    private static bool NativePartsMatch(WokBinding binding, PanStoredPart[]? saved = null)
    {
        var expected = binding.Pan.Ingredients.Select(item => (int)item.Slot + 1)
            .Concat(binding.Pan.Seasonings.Select(seasoning => -seasoning.Slot)).Concat(binding.Pan.LooseItems.Keys);
        return PanStoredPart.MatchesWithLid(expected,CaptureNativeParts(binding),saved,
            binding.Pan.IsCovered,binding.Storage.childItems.Any(x=>x.identifier==SteamerId)?SteamerId:LidId,LidSlot);
    }

    private static PanStoredPart[] CaptureNativeParts(WokBinding binding) =>
        binding.Storage.childItems.Select(item => new PanStoredPart
        {
            Slot = item.ReadTagInt(PartTag), ItemId = item.identifier,
            Identity = item.ReadTagString(PartIdentityTag), Units = item.unitCount
        }).ToArray();

    private static bool LegacyPartsMatch(WokBinding binding)
    {
        foreach (var item in binding.Storage.childItems)
        {
            int slot = item.ReadTagInt(PartTag);
            if (slot == LidSlot && item.identifier == LidId) continue;
            if (Pan.IsLooseSlot(slot)) return false;
            if (slot < 0)
            {
                if (item.identifier == CharcoalId)
                {
                    if (ReadCharcoal(item) == null || binding.Pan.Seasonings.Single(part => -part.Slot == slot).Name != "焦炭")
                        return false;
                    continue;
                }
                if (!Seasonings.TryGetValue(item.identifier, out var definition) ||
                    definition.Name != binding.Pan.Seasonings.Single(part => -part.Slot == slot).Name)
                    return false;
                continue;
            }
            var ingredient = binding.Pan.Ingredients.Single(part => (int)part.Slot + 1 == slot);
            if (ingredient.IsPrepared)
            {
#if COOKING_WALL
                if(item.identifier==DoughPieceKey && ReadDough(item) is { } batch &&
                    batch.Name==ingredient.Name && ingredient.PreviousPreparation.Count==1 &&
                    ingredient.PreviousPreparation[0].Dough!=null && ingredient.SolidAmount==batch.Volume/100000m)
                    continue;
#endif
                if (ReadServing(item)?.Name != ingredient.Name)
                    return false;
            }
            else if (IsFinishedFood(item) || IsSeasoning(item) || IngredientDisplay.Canonical(item.name) != ingredient.Name ||
                ReadCut(item) != ingredient.Cut && StoredCut(item) != ingredient.Cut)
                return false;
        }
        return true;
    }

    private static int BatchProductionDay(WokBinding binding)
    {
        var solids = binding.Storage.childItems.Where(item => item.ReadTagInt(PartTag) > 0).ToArray();
        return solids.Length > 0 && solids.All(item => IsFinishedFood(item) && item.IsTag(MadeDayTag))
            ? solids.Min(item => item.ReadTagInt(MadeDayTag))
            : StoreStation.GetDayCounter();
    }

    private static void RollBackServings(WokBinding binding, List<GameItem> removed, List<GameItem> outputs)
    {
        RestoreNativeParts(binding, removed);
        DiscardOutputs(outputs);
    }

    private static bool TryDetachNativeParts(WokBinding binding, List<GameItem> removed, HashSet<int>? keepFrameSlots=null)
    {
        bool locked = binding.Storage.overrideLockRemove;
        binding.Storage.overrideLockRemove = false;
        try
        {
            foreach (var item in binding.Storage.childItems.ToArray())
            {
                if (item.identifier is LidId or SteamerId || Pan.IsLooseSlot(item.ReadTagInt(PartTag)) ||
                    (item.identifier==FishFrame.Id && keepFrameSlots?.Contains(item.ReadTagInt(PartTag))==true)) continue;
                if (!binding.Storage.Expel(item))
                    return false;
                removed.Add(item);
            }
            return true;
        }
        finally
        {
            binding.Storage.overrideLockRemove = locked;
        }
    }

    private static void RestoreNativeParts(WokBinding binding, List<GameItem> removed)
    {
        bool locked = binding.Storage.overrideLockInsert;
        binding.Storage.overrideLockInsert = false;
        try
        {
            foreach (var item in removed)
                if (!binding.Storage.UncheckedAccept(item))
                {
                    binding.Unreadable = true;
                    log?.Log($"[COOKING_ROLLBACK_FAILED] {item.identifier}");
                }
        }
        finally
        {
            binding.Storage.overrideLockInsert = locked;
        }
    }

    private static void DiscardOutputs(List<GameItem> outputs)
    {
        foreach (var item in outputs)
        {
            item.parentInventory?.Expel(item);
            item.Destroy();
        }
    }

    // Shelf pricing reads tags; the negotiation table matches itemTypes.
    // SetGameItemType supplies both. SaveManager restores both from the save,
    // so old plates need the same repair after their recipe is validated.
    private static void EnsurePlatedMarketType(GameItem item, FinishedPortion serving)
    {
        if (item.identifier != PlatedFoodId || serving.IsEmpty || serving.IsSeasoningOnly || serving.IsCharcoal) return;
        if (!item.IsGameItemType(TypeHelper.NOT_FOR_RESALE) || !item.IsTag(TypeHelper.NOT_FOR_RESALE))
            item.SetGameItemType(TypeHelper.NOT_FOR_RESALE);
        if (!item.IsGameItemType(TypeHelper.FOOD) || !item.IsTag(TypeHelper.FOOD))
            item.SetGameItemType(TypeHelper.FOOD);
    }

    private static void WriteServing(GameItem item, FinishedPortion serving, bool package, int madeDay)
    {
        ApplyServingIcon(item, package, serving);
        item.SetName($"{(package ? "真空包装" : "盘装")}{serving.Name}{(serving.IsEmpty ? "（空）" : "")}").SetValue(serving.Value);
        bool restricted = CookedFoodLaw.EvaluatePrototype(serving) == CookedFoodLegalStatus.MildViolation;
        if (restricted)
            ContrabandHelper.InitContrabandItem(item, 1);
        // CreateFoodItemTooltip reads the tag even on NOT_FOR_RESALE plates.
        item.shortDescription = serving.IsEmpty || serving.IsCharcoal || serving.IsSeasoningOnly || serving.SolidAmount <= 0
            ? ServingPlan.Describe(serving, nativeCalories: true, restricted: restricted)
            : ServingPlan.ProductNotes(serving, restricted);
        FoodItemHelper.SetCalories(item, serving.Calories);
        EnsurePlatedMarketType(item, serving);
        item.ModifyTag(FinishedTag, tag => tag.Enable().SetString(JsonConvert.SerializeObject(serving.CaptureState())), false);
        item.ModifyTag(MadeDayTag, tag => tag.Enable().SetInt(madeDay), false);
#if COOKING_WALL
        CheckOvernightLedger(item);
#endif
    }

    private static FinishedPortion? ReadServing(GameItem item)
    {
        if (!IsFinishedFood(item) || item.unitCount != 1)
            return null;
        string data = item.ReadTagString(FinishedTag);
        if (string.IsNullOrEmpty(data))
            return null;
        try
        {
            var state = JsonConvert.DeserializeObject<FinishedPortionState>(data);
#if COOKING_WALL
            if (state != null && item.identifier == PlatedFoodId)
                PresentOvernightPlate(state,OvernightProduct(item));
#endif
            return state == null || state.IsCharcoal ? null : FinishedPortion.RestoreState(state);
        }
        catch (Exception error)
        {
            log?.Log($"[COOKING_SERVING_RESTORE_FAILED] {error.Message}");
            return null;
        }
    }

    private static void SaveServingQueue(GameItem wok, WokBinding binding)
    {
        if (!binding.Pan.CanFinish)
            binding.PortionChoice = 0;
        wok.ModifyTag(PortionChoiceTag, tag => tag.Enable().SetInt(binding.PortionChoice), false);
        wok.ModifyTag(ServingQueueTag, tag => tag.Enable().SetString(
            binding.Servings.Count == 0 ? "" : JsonConvert.SerializeObject(binding.Servings)), false);
        if (binding.Servings.Count > 0)
            wok.ModifyTag(ServingDayTag, tag => tag.Enable().SetInt(binding.ServingDay), false);
    }

    private static void RestoreServingQueue(GameItem wok, WokBinding binding)
    {
        int choice = wok.ReadTagInt(PortionChoiceTag);
        binding.PortionChoice = ServingPlan.CanSelect(binding.Pan, choice, 0) ? choice : 0;
        string data = wok.ReadTagString(ServingQueueTag);
        if (string.IsNullOrEmpty(data))
            return;
        var queue = JsonConvert.DeserializeObject<List<FinishedPortionState>>(data);
        if (queue == null || queue.Count > 4 || queue.Any(state => state.IsCharcoal || FinishedPortion.RestoreState(state).IsConsumed || state.LooseItems.Count!=0))
            throw new InvalidOperationException("Invalid serving queue.");
        binding.Servings = queue;
        if (queue.Count != 0) binding.Pan.Heat = HeatLevel.Off;
        binding.ServingDay = wok.IsTag(ServingDayTag) ? wok.ReadTagInt(ServingDayTag) : StoreStation.GetDayCounter();
    }
}
