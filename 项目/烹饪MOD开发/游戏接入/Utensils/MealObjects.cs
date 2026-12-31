using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string MealObjectsTag=ModEntry.Id+".serving_parts.v1";
    private static readonly ConditionalWeakTable<GameItem,GameGridInventory> mealStorage=new();

    private static void AttachServingStorage(GameItem meal)
    {
        // The game saves this child grid alongside its parent. No accessible
        // inventory slots are provided, and no nested bags can enter the grid.
        var grid=new GameGridInventory(16,8){identifier=ModEntry.Id+".meal_storage"};
        grid.maxSlotAmountItemFunc=(_,_,_)=>1;
        grid.overrideLockInsert=grid.overrideLockRemove=true;
        var stock=MachineHelper.Panel(string.Empty,grid,"cooking_meal_storage",false).SetHidden(true);
        var hint=new MachineryText(" ",8,TMPro.HorizontalAlignmentOptions.Left,false);
        hint.SetMinHeight(14);
        hint.SetFillWidth(true);
        hint.SetColor(MachineryStyle.BODY_TEXT);
        var window=MachineHelper.CreateMachineryWindow(true,
            MachineHelper.Panel("随菜物件",hint,"cooking_dish_objects",true).SetMinWidth(172),stock);
        window.openCallback+=()=>
        {
            window.SetTitle(CookingUi.Compact(meal.name,14));
            hint.SetText(grid.childItems.Count==0 ? "没有夹带物件" :
                string.Join("\n",grid.childItems.Select(item=>CookingUi.Compact(item.name,18)))+
                "\n回锅后可捞回");
        };
        meal.SetContentWindow(window);
        mealStorage.Add(meal,grid);
    }

    private static PanStoredPart[] MealParts(GameGridInventory grid) =>
        grid.childItems.Select(item=>new PanStoredPart {
            Slot=item.ReadTagInt(PartTag), ItemId=item.identifier,
            Identity=item.ReadTagString(PartIdentityTag), Units=item.unitCount
        }).ToArray();

    private static bool ServingOriginalsMatch(GameItem meal,FinishedPortion serving)
    {
        if (!mealStorage.TryGetValue(meal,out var grid)) return false;
        if (serving.LooseItems.Count==0) return grid.childItems.Count==0 && !meal.IsTag(MealObjectsTag);
        try
        {
            var saved=JsonConvert.DeserializeObject<PanStoredPart[]>(meal.ReadTagString(MealObjectsTag));
            return saved!=null && PanStoredPart.Matches(serving.LooseItems.Keys,MealParts(grid),saved);
        }
        catch (JsonException) { return false; }
    }

    private static bool ServeOriginals(WokBinding binding,GameItem meal,FinishedPortionState first,Func<bool> accept)
    {
        if (!mealStorage.TryGetValue(meal,out var grid) || grid.childItems.Count!=0 ||
            first.LooseItems.Count!=binding.Pan.LooseItems.Count || first.LooseItems.Count==0 ||
            first.LooseItems.Any(p=>!binding.Pan.LooseItems.TryGetValue(p.Key,out var trace)||trace!=p.Value))
            return false;
        var map=first.LooseItems.Keys.ToDictionary(slot=>slot,slot=>slot);
        return RelocateObjects(binding.Storage,grid,map,()=>
        {
            var parts=MealParts(grid);
            if (!PanStoredPart.Matches(map.Keys,parts,binding.ExpectedParts.Where(p=>map.ContainsKey(p.Slot)).ToArray()))
                return false;
            meal.ModifyTag(MealObjectsTag,t=>t.Enable().SetString(JsonConvert.SerializeObject(parts)),false);
            meal.shortDescription+="夹带："+string.Join("、",grid.childItems.Select(item=>item.name))+"。";
            return accept();
        });
    }

    private static bool ReturnServing(GameItem wok,WokBinding binding,GameItem meal,Pan staged)
    {
#if COOKING_WALL
        if(FryQuarter(wok,binding,meal,staged) is bool fried)return fried;
#endif
        if (ReadProcessableMeal(meal, solid:false, keepObjects:true) is not { } serving ||
            !mealStorage.TryGetValue(meal,out var grid) || staged.AddFinishedPortion(serving) is not { } part)
            return false;
        bool wasPlated = meal.identifier == PlatedFoodId;
        var originalParent = meal.parentInventory;
        var added=staged.LooseItems.Keys.Except(binding.Pan.LooseItems.Keys).OrderByDescending(slot=>slot);
        var map=serving.LooseItems.Keys.OrderByDescending(slot=>slot).Zip(added,(old,next)=>(old,next))
            .ToDictionary(p=>p.old,p=>p.next);
        if (map.Count != serving.LooseItems.Count) return false;
        GameItem? plate = null;
        if (wasPlated && !TryReturnPlate(wok, originalParent, out plate)) return false;
        bool moved = false;
        try
        {
            moved = RelocateObjects(grid,binding.Storage,map,
                ()=>MoveIntoPan(meal,binding.Storage,(int)part.Slot+1));
            if (!moved) return false;
        }
        finally { if (!moved) UndoReturnedPlate(plate); }
        // Keep the physical carrier for load-time identity checks only.
        // Once its contents have moved, no other pot can spend them again.
        var state=serving.CaptureState();
        state.IsConsumed=true;
        state.LooseItems.Clear();
        meal.ModifyTag(FinishedTag,t=>t.Enable().SetString(JsonConvert.SerializeObject(state)),false);
        if(map.Count>0)meal.ModifyTag(MealObjectsTag,t=>t.Disable(),false);
        binding.Pan=staged;
        binding.ExpectedParts=CaptureNativeParts(binding);
        Save(wok,staged);
        return true;
    }

    // A native callback can throw after an item was accepted, before MoveItem
    // returns. Register the undo first, then follow the item's actual parent.
    private static Action StageOriginal(GameGridInventory source, GameItem item)
    {
        var shape = item.modifiedShape;
        int slot = item.ReadTagInt(PartTag);
        string id = item.ReadTagString(PartIdentityTag);
        return () =>
        {
            var holder = item.parentInventory;
            if (ReferenceEquals(holder, source)) return;
            if (holder != null && !holder.Expel(item))
                throw new InvalidOperationException("Cannot detach a staged dish object.");
            item.modifiedShape = shape;
            if (item.ReadTagInt(PartTag) != slot)
                item.ModifyTag(PartTag, t => t.Enable().SetInt(slot), false);
            if (item.ReadTagString(PartIdentityTag) != id)
                item.ModifyTag(PartIdentityTag, t => t.Enable().SetString(id), false);
            if (!source.UncheckedAccept(item))
                throw new InvalidOperationException("Cannot restore a staged dish object.");
        };
    }

    private static void UndoOriginals(Stack<Action> actions)
    {
        Exception? failure = null;
        while (actions.Count > 0)
        {
            try { actions.Pop()(); }
            catch (Exception ex) { failure ??= ex; }
        }
        if (failure != null)
            throw new InvalidOperationException("Failed to roll back dish contents.", failure);
    }

    private static bool ReturnLoose(GameGridInventory source, GameItem[] originals, GameItem? wok)
    {
        if (originals.Length == 0) return true;
        var shop = EmporiumEntry.Instance;
        bool remove = source.overrideLockRemove, insert = source.overrideLockInsert;
        var undo = new Stack<Action>();
        source.overrideLockRemove = source.overrideLockInsert = false;
        try
        {
            foreach (var item in originals)
            {
                if (!ReferenceEquals(item.parentInventory, source)) return false;
                undo.Push(StageOriginal(source, item));
#if COOKING_WALL
                if (wok != null && WallPreview.TryPlaceOnBench(wok, item)) continue;
#endif
                if (!MoveItem(item, shop?.invElement) && !MoveItem(item, shop?.backInvinvElement))
                    return false;
            }
            // Clear the ownership tags only after all destinations accepted.
            foreach (var item in originals)
            {
                item.ModifyTag(PartTag, t => t.Disable(), false);
                item.ModifyTag(PartIdentityTag, t => t.Disable(), false);
            }
            undo.Clear();
            return true;
        }
        finally
        {
            try { UndoOriginals(undo); }
            finally { source.overrideLockRemove = remove; source.overrideLockInsert = insert; }
        }
    }

    internal static bool CanDumpPan(GameItem? wok)
    {
        if (wok == null || !IsWok(wok) || !GeneralHelper.IsItemEffectivelyOwned(wok) ||
            !woks.TryGetValue(wok, out var binding) || binding.Unreadable || binding.Pan.IsCovered)
            return false;
        var pan = binding.Pan;
        return binding.Servings.Count > 0 || pan.Ingredients.Count > 0 || pan.Seasonings.Count > 0 ||
            pan.LiquidMicroliters > 0 || pan.LooseItems.Count > 0 || pan.HasBroth || pan.Residues.Count > 0;
    }

    internal static bool TryDumpPan(GameItem wok, out string message)
    {
        message = "锅里没有可倒掉的内容。";
        if (wok == null || !IsWok(wok) || !GeneralHelper.IsItemEffectivelyOwned(wok) ||
            !woks.TryGetValue(wok, out var binding) || binding.Unreadable)
            return false;
        if (binding.Pan.IsCovered)
        {
            message = "请先取下锅盖。";
            return false;
        }
        if (!CanDumpPan(wok)) return false;

        var originals = binding.Storage.childItems.ToArray();
        var loose = originals.Where(i => Pan.IsLooseSlot(i.ReadTagInt(PartTag))).ToArray();
        var discarded = new List<GameItem>();
        bool done = false;
        try
        {
            done = TryDetachNativeParts(binding, discarded) && ReturnLoose(binding.Storage, loose, wok);
            if (!done)
            {
                message = "请先腾出退回杂物的空位，整锅已保留。";
                return false;
            }
        }
        catch (Exception ex)
        {
            log?.Log($"[COOKING_DUMP_REJECTED] {ex.Message}");
            message = "退回物件失败，请检查背包和工作台。";
            return false;
        }
        finally
        {
            // Include a solid whose removal callback threw before it was recorded.
            if (!done) RestoreNativeParts(binding, originals.Where(i => i.parentInventory == null).ToList());
        }
        foreach (var child in discarded) child.Destroy();
        int rescued = loose.Length;

        var old = binding.Pan;
        var fresh = new Pan(old.Kind,
            boilingPotCapacityMilliliters: old.Kind == PanKind.BoilingPot ? old.WaterCapacityMilliliters : null,
            lastSettledNight: old.LastSettledNight)
        {
            IsOnStove = old.IsOnStove,
            Heat = binding.Servings.Count > 0 ? HeatLevel.Off : old.Heat
        };
        if (binding.Servings.Count > 0) StopServingHeat(wok, fresh);
        binding.Pan = fresh;
        binding.Servings.Clear();
        binding.PortionChoice = 0;
        binding.ServingDay = 0;
        binding.ExpectedParts = CaptureNativeParts(binding);
        Save(wok, fresh);
        CookingAudio.PlayPour(oil: false);
        message = rescued > 0 ? $"已倒掉整锅，退回 {rescued} 件随锅杂物。" : "已倒掉整锅料理。";
        log?.Log($"[COOKING_DUMP_PAN] wok={wok.identifier} rescued={rescued}");
        return true;
    }

    internal static bool TryScrapePlateToTrash(GameItem platedDish, out string message)
    {
        message = "无法倒掉该盘菜。";
        if (platedDish == null || platedDish.identifier != PlatedFoodId || platedDish.unitCount != 1 ||
            !GeneralHelper.IsItemEffectivelyOwned(platedDish) || ItemPinHelper.IsPinned(platedDish))
            return false;
        var origin = platedDish.parentInventory;
        if (origin == null || origin.IsRemoveLocked() || !platedDish.MayRemove()) return false;

        var shop = EmporiumEntry.Instance;
        var shape = platedDish.modifiedShape;
        var plate = ModHelper.SpawnItem(PlateId);
        if (plate == null) return false;
        ModHelper.SetItemOwnerShip(plate, true);

        // Reserve the plate first. Its old slot can refuse the empty shell (e.g. fridge).
        bool done = false;
        int rescued = 0;
        try
        {
            if (!origin.Expel(platedDish)) return false;
            message = "请先腾出退还空盘和杂物的位置，原菜已保留。";
            if (!MoveItem(plate, origin) && !MoveItem(plate, shop?.invElement) &&
                !MoveItem(plate, shop?.backInvinvElement)) return false;
            if (mealStorage.TryGetValue(platedDish, out var grid))
            {
                rescued = grid.childItems.Count;
                if (!ReturnLoose(grid, grid.childItems.ToArray(), null)) return false;
            }
            done = true;
        }
        catch (Exception ex)
        {
            log?.Log($"[COOKING_SCRAPE_REJECTED] {ex.Message}");
            message = "退还空盘或物件失败，请检查背包和原位置。";
            return false;
        }
        finally
        {
            if (!done)
            {
                try { UndoReturnedPlate(plate); }
                finally
                {
                    if (platedDish.parentInventory == null)
                    {
                        platedDish.modifiedShape = shape;
                        if (!origin.UncheckedAccept(platedDish))
                            throw new InvalidOperationException("Cannot restore a plate after rejecting waste.");
                    }
                }
            }
        }
        platedDish.CloseContentWindow(true);
        platedDish.Destroy();
        CookingAudio.PlayPlate(packaged: false);
        message = rescued > 0 ? $"已倒掉盘中废菜，保留空盘并退回 {rescued} 件杂物。" : "已倒掉盘中废菜，保留空盘。";
        log?.Log($"[COOKING_SCRAPE_PLATE] rescued={rescued}");
        return true;
    }

    // During release the food solids have already been detached. A failed
    // transfer has to return every moved original before the output is discarded.
    private static bool RelocateObjects(GameGridInventory source,GameGridInventory target,
        Dictionary<int,int> slots,Func<bool> confirm)
    {
        if (slots.Count==0) return confirm();
        var objects=source.childItems.Where(item=>slots.ContainsKey(item.ReadTagInt(PartTag))).ToArray();
        if (objects.Length!=slots.Count || slots.Values.Distinct().Count()!=slots.Count ||
            objects.Any(i=>!ReferenceEquals(i.parentInventory,source)||i.unitCount!=1) ||
            target.childItems.Any(i=>slots.ContainsValue(i.ReadTagInt(PartTag)))) return false;
        var moved=new Stack<Action>();
        bool complete=false;
        bool remove=source.overrideLockRemove,insert=target.overrideLockInsert;
        bool restore=source.overrideLockInsert,undo=target.overrideLockRemove;
        source.overrideLockRemove=target.overrideLockInsert=false;
        try
        {
            foreach(var item in objects)
            {
                int old=item.ReadTagInt(PartTag);
                moved.Push(StageOriginal(source,item));
                if (!MoveItem(item,target)) return false;
                if (old!=slots[old]) item.ModifyTag(PartTag,t=>t.Enable().SetInt(slots[old]),false);
            }
            complete=confirm();
            return complete;
        }
        finally
        {
            try
            {
                if (!complete)
                {
                    source.overrideLockInsert=target.overrideLockRemove=false;
                    UndoOriginals(moved);
                }
            }
            finally
            {
                source.overrideLockRemove=remove;
                target.overrideLockInsert=insert;
                source.overrideLockInsert=restore;
                target.overrideLockRemove=undo;
            }
        }
    }
}
