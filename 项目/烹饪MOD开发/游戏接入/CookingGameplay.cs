using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string WokId = "cooking_wok";
    internal const string FryingPanId = "cooking_frying_pan";
    internal const string StewPotId = "cooking_stew_pot";
    internal const string BoilingPotId = "cooking_soup_pot";
    internal const string StoveId = "cooking_stove";
    internal const string SpatulaId = "cooking_spatula";
    internal const string SaltId = "cooking_test_salt";
    internal const string OilId = "cooking_test_oil";
    internal const string SoupId = "cooking_soup_base";
    internal const string KnifeId = "cooking_knife";
    internal const string KnifeName = "备菜刀";
    internal const string BoardId = "cooking_board";
    internal const string PlateId = "cooking_plate";
    internal const string PackagerId = "cooking_packager";
    internal const string ChefStorageBayId = "cooking_storage_bay";
    internal const string PlatedFoodId = "cooking_plated_food";
    internal const string PackagedFoodId = "cooking_packaged_food";
    private const string PanStateTag = ModEntry.Id + ".pan.v1";
    internal const string PartTag = ModEntry.Id + ".part";
    private const string PartIdentityTag = ModEntry.Id + ".part_identity.v1";
    private const string PanPartsTag = ModEntry.Id + ".pan_parts.v1";
    private const string HeatTag = ModEntry.Id + ".heat";
#if COOKING_PLAYTEST
    private const string TestKitKey = "test_kit";
    private const string TestKitCompleteKey = "test_kit_0_4_2_complete";
#endif
    private static readonly ConditionalWeakTable<GameItem, WokBinding> woks = new();
    private static readonly ConditionalWeakTable<GameItem, GameSlotInventory> stoves = new();
    private static readonly ConditionalWeakTable<GameItem, GameSlotInventory> packagers = new();
    private static ModLog? log;
    private static long secondSequence;

    // Shared by visiting suppliers, the retired cooks and the optional diners.
    internal static StoreClient? AtCounter() =>
        PlayerStore.HasInstance ? PlayerStore.Instance.currentClientInstance?.GetClientBlueprint() : null;

    internal static void BeginSecond() => secondSequence++;

    internal static void CompleteSecond()
    {
        #if COOKING_WALL
        WallPreview.TickBurners();
        Oven.Step(false);
        StepGrills(false);
#endif
        var held = HeldItem();
        if (IsWok(held) && woks.TryGetValue(held!, out var binding))
            Tick(held!, binding);
    }

    private static GameItem? HeldItem()
    {
        var drag = ItemMouseDragHandler.current;
        return drag != null && drag.IsDraggingItem ? drag.GetCurrentItem() : null;
    }

    internal static void SetLog(ModLog target) => log = target;

    internal static void RegisterItems(ModItemDirectory directory)
    {
        directory.Add(WokId, () => MakePan(WokId, "炒锅", PanKind.Wok, 55));
        directory.Add(FryingPanId, () => MakePan(FryingPanId, "平底锅", PanKind.FryingPan, 42));
        directory.Add(StewPotId, () => MakePan(StewPotId, "炖锅", PanKind.StewPot, 72));
        directory.Add(BoilingPotId, () => MakePan(BoilingPotId, "煮锅", PanKind.BoilingPot, 85));
        directory.Add(StoveId, MakeStove);
        directory.Add(SpatulaId, MakeSpatula);
        directory.Add(KnifeId, () => MakeTool(KnifeId, KnifeName, "配合备菜板逐级切细原料。原版厨刀和切肉刀也能用。").SetValue(20));
        directory.Add(BoardId, MakeBoard);
        directory.Add(PlateId, () => MakeTool(PlateId, "空盘", "每只空盘装一份菜（2×2）。把空盘拖到锅上装菜，或拖到盘子架合并收纳。\n想舀汤，另备空碗和汤勺。").SetValue(2));
        directory.Add(PlateRackId, MakePlateRack);
        directory.Add(PlateChipId, MakePlateChip);
        directory.Add(PackagerId, MakePackager);
        directory.Add(ChefStorageBayId, MakeChefStorageBay);
        directory.Add(PlatedFoodId, () => MakeFinishedFood(PlatedFoodId, "盘装菜"));
        directory.Add(PackagedFoodId, () => MakeFinishedFood(PackagedFoodId, "包装食品"));
        directory.Add(SoupId, () => MakeFood(SoupId, "汤底", "一锅汤收至最后留下的汤底。", SoupId));
        directory.Add(CharcoalId, MakeCharcoal);
        RegisterPantry(directory);
        RegisterUtensils(directory);
#if COOKING_WALL
        RegisterDoughGoods(directory);
        RegisterDrinkEquipment(directory);
        directory.Add(PreserveJarId,MakePreserveJar);
        WallPreview.RegisterTestBoxes(directory);
        RegisterTapes(directory);
        RegisterSpices(directory);
        directory.Add(MortuaryCargoId, MakeMortuaryCargo);
#endif
        log?.Log("[COOKING_ITEMS_REGISTERED]");
    }

    private static GameItem MakeTool(string id, string name, string description)
    {
        var item = ItemDirectory.CreateEmptyItem(id);
        item.SetName(name).SetValue(0);
        // A handle or a rounded shoulder can leave the centre of a reserved cell
        // transparent. Preserve the original rectangular footprint across states.
        var (width, height) = id switch
        {
            FryingPanId => (2, 2),
            WokId => (3, 2),
            StewPotId or SteamerId or StoveId => (4, 3),
            BoilingPotId => (4, 4),
#if COOKING_WALL
            ColdTrayId => (3,2),
            PreserveJarId => (2,2),
            GrillId => (4,3),
            SkewerId or BrushId => (1,3),
            JuicerId or MixerId or MincerId or TemperId => (3, 3),
            DrinkBottleId or DrinkCupId or EarthColaId => (1, 2),
            DrinkRackId or CupRackId or BottleRackId => (3, 2),
#endif
            PackagerId => (5, 3),
            BoardId => (4, 2),
            _ => (0, 0)
        };
        if (width == 0) item.SetSpriteAndShapeFromMod(ModEntry.Id, id);
        else
        {
            item.SetSprite(ModEntry.Id, id);
            item.useSpriteFromMod = true;
            item.SetShape(new GridShapeBuilder().SetDataFill(width, height));
        }
#if COOKING_WALL
        // SaveManager restores both shapes before onLoaded. Only switch the visual,
        // keeping the old origin, orientation, children and neighboring items intact.
        if (id is WokId or FryingPanId or StewPotId or BoilingPotId or StoveId or PackagerId or BoardId or KnifeId or SpatulaId)
            item.onLoaded += loaded =>
            {
                if (id == KnifeId && loaded.name == "菜刀") loaded.SetName(KnifeName);
                if (LegacyFootprint(id, loaded.shape.width, loaded.shape.height))
                    BottleSprite(loaded, "cooking_legacy_" + id.Substring("cooking_".Length));
            };
#endif
        item.shortDescription = description;
        // Native saves restore their old shortDescription before onLoaded.
        // Never overwrite recipe data or custom labels on finished products.
        if (id is WokId or FryingPanId or StewPotId or BoilingPotId or PlateId or PackagerId or LadleId or LidId or KnifeId)
            item.onLoaded += loaded => loaded.shortDescription = description;
        return item;
    }

    internal static bool LegacyFootprint(string id, int width, int height) => id switch
    {
        WokId or FryingPanId or StewPotId or BoilingPotId or BoardId => width == 2 && height == 1,
        KnifeId or SpatulaId => width == 1 && height == 2,
        StoveId or PackagerId => width == 2 && height == 2,
        _ => false
    };

    private static GameItem MakeFood(string id, string name, string description, string sprite, long value = 0)
    {
        var item = ItemDirectory.CreateEmptyItem(id).SetName(name).SetValue(value);
        item.SetSpriteAndShapeFromMod(ModEntry.Id, sprite);
        item.SetGameItemType(TypeHelper.FOOD);
        item.shortDescription = description;
        return item;
    }

    private static GameItem MakeSpatula()
    {
        var item = MakeTool(SpatulaId, "炒勺", "拖到锅上或右键「装备」后点击锅具翻炒；按住 Shift 可反翻。").SetValue(12);
        item.canUseOutsideCombat = true;
        item.maySelectSlotItemFunc = (cur, _, _) => GeneralHelper.IsItemEffectivelyOwned(cur);
        item.canSelectSlotItemFunc = (cur, _, _) => GeneralHelper.IsItemEffectivelyOwned(cur);
        return item;
    }

    internal static bool IsOilBottle(GameItem? item) =>
        item != null && Oils.ContainsKey(item.identifier);

    internal static int LastDropFrame { get; private set; }

    private static GameItem MakeBoard()
    {
        const string hint = "共放六份。左侧待切，中间逐刀切到目标档，右侧收成品。\n拖到锅上按右、中、左下锅，锅满后余料留在板上。";
        var item = MakeTool(BoardId, "备菜板", hint).SetValue(18);
        var line = new BoardLine(item);
        boards.Add(item, line);
        item.canUseOutsideCombat = true;
        item.onLoaded += loaded => loaded.shortDescription = hint;
        item.SetContentWindow(CookingUi.CreateBoardWindow(item, line));
        return item;
    }

    private static GameItem MakePackager()
    {
        var item = MakeTool(PackagerId, "真空辐照包装机", "摆在工作台或柜台上，打开机器。\n把锅拖进左侧锅位，选份数，再封装。\n首份出锅后份数锁定。饮品另放杯瓶位封口。").SetValue(160);
        var slot = new GameSlotInventory(4, 4, false, false) { identifier = ModEntry.Id + ".packager_slot" };
        slot.maxSlotAddItemFunc = (incoming, _, _) => IsWok(incoming) ? 1 : 0;
        packagers.Add(item, slot);
        item.SetContentWindow(CookingUi.CreatePackagerWindow(item, slot));
        return item;
    }

    private static GameItem MakeChefStorageBay()
    {
        var (window, inv) = DirectoryUtils.CreateInventoryWindow(17, 10);
        var bay = ItemDirectory.CreateEmptyItem(ChefStorageBayId);
        bay.SetName("厨师储藏柜")
            .SetContentWindow(window)
            .SetSpriteAndShapeFromMod(ModEntry.Id, ChefStorageBayId)
            .SetValue(400);
        bay.shortDescription = "专为后厨设计的 17×10 分类储藏柜，可收纳食材、调料、烹饪用油与各类厨具餐具。";
        bay.flavorText = "内部带防串味隔板，对标空间站标准的枪械与化学专用储藏柜。";
        bay.EnableTag("SYSTEM_TAG");
        bay.EnableTag("SYSTEM_TAG_UTILITY");
        bay.SetGameItemType("STORAGE");
        ContainerHelper.InitContainerItem(inv, bay);
        var baseGuard = inv.mayInventoryAddItemFunc;
        inv.mayInventoryAddItemFunc = (addedItem, targetInv) =>
        {
            if (addedItem == null || ReferenceEquals(addedItem, bay)) return false;
            if (addedItem.IsGameItemType("STORAGE") || addedItem.IsTag("BACKPACK_TAG") || addedItem.IsTag("CONTAINER_TAG")) return false;
            if (addedItem.identifier == ChefStorageBayId || (addedItem.identifier?.StartsWith("cooking_test_box_", StringComparison.Ordinal) == true)) return false;
            if (addedItem.contentWindow != null && GraphUtils.FindAllChildrenType<GameItem>(addedItem.contentWindow).Count > 0) return false;
            if (baseGuard != null && !baseGuard(addedItem, targetInv)) return false;
            return IsChefStorageItem(addedItem);
        };
        return bay;
    }

    [HarmonyLib.HarmonyPatch(typeof(ContainerHelper), nameof(ContainerHelper.InitSmugglerBay))]
    private static class SmugglerBayChefStorageGuard
    {
        private static void Postfix(GameInventory itemInventory)
        {
            if (itemInventory == null) return;
            var prev = itemInventory.mayInventoryAddItemFunc;
            itemInventory.mayInventoryAddItemFunc = (addedItem, inv) =>
            {
                if (addedItem == null) return false;
                if (addedItem.identifier == ChefStorageBayId ||
                    addedItem.IsGameItemType("STORAGE") ||
                    (addedItem.identifier?.StartsWith("cooking_test_box_", StringComparison.Ordinal) == true))
                    return false;
                return prev == null || prev(addedItem, inv);
            };
        }
    }

    private static bool IsChefStorageItem(GameItem item)
    {
        string id = item.identifier ?? "";
        if (IsWok(item) || IsFinishedFood(item) || IsSeasoning(item) || IsFood(item)) return true;
        if (Oils.ContainsKey(id)) return true;
        if (item.IsGameItemType(TypeHelper.FOOD) || item.IsTag(FoodItemHelper.CALORIE_VALUE_TAG)) return true;
        if (item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)) return true;
#if COOKING_WALL
        if (spiceJars.TryGetValue(item, out _)) return true;
        if (id is PreserveJarId or ColdTrayId or GrillId or BrushId or SkewerId or JuicerId or MixerId or MincerId or TrashModuleId or TemperId or CupRackId or BottleRackId or DrinkChipId or DrinkCupId or DrinkBottleId or EarthColaId) return true;
        if (id is WallPreview.ChefManualId or WallPreview.DrinkManualId or WallPreview.DoughManualId
            or WallPreview.ChefCert1Id or WallPreview.ChefCert2Id or WallPreview.ChefCert3Id
            or WallPreview.LicenseId or WallPreview.PostcardId or "cooking_repair_card") return true;
#endif
        return id is PlateId or PlateRackId or PlateChipId or BowlId or LidId or KnifeId or BoardId or SpatulaId or LadleId
            or PackagerId or StoveId or CharcoalId or "cooking_stolen_paste"
            or "kitchen_knife" or "kitchen_cleaver" or "sign_food" or "printer_plastic";
    }

    internal static bool IsHoodRailItem(GameItem item)
    {
        if (item == null) return false;
        string id = item.identifier ?? "";
        if (id is SpatulaId or LadleId or LidId or KnifeId or "kitchen_knife" or "kitchen_cleaver"
            or PlateId or BowlId or PlateRackId) return true;
        if (Oils.ContainsKey(id) || IsSeasoning(item)) return true;
#if COOKING_WALL
        if (spiceJars.TryGetValue(item, out _)) return true;
#endif
        return false;
    }

    private static GameItem MakePan(string id, string name, PanKind kind, long value)
    {
        var item = MakeTool(id, name, "最多六份食材、八份调料。拖空盘到锅上盛菜。\n备好空碗，拖汤勺到锅上舀汤。\n直接倒油水，把锅拖到碗或瓶上。").SetValue(value);
        var store = new GameGridInventory(24, 16) { identifier = ModEntry.Id + ".pan_storage" };
        store.maxSlotAmountItemFunc = (_, _, _) => 1;
        var binding = new WokBinding(store, kind);
        woks.Add(item, binding);
        item.onLoaded += wok =>
        {
            Restore(wok, binding);
#if COOKING_WALL
            if (!binding.Unreadable) RefreshPanCover(wok,binding.Pan);
#endif
        };
        item.onOneSecondItemFunc = (wok, _, _) => Tick(wok, binding);
        item.mayItemTargetThisFunc = PreviewPanDrop;
        item.canItemTargetThisFunc = item.mayItemTargetThisFunc;
        item.onItemTargetThisFunc = (carried, wok) => TryDrop(wok, carried,
            carried.identifier == SpatulaId && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)));
        item.mayThisTargetItemFunc = (wok, vessel) => CanPourOut(wok, vessel);
        item.canThisTargetItemFunc = item.mayThisTargetItemFunc;
        item.onThisTargetItemFunc = (wok, vessel) => TryPourOut(wok, vessel, LiquidTool.Pour);
        item.SetContentWindow(CookingUi.CreateWokWindow(item, store));
        item.canActivateSlotItemFunc = (_, _, _) => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        item.mayActivateSlotItemFunc = (_, _, _) => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        store.overrideLockInsert = store.overrideLockRemove = true;
        return item;
    }

    private static GameItem MakeStove()
    {
#if COOKING_WALL
        var item = MakeTool(StoveId, "K02 灶芯", "杰克逊博士的二号灶芯。先升级通风，再拖进右边的空灶位。每家店只配一台。");
        item.EnableTag("IMPORTANT_TAG",false);
#else
        var item = MakeTool(StoveId, "灶台", "小火、中火、大火。请在离开前确认自己选的是哪一档。").SetValue(110);
#endif
        var slot = new GameSlotInventory(4, 4, false, false) { identifier = ModEntry.Id + ".stove_slot" };
#if COOKING_WALL
        slot.maxSlotAddItemFunc = (incoming, _, _) => IsWok(incoming) && incoming.identifier!=SteamerId && WallPreview.Powered(item) ? 1 : 0;
#else
        slot.maxSlotAddItemFunc = (incoming, _, _) => IsWok(incoming) && incoming.identifier!=SteamerId ? 1 : 0;
#endif
        stoves.Add(item, slot);
        slot.onSlotAddItemLateFunc = (wok, _, _) =>
        {
            SyncStove(wok);
#if COOKING_WALL
            if (TryGetPan(wok,out var pan)) RefreshPanCover(wok,pan);
#endif
        };
        slot.onSlotRemoveItemLateFunc = (wok, _, _) =>
        {
            if (woks.TryGetValue(wok, out var binding))
            {
                binding.Pan.IsOnStove = false;
#if COOKING_WALL
                if (!binding.Unreadable) RefreshPanCover(wok,binding.Pan);
#endif
            }
        };
        item.mayItemTargetThisFunc = (carried, stove) => IsWok(carried) && carried.identifier!=SteamerId && FindMountedWok(stove) == null && IsCounter(stove);
        item.canItemTargetThisFunc = item.mayItemTargetThisFunc;
        item.onItemTargetThisFunc = (carried, _) => MoveItem(carried, slot);
        item.SetContentWindow(CookingUi.CreateStoveWindow(item, slot));
        return item;
    }

    internal static bool IsWok(GameItem? item) =>
        item?.identifier is WokId or FryingPanId or StewPotId or BoilingPotId or SteamerId;

#if COOKING_WALL
    // An unreadable pot is still a pot under the pointer. Its refusal must
    // not redirect the item to the previous bottle or inventory.
    internal static bool RegisteredPan(GameItem item) => woks.TryGetValue(item, out _);
#endif

    internal static bool TryGetPan(GameItem item, out Pan pan)
    {
        if (item != null && woks.TryGetValue(item, out var binding) && !binding.Unreadable)
        {
            pan = binding.Pan;
            return true;
        }
        pan = null!;
        return false;
    }

    internal static GameItem? FindMountedWok(GameItem stove) =>
        stoves.TryGetValue(stove, out var slot) && IsWok(slot.childItem) ? slot.childItem : null;

    internal static GameItem? FindInstalledStove(GameItem wok)
    {
        if (ReferenceEquals(wok, HeldItem()))
            return null;
        var stove = wok.parentInventory?.GetParentItem();
        return stove != null && stoves.TryGetValue(stove, out var slot) &&
            ReferenceEquals(slot.childItem, wok) && !ReferenceEquals(stove, HeldItem()) && IsCounter(stove) ? stove : null;
    }

    private static bool IsCounter(GameItem stove)
    {
#if COOKING_WALL
        if (stove.identifier == StoveId) return WallPreview.Powered(stove);
#endif
        var shop = EmporiumEntry.Instance;
        return shop != null && stove.parentInventory != null &&
            (
#if COOKING_WALL
             WallPreview.Powered(stove) ||
#endif
             ReferenceEquals(stove.parentInventory, shop.backInvinvElementCounter) ||
             ReferenceEquals(stove.parentInventory, shop.backInvinvElement) ||
             ReferenceEquals(stove.parentInventory, shop.frontInvinvElement));
    }

    private static void SyncStove(GameItem wok)
    {
        if (TryGetPan(wok, out var pan))
        {
            var stove = FindInstalledStove(wok);
            pan.IsOnStove = stove != null;
            if (HasPendingServings(wok)) StopServingHeat(wok, pan);
            else pan.Heat = stove == null ? HeatLevel.Off : (HeatLevel)Math.Clamp(stove.ReadTagInt(HeatTag), 0, 3);
        }
    }

    static partial void StopServingHeat(GameItem wok, Pan pan)
    {
        pan.Heat = HeatLevel.Off;
        // A pot dragged onto a plate can still occupy its original seat even
        // when FindInstalledStove deliberately ignores the held item.
        var stove = wok.parentInventory?.GetParentItem();
        if (stove != null && stoves.TryGetValue(stove, out var slot) && ReferenceEquals(slot.childItem, wok))
            WriteBurnerHeat(stove, HeatLevel.Off);
    }

    private static void WriteBurnerHeat(GameItem stove, HeatLevel heat)
    {
        stove.ModifyTag(HeatTag, tag => tag.Enable().SetInt((int)heat), false);
#if COOKING_WALL
        WallPreview.HeatChanged(stove, heat != HeatLevel.Off);
#endif
    }

    internal static bool SetHeat(GameItem wok, HeatLevel heat)
    {
        var stove = FindInstalledStove(wok);
        if (stove == null || !TryGetPanForAction(wok, out var pan, allowServing: heat == HeatLevel.Off))
            return false;
        pan.Heat = heat;
        WriteBurnerHeat(stove, heat);
        Save(wok, pan);
        return true;
    }

    internal static bool SetCovered(GameItem wok, bool covered)
    {
        return !covered && TryTakeLid(wok);
    }

    internal static bool Stir(GameItem wok, bool reverse) => StirPan(wok,reverse,null,null);

    internal static bool StirIngredient(GameItem wok,IngredientSlot slot,bool reverse,GameItem expected) =>
        StirPan(wok,reverse,slot,expected);

    private static bool StirPan(GameItem wok,bool reverse,IngredientSlot? slot,GameItem? expected)
    {
        if (wok.identifier==SteamerId || !TryGetPanForAction(wok, out var pan) || pan.IsCovered)
            return false;
        bool changed;
        if(slot is { } target)
        {
            if(expected==null || expected is GameItemElement item && item.IsDestroyed() || !GeneralHelper.IsItemEffectivelyOwned(wok) ||
                !woks.TryGetValue(wok,out var source) ||
                !ReferenceEquals(expected,source.Storage.childItems.Find(p=>p.ReadTagInt(PartTag)==(int)target+1)))
                return false;
            changed=pan.StirIngredient(target,reverse);
        }
        else changed = reverse ? pan.StirReverse() : pan.Stir();
        if (changed)
        {
            // TryGetPanForAction just checked native identities. Rotation only changes
            // positions and processing history, never the native slot map or serving queue.
            // A legacy pan with no saved identities still needs its first full write.
            if (string.IsNullOrEmpty(wok.ReadTagString(PanPartsTag))) Save(wok,pan);
            else
            {
                if (Basket(wok) is { } basket && TryGetPan(basket,out var top)) Save(basket,top);
                WritePanState(wok,pan);
#if COOKING_WALL
                RefreshPanCover(wok,pan);
#endif
            }
            bool hot = pan.BodyTemperatureCelsius >= 85.0;
            CookingAudio.PlayStir(hot);
#if COOKING_WALL
            WallPreview.TriggerPanTurn(wok,hot,reverse);
#endif
        }
        return changed;
    }

    internal static bool HasSpatula() => OwnedItems().Any(item => item.identifier == SpatulaId);

    private static bool TryGetPanForAction(GameItem wok, out Pan pan, bool allowServing = false)
    {
        if (woks.TryGetValue(wok, out var binding) && !binding.Unreadable &&
            (allowServing || binding.Servings.Count == 0) && CheckNativeParts(wok, binding))
        {
            pan = binding.Pan;
            return true;
        }
        pan = null!;
        return false;
    }

#if COOKING_PLAYTEST
    internal static bool GiveTestKit()
    {
        var shop = EmporiumEntry.Instance;
        if (shop == null || shop.backInvinvElement == null || shop.invElement == null ||
            ModHelper.GetModDataBool(ModEntry.Id, TestKitCompleteKey, false))
            return false;
        // Preserve the original indices so an existing test save receives only the added equipment.
        string[] items = { WokId, StoveId, SpatulaId, WokId, "small_raw_meat", "small_raw_meat",
            "nutrifruit", "nutrifruit", SaltId, "bottled_water", OilId, KnifeId, BoardId,
            PlateId, PlateId, PackagerId, "cooking_soy", "cooking_meat_brick", "cooking_starch_root",
            FryingPanId, StewPotId, BoilingPotId, LidId, LadleId, BowlId, BowlId };
        // Deliver a playable first batch before large optional appliances. A failed
        // placement stays eligible; still try smaller items on the same press.
        int[] equipmentFirst = { 0, 2, 4, 6, 8, 13, 22, 23, 24, 25, 9, 1, 11, 12, 10, 14, 15, 3, 5, 7, 16, 17, 18, 21, 20, 19 };
        bool priorKit = ModHelper.GetModDataBool(ModEntry.Id, "test_kit_0_2_complete", false);
        bool Received(int index) => (priorKit && index < 22) ||
#if COOKING_WALL
            index == 1 || // This legacy slot is now sold exclusively by Dr Jackson.
#endif
            ModHelper.GetModDataBool(ModEntry.Id, TestKitKey + "." + index, false);
        int placed = 0;
        foreach (int index in equipmentFirst)
        {
            if (placed == 6)
                break;
            string key = TestKitKey + "." + index;
            if (Received(index))
                continue;
            var item = ModHelper.SpawnItem(items[index]);
            if (item == null)
                continue;
            if (items[index] == "bottled_water" && item.unitCount == 1 &&
                item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) &&
                WaterHelper.GetCurrentCapacityUL(item) == 0 && WaterHelper.GetFreeCapacity(item) > 0)
            {
                WaterHelper.FillWithBaseWater(item);
                log?.Log($"[COOKING_TEST_WATER] filledUL={WaterHelper.GetCurrentCapacityUL(item)}");
            }
            if (!TryPlaceKitItem(item))
                continue;
#if COOKING_SMOKE
            TrackSmokeItem(shop, index, item);
#endif
#if COOKING_ROOM_LAB && COOKING_WALL
            WallPreview.TrackNewKit(index,item);
#endif
            ModHelper.SetModDataBool(ModEntry.Id, key, true);
            placed++;
        }
        int pending = Enumerable.Range(0, items.Length).Count(index => !Received(index));
        bool complete = pending == 0;
#if COOKING_WALL
        WallPreview.KitResult(placed, pending);
#endif
        if (complete)
            ModHelper.SetModDataBool(ModEntry.Id, TestKitCompleteKey, true);
        log?.Log($"[COOKING_TEST_KIT] new={placed}, complete={complete}");
        return complete;
    }
#endif

    private static IEnumerable<GameItem> OwnedItems()
    {
        var shop = EmporiumEntry.Instance;
        return shop == null ? Enumerable.Empty<GameItem>() : shop.GetAllItems().Concat(HiddenStashHelper.GetParkedItems())
            .Concat(new[] { HeldItem() }.OfType<GameItem>()).Distinct().Where(GeneralHelper.IsItemEffectivelyOwned);
    }

    private static void Tick(GameItem wok, WokBinding binding)
    {
        if (ChemicalHelper.IsNightSimulationRunning || binding.Unreadable || binding.Servings.Count != 0 ||
            binding.LastSecond == secondSequence)
            return;
        if (InStack(wok)) return; // parent ticks both levels, independent of callback order
        binding.LastSecond = secondSequence;
        SyncStove(wok);
        var pan = binding.Pan;
        if (wok.identifier==SteamerId)
        {
            pan.AdvanceSteam(false);
            return;
        }
        if (Basket(wok) is { } basket && woks.TryGetValue(basket,out var upper) && !upper.Unreadable)
        {
            upper.LastSecond=secondSequence;
            if (pan.IngredientCount==0 && pan.HasBroth && pan.WaterMicroliters>0)
            {
                var lower=StagePan(pan);
                var top=StagePan(upper.Pan);
                lower.SteamTick(top);
                if (lower.IngredientCount>0 && !TryReplaceDaySoupBase(wok,binding,lower)) return;
                binding.Pan=lower;
                upper.Pan=top;
            }
            else pan.SteamTick(upper.Pan);
            return;
        }
        if (pan.Heat == HeatLevel.Off && pan.Ingredients.Count == 0 && pan.Seasonings.Count == 0 &&
            pan.LiquidMicroliters == 0 && Math.Abs(pan.BodyTemperatureCelsius - 20) < 0.0001)
            return;
        if (pan.Ingredients.Count != 0 || pan.WaterMicroliters == 0 || !pan.HasBroth)
        {
            pan.AdvanceDaytimeTick();
            return;
        }

        var staged = StagePan(pan);
        staged.AdvanceDaytimeTick();
        if (staged.Ingredients.Count != 0 && !TryReplaceDaySoupBase(wok,binding,staged))
            return;
        binding.Pan = staged;
        if (staged.Ingredients.Count != 0)
            Save(wok, staged);
    }

    private static bool TryReplaceDaySoupBase(GameItem wok,WokBinding binding,Pan staged)
    {
        // Daytime only enters this path from an empty boiling stock.
        var baseItem=staged.Ingredients.FirstOrDefault(i=>i.Name=="汤底" && i.Frame==null);
        return baseItem!=null && TryReplaceNativeParts(wok,binding,baseItem);
    }

    private static bool TryReplaceNativeParts(GameItem wok, WokBinding binding, IngredientPortion? soupBase, HashSet<int>? keepFrameSlots=null)
    {
        if (!CheckNativeParts(wok, binding))
            return false;
        var removed = new List<GameItem>();
        if (!TryDetachNativeParts(binding, removed,keepFrameSlots))
        {
            RestoreNativeParts(binding, removed);
            log?.Log("[COOKING_WOK_STORAGE_MISMATCH] 汤底转换前实体库存异常");
            return false;
        }
        if (soupBase != null)
        {
            var native = ModHelper.SpawnItem(SoupId);
            if (native != null)
                ModHelper.SetItemOwnerShip(native, true);
            if (native == null || !MoveIntoPan(native, binding.Storage, (int)soupBase.Slot + 1))
            {
                native?.Destroy();
                RestoreNativeParts(binding, removed);
                log?.Log("[COOKING_SOUP_BASE_STORAGE_FAILED]");
                return false;
            }
        }
        foreach (var item in removed)
            item.Destroy();
        binding.ExpectedParts = CaptureNativeParts(binding);
        return true;
    }

    internal static void SaveOwnedWoks()
    {
        foreach(var item in OwnedItems())
        {
            if(IsWok(item) && TryGetPan(item,out var pan)) Save(item,pan);
#if COOKING_WALL
            if(doughStations.TryGetValue(item,out var station) && !station.Batch.IsEmpty)station.Changed();
#endif
        }
    }

    // Only the pot tag uses this contract. Skip scalar defaults on the three
    // plain state records whose parameterless constructors set those values.
    // Nested recipes, heat profiles and existing saves keep their original schema.
    private sealed class PanTagContract : DefaultContractResolver
    {
        internal static readonly PanTagContract Shared = new();
        protected override IList<JsonProperty> CreateProperties(Type type,MemberSerialization mode)
        {
            var properties=base.CreateProperties(type,mode);
            object? sample=type==typeof(FoodState)?new FoodState():
                type==typeof(MaterialState)?new MaterialState():type==typeof(PanState)?new PanState():null;
            if(sample==null)return properties;
            foreach(var property in properties)
            {
                if(!property.Readable || !property.Writable || property.ValueProvider==null ||
                    property.DefaultValueHandling.HasValue)continue;
                var value=property.ValueProvider.GetValue(sample);
                if(value is null or false or 0 or 0L or 0d or 0m)
                    property.DefaultValueHandling=DefaultValueHandling.Ignore;
            }
            return properties;
        }
    }

    // Only the writer buffer is reused. Each stir publishes a new tag immediately.
    [ThreadStatic] private static System.Text.StringBuilder? panScratch;

    private static void WritePanState(GameItem wok,Pan pan)
    {
        var buffer=panScratch ?? new System.Text.StringBuilder(4096);
        panScratch=null;
        string data;
        using (var writer=new System.IO.StringWriter(buffer,System.Globalization.CultureInfo.InvariantCulture))
        {
            var serializer=JsonSerializer.CreateDefault();
            if(JsonConvert.DefaultSettings==null)
            {
                serializer.ContractResolver=PanTagContract.Shared;
                pan.WriteImmediateState(state=>serializer.Serialize(writer,state));
            }
            else serializer.Serialize(writer,pan.CaptureState());
            data=buffer.ToString();
        }
        if (buffer.Capacity<=65536) panScratch=buffer.Clear();
        wok.ModifyTag(PanStateTag,tag=>tag.Enable().SetString(data),false);
    }

    private static void Save(GameItem wok, Pan pan)
    {
        if (woks.TryGetValue(wok, out var binding) && !binding.Unreadable)
        {
            if (!CheckNativeParts(wok, binding))
                return;
            WritePanState(wok,pan);
            wok.ModifyTag(PanPartsTag, tag => tag.Enable().SetString(JsonConvert.SerializeObject(binding.ExpectedParts)), false);
            SaveServingQueue(wok, binding);
#if COOKING_WALL
            RefreshPanCover(wok, pan);
#endif
        }
    }

    private static void Restore(GameItem wok, WokBinding binding)
    {
        string data = wok.ReadTagString(PanStateTag);
        if (string.IsNullOrEmpty(data))
        {
            if (binding.Storage.childItems.Count != 0 || !string.IsNullOrEmpty(wok.ReadTagString(PanPartsTag)) ||
                !string.IsNullOrEmpty(wok.ReadTagString(ServingQueueTag)))
                MarkStorageMismatch(wok, binding);
            return;
        }
        try
        {
            binding.Pan = Pan.RestoreState(binding.Pan.Kind, JsonConvert.DeserializeObject<PanState>(data)!);
            RestoreServingQueue(wok, binding);
            if (binding.Servings.Count != 0 && (binding.Pan.CanFinish || binding.Pan.LiquidMicroliters != 0 || binding.Pan.LooseItems.Count!=0))
            {
                MarkStorageMismatch(wok, binding);
                return;
            }
            string partsData = wok.ReadTagString(PanPartsTag);
            if (string.IsNullOrEmpty(partsData))
            {
                if (!NativePartsMatch(binding) || !LegacyPartsMatch(binding))
                {
                    MarkStorageMismatch(wok, binding);
                    return;
                }
                foreach (var item in binding.Storage.childItems)
                    item.ModifyTag(PartIdentityTag, tag => tag.Enable().SetString(Guid.NewGuid().ToString("N")), false);
                binding.ExpectedParts = CaptureNativeParts(binding);
            }
            else
            {
                var saved = JsonConvert.DeserializeObject<PanStoredPart[]>(partsData);
                if (saved == null || !NativePartsMatch(binding, saved))
                    MarkStorageMismatch(wok, binding);
                else
                    binding.ExpectedParts = saved;
            }
        }
        catch (Exception error)
        {
            binding.Unreadable = true;
            log?.Log($"[COOKING_WOK_RESTORE_FAILED] {error.Message}");
        }
    }

    private static bool CheckNativeParts(GameItem wok, WokBinding binding)
    {
        if (NativePartsMatch(binding, binding.ExpectedParts))
            return true;
        MarkStorageMismatch(wok, binding);
        return false;
    }

    private static void MarkStorageMismatch(GameItem wok, WokBinding binding)
    {
        binding.Unreadable = true;
        log?.Log($"[COOKING_WOK_STORAGE_MISMATCH] {wok.identifier}");
    }

    private sealed class WokBinding
    {
        internal WokBinding(GameGridInventory storage, PanKind kind)
        {
            Storage = storage;
            Pan = new Pan(kind) { IsOnStove = false };
        }
        internal GameGridInventory Storage { get; }
        internal Pan Pan { get; set; }
        internal List<FinishedPortionState> Servings { get; set; } = new();
        internal PanStoredPart[] ExpectedParts { get; set; } = Array.Empty<PanStoredPart>();
        internal int PortionChoice { get; set; }
        internal int ServingDay { get; set; }
        internal bool Unreadable { get; set; }
        internal long LastSecond { get; set; } = -1;
    }
}




