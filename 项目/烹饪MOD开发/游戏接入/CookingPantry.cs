using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private sealed class PantryFood
    {
        internal PantryFood(string name, long value, int calories, string[] tags, string? taste = null)
        {
            Name = name;
            // Rebalanced against vanilla nutrifruit and Deficit difficulty:
            // raise non-junk ingredient base values (~1.6x) and calories (~2.2x).
            Value = value <= 4 ? value : (long)Math.Round(value * 1.6, MidpointRounding.AwayFromZero);
            Calories = calories > 0 ? (int)Math.Round(calories * 2.2, MidpointRounding.AwayFromZero) : 0;
            Tags = tags;
            Tastes = taste == null ? null : new Dictionary<string, decimal> { [taste] = 1 };
        }

        internal string Name { get; }
        internal long Value { get; }
        internal int Calories { get; }
        internal string[] Tags { get; }
        internal Dictionary<string, decimal>? Tastes { get; }
    }

    private static readonly Dictionary<string, PantryFood> PantryFoods = WithExpandedFoods(new(StringComparer.Ordinal)
    {
        ["cooking_hydro_apple"] = new("水培苹果", 14, 40, new[] { "苹果", "水果", "水培", "可取出" }, "甜味"),
        ["cooking_starch_root"] = new("淀粉根", 12, 180, new[] { "淀粉根", "块茎", "淀粉", "主食", "可取出", "水培" }),
        ["cooking_sugar_pod"] = new("糖荚", 14, 120, new[] { "荚果", "可取出", "水培" }, "甜味"),
        ["cooking_hot_grain"] = new("辣谷", 14, 190, new[] { "谷物", "淀粉", "主食", "水培" }, "辣味"),
        ["cooking_snack_bean"] = new("小吃豆", 13, 165, new[] { "豆类", "植物蛋白", "水培" }),
        ["cooking_meat_fungus"] = new("真肉菌", 20, 85, new[] { "菌类", "拟肉", "可取出", "水培" }, "鲜味"),
        ["cooking_meat_brick"] = new("合成肉砖", 29, 285, new[] { "合成蛋白", "肉", "可取出" }, "鲜味"),
        ["cooking_fat_paste"] = new("脂肪膏", 15, 270, new[] { "脂肪", "半固体" }),
        ["cooking_blood_tofu"] = new("血豆腐", 22, 120, new[] { "血制品", "易碎", "可取出" }, "鲜味"),
        ["cooking_fish_offal"] = new("鱼内脏", 9, 100, new[] { "鱼", "水产", "内脏" }, "苦味"),
        ["cooking_rat_offal"] = new("老鼠内脏", 6, 90, new[] { "鼠类", "内脏", "下层区" }),
        ["cooking_acid_grass"] = new("酸填料草", 13, 30, new[] { "发酵", "草本" }, "酸味"),
        ["cooking_fermented_solids"] = new("酒槽", 17, 105, new[] { "发酵", "谷物" }),
        ["cooking_space_yogurt"] = new("太空酸奶", 25, 140, new[] { "发酵", "乳制品" }, "酸味"),
        ["cooking_pectin_jam"] = new("果胶酱", 21, 145, new[] { "果制品", "黏稠" }, "甜味"),
        ["cooking_green_tea"] = new("水培绿茶", 5, 5, new[] { "茶", "绿茶", "草本" }, "苦味"),
        ["cooking_black_tea"] = new("烘焙红茶", 6, 5, new[] { "茶", "红茶", "草本" }, "苦味"),
        ["cooking_milk_powder"] = new("植脂乳粉", 6, 55, new[] { "乳制品", "乳粉" }, "奶味"),
        ["cooking_tapioca_pearl"] = new("淀粉珍珠", 5, 65, new[] { "小料", "珍珠", "甜品" }, "甜味"),
    });

    private sealed class SeasoningDefinition
    {
        internal SeasoningDefinition(string name, string[] tastes, long value = 5,
            string[]? tags = null, Dictionary<string, decimal>? effects = null)
        {
            Name = name;
            Value = value;
            Tags = tags;
            Effects = effects;
            Tastes = tastes.ToDictionary(taste => taste, taste => taste == "咸味" && name == "食盐" ? 3m : 1m);
        }
        internal string Name { get; }
        internal long Value { get; }
        internal string[]? Tags { get; }
        internal Dictionary<string, decimal> Tastes { get; }
        internal Dictionary<string, decimal>? Effects { get; }
    }

    private static readonly Dictionary<string, SeasoningDefinition> Seasonings = new(StringComparer.Ordinal)
    {
        ["cooking_white_sugar"] = new("白糖", new[] { "甜味" }, 6),
        ["cooking_sweet_leaf"] = new("甜叶", new[] { "甜味", "草香" }, 8),
        ["cooking_flavor_orange"] = new("橘子风味糖精", new[] { "甜味", "橘香" }, 12),
        ["cooking_flavor_apple"] = new("苹果风味糖精", new[] { "甜味", "苹果香" }, 12),
        ["cooking_flavor_banana"] = new("香蕉风味糖精", new[] { "甜味", "香蕉香" }, 12),
        [SaltId] = new("食盐", new[] { "咸味" }),
        ["cooking_potassium_salt"] = new("钾盐", new[] { "咸味", "苦味" }, 7),
        ["cooking_volatile_salt"] = new("放射性调味盐（食盐）", new[] { "咸味" }, 13,
            new[] { "放射性调味盐", "食盐事故" }),
        ["cooking_vinegar"] = new("配给醋", new[] { "酸味" }),
        ["cooking_pod_syrup"] = new("糖荚糖浆", new[] { "甜味" }),
        ["cooking_bitter_powder"] = new("烘苦粉", new[] { "苦味" }),
        ["cooking_hot_grain_powder"] = new("辣谷粉", new[] { "辣味" }),
        ["cooking_umami_powder"] = new("菌鲜粉", new[] { "鲜味" }),
        ["cooking_soy"] = new("合成酱油", new[] { "咸味", "鲜味" }, 9),
        ["cooking_edible_disinfectant"] = new("可食用消毒剂", Array.Empty<string>(), 8),
        ["cooking_radioactive_salt"] = new("放射性调味盐", new[] { "咸味", "苦味" }, 13,
            new[] { "放射性调味盐" }),
        ["cooking_sour_spice"] = new("酸辣粉", new[] { "酸味", "辣味" }, 7, new[] { "香辛料" }),
        ["cooking_sweet_salt"] = new("甜盐", new[] { "甜味", "咸味" }, 6),
        ["cooking_fish_sauce"] = new("鱼露", new[] { "咸味", "鲜味" }, 10, new[] { "鱼来源", "发酵" }),
        ["cooking_pepper_mix"] = new("胡椒粉", new[] { "辣味" }, 6, new[] { "香辛料" }),
        ["dream_dust"] = new("梦尘", Array.Empty<string>()),
        ["nightmare_dust"] = new("梦魇尘", Array.Empty<string>()),
        ["fanta_pill"] = new("芬太", Array.Empty<string>(), effects: new() { ["生理性成瘾"] = 1, ["重欣快感"] = 1 }),
    };

    private static readonly Dictionary<string, (string Name, long Value)> Oils = new(StringComparer.Ordinal)
    {
        ["cooking_kelp_oil"] = ("藻油", 14),
        ["cooking_fungus_oil"] = ("菌香油", 21),
        [OilId] = ("合成植物油", 16),
        ["cooking_synthetic_animal_oil"] = ("合成动物油", 16),
        ["cooking_native_animal_oil"] = ("原生动物油", 26),
        ["cooking_native_plant_oil"] = ("原生植物油", 26),
    };

    internal const string BasicPantryPackId = "cooking_pantry_pack_basic";
    internal const string FinePantryPackId = "cooking_pantry_pack_fine";

    internal static bool IsTeaLeaf(GameItem? item) =>
        item != null && item.identifier is "cooking_green_tea" or "cooking_black_tea";
    internal static bool IsDrinkPowderFood(GameItem? item) =>
        item != null && item.identifier is "cooking_milk_powder" or "cooking_tapioca_pearl";

    internal static bool IsPantryPack(GameItem? item) =>
        item != null && item.identifier is BasicPantryPackId or FinePantryPackId or DrinkBasic or DrinkPlus or DrinkFine or DrinkTeaPack;

    static partial void RefreshFilledWaterLabel(GameItem vessel);

    private static void RegisterPantry(ModItemDirectory directory)
    {
        // Legacy dishes have aggregate solid tags only. Resolve known mod foods
        // by their saved display names without creating any game items.
        CookedIngredientState.LegacyCatalog = PantryFoods.Values.GroupBy(food => food.Name)
            .Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.First().Tags);
        directory.Add("cooking_stolen_paste", MakeStolenPaste);
        directory.Add(EarthWineId, MakeImportedWine);
        RegisterDrinkPacks(directory);
        directory.Add(BasicPantryPackId, MakeBasicPantryPack);
        directory.Add(FinePantryPackId, MakeFinePantryPack);
        foreach (var pair in PantryFoods)
            directory.Add(pair.Key, () => MakePantryFood(pair.Key, pair.Value));
        foreach (var pair in Seasonings.Where(pair => pair.Key.StartsWith("cooking_", StringComparison.Ordinal)))
            directory.Add(pair.Key, () => InitSpicePack(pair.Key is RadioSaltId or HotSaltId or PotassiumSaltId
                ? MakeReactorSeasoning(pair.Key, pair.Value)
                : MakeFood(pair.Key, pair.Value.Name,
                pair.Value.Tastes.Count == 0 ? "食用许可与消毒许可由不同部门签发。" : string.Join("、", pair.Value.Tastes.Keys),
                pair.Key switch
                {
                    "cooking_edible_disinfectant" => "cooking_seasoning",
                    "cooking_vinegar" or "cooking_pod_syrup" or "cooking_soy" or "cooking_fish_sauce"
                        => pair.Key + "_large",
                    _ => pair.Key
                }, pair.Value.Value)));
        foreach (var pair in Oils)
            directory.Add(pair.Key, () => MakeOil(pair.Key, pair.Value.Name, pair.Value.Value));
    }

    private static GameItem MakeBasicPantryPack() => MakePantryPack(
        BasicPantryPackId,
        "基础厨用补给箱",
        48,
        "右键「激活」拆封。\n内含：合成植物油(250mL)×1、食盐×1、合成酱油×1、配给醋×1、菌鲜粉×1。",
        "标准空间站后厨周转箱，密封状态下按食品补给整箱计价，不受净水行情波动影响。",
        PantryPacks[BasicPantryPackId]);

    private static GameItem MakeFinePantryPack() => MakePantryPack(
        FinePantryPackId,
        "风味油料精品箱",
        92,
        "右键「激活」拆封。\n内含：原生植物油(250mL)×1、原生动物油(250mL)×1、鱼露×1、胡椒粉×1、糖浆×1。",
        "中上层餐饮专线供货的精选风味油与复合调料箱，开箱即得整套提鲜增香配料。",
        PantryPacks[FinePantryPackId]);

    private static GameItem MakePantryPack(string id, string name, long value, string desc, string flavor, string[] contents)
    {
        var item = ItemDirectory.CreateEmptyItem(id);
        item.SetName(name)
            .SetSpriteAndShapeFromMod(ModEntry.Id, id)
            .SetValue(value)
            .SetStack(1);
        item.SetGameItemType(TypeHelper.FOOD);
        item.shortDescription = desc;
        item.flavorText = flavor;
        bool opening = false;
        bool Ready(GameItem pack) => pack.identifier == id && pack.unitCount > 0 &&
            !opening && AvailableForMixing(pack) && CanStockPack(id);
        item.canActivateSlotItemFunc = (cur, _, _) => Ready(cur);
        item.mayActivateSlotItemFunc = (cur, _, _) => Ready(cur);
        item.onActivateSlotItemFunc = (pack, origin, _) =>
        {
            if (pack == null || origin == null || !ReferenceEquals(origin, pack.parentInventory) || !Ready(pack)) return;
            int count = pack.unitCount;
            bool answered = false;
            UnpackPantryPackOrWarn(() =>
            {
                if (answered || opening) return;
                answered = true;
                opening = true;
                try { TryOpenPantryPack(pack, origin, count, id, contents); }
                finally { opening = false; }
            });
        };
        return item;
    }

    private static bool TryOpenPantryPack(GameItem pack, GameInventory origin, int count, string id, string[] contents)
    {
        bool SamePack() => count > 0 && pack.identifier == id && pack.unitCount == count &&
            ReferenceEquals(pack.parentInventory, origin) && !(pack is GameItemElement elem && elem.IsDestroyed()) &&
            AvailableForMixing(pack);
        if (!SamePack() || !CanStockPack(id) || !ReferenceEquals(contents, PantryPacks[id])) return false;
        var staged = new List<GameItem>(contents.Length);
        bool committed = false;
        try
        {
            // Stage the entire stock first. Never merge stacks: a rejected placement
            // must be reversible without taking anything from an existing item.
            foreach (var key in contents)
            {
                var child = ModHelper.SpawnItem(key);
                if (child == null || child.parentInventory != null || staged.Contains(child)) return false;
                staged.Add(child);
                if (child.identifier != key || child.unitCount != 1) return false;
                ModHelper.SetItemOwnerShip(child, true);
                if (!GeneralHelper.IsItemOwned(child)) return false;
            }
            var target = origin as GameGridInventory ?? EmporiumEntry.Instance?.invElement;
            if (target == null || target.IsInsertLocked() || target.IsRemoveLocked() || !SamePack()) return false;
            foreach (var child in staged)
                if (child.parentInventory != null || !MoveItem(child, target)) return false;
            var placed = target.childItems;
            for (int i = 0; i < staged.Count; i++)
            {
                var child = staged[i];
                if (!ReferenceEquals(child.parentInventory, target) || !placed.Contains(child) ||
                    child.identifier != contents[i] || child.unitCount != 1 || !GeneralHelper.IsItemOwned(child)) return false;
            }
            if (!SamePack()) return false;
            if (count == 1)
            {
                if (!origin.Expel(pack)) return false;
                committed = true;
                pack.Destroy();
            }
            else
            {
                pack.SetUnitCount(count - 1);
                committed = pack.unitCount == count - 1;
            }
            return committed;
        }
        catch (Exception error)
        {
            log?.Log($"[COOKING_PACK] {id} committed={committed} {error.Message}");
            return committed;
        }
        finally
        {
            if (!committed)
            {
                foreach (var child in staged)
                {
                    try { child.parentInventory?.Expel(child); }
                    catch (Exception error) { log?.Log($"[COOKING_PACK_RECALL] {child.identifier} {error.Message}"); }
                    try { child.Destroy(); }
                    catch (Exception error) { log?.Log($"[COOKING_PACK_DESTROY] {child.identifier} {error.Message}"); }
                }
            }
        }
    }

    private static void UnpackPantryPackOrWarn(Action unpack)
    {
#if COOKING_WALL
        if (PlayerStore.HasInstance && WallPreview.IsKitchenUnlocked(PlayerStore.Instance))
        {
            unpack();
            return;
        }
#endif
        var confirm = GenericConfirmationUIManager.Instance;
        if (confirm == null)
        {
            unpack();
            return;
        }
        confirm.OpenPanel(
            "尚未开通后厨餐饮业务。拆封后的油瓶和散装调料不便按整箱转手，确认现在拆开补给箱吗？",
            LocHelper.GetLocalizedMainMenu("yes"),
            LocHelper.GetLocalizedMainMenu("no"),
            () =>
            {
                confirm.ClosePanel();
                unpack();
            },
            () =>
            {
                confirm.ClosePanel();
            });
    }

    private static GameItem MakePantryFood(string id, PantryFood definition)
    {
        // SaveManager restores the saved shape and sprite key together. Keep the original
        // 16px key for packed legacy grids, and use the larger sprite only on new stock.
        string sprite = id switch
        {
            "cooking_leaf_cabbage" or "cooking_meat_brick" or "cooking_vat_fillet" or "cooking_synthetic_flour"
            or "cooking_blood_tofu" or "cooking_bean_curd" or "cooking_rice_cake" or "cooking_space_paste"
            or "cooking_starch_root" or "cooking_sugar_pod" or "cooking_tube_onion" or "cooking_pectin_jam"
            or "cooking_space_yogurt" or "cooking_dry_noodle" or "cooking_fermented_solids" or "cooking_pickled_leaf"
            or "cooking_hot_grain" or "cooking_vat_egg" or "cooking_meat_fungus" or "cooking_fermented_dream_cap"
            or "cooking_fat_paste" or "cooking_rotten_paste" or "cooking_spoiled_paste" or "cooking_residue_paste" or "cooking_fish_offal"
            or "cooking_rat_offal" or "cooking_hull_moss" or "cooking_dream_moss" or "cooking_acid_grass" or "cooking_gutter_fish_feed"
                => id + "_large",
            _ => id
        };
        var item = MakeFood(id, definition.Name, string.Join("、", definition.Tags.Where(tag => tag != "可取出")),
            sprite, definition.Value);
        if (id == PreserveBatch.Curd) item.shortDescription = "太空酸奶与植脂乳粉封存而成。可切片、绞馅或调饮。";
        if (id == FlourId) BindFlour(item);
        if (id == AlienCargoId)
        {
            ContrabandHelper.InitContrabandItem(item, 1);
            item.shortDescription = "未过检疫的异星菌簇。轻度违禁，做成菜也保留来源。";
        }
#if COOKING_WALL
        if (id is "cooking_vat_egg" or "cooking_earth_egg") BindEgg(item);
#endif
        BindCutLook(item);
        if (definition.Calories > 0)
            item.ModifyTag(FoodItemHelper.CALORIE_VALUE_TAG, tag => tag.Enable().SetInt(definition.Calories), false);
        if (definition.Tags.Contains("肉"))
            item.ModifyTag(FoodItemHelper.MEAT_FOOD_TAG, tag => tag.Enable(), false);
        // DecodeNodesInternal replaces the factory name with SaveItemNode.name.
        if (id == "cooking_earth_apple")
            item.onLoaded += loaded =>
            {
                if (loaded.name == IngredientDisplay.LegacyApple) loaded.SetName(definition.Name);
            };
        Cellar.Bind(item);
#if COOKING_WALL
        if (id == PearShipment.Fruit) item.onLoaded += PearShipment.Restore;
#endif
        return InitializePantryFreshness(item);
    }

    private static GameItem MakeOil(string id, string name, long value)
    {
        var bottle = DirectoryMaster.Item("mini_bottle", true);
        bottle.identifier = id;
        bottle.SetName(name).SetValue(value);
        WaterHelper.EmptyContainer(bottle);
        WaterHelper.AddLiquid(bottle, Liquid.LIQUID_FAT, 250000);
        RefreshFilledWaterLabel(bottle);
        long filled = WaterHelper.GetCurrentCapacityUL(bottle);
        decimal lots=filled/(decimal)IngredientOrigin.LotUl;
        var state = new VesselState { Volume = filled, Cost = value, Sources = new[] { name },
            Material = new MaterialState { OilCost = value, SourceAmounts = new() { [name] = lots },
                IngredientAmountsById = new() { [id] = lots } } };
        state.Tags[name] = lots;
        state.Tastes = NativeLiquidProfiles.NewOilTastes(id, checked((int)filled));
        // The native aroma belongs to the oil itself. IngredientOrigin already
        // follows the lot, so only mark its flavor here, never its amount twice.
        state.Material.AppliedTaste=new(state.Tastes);
        state.Material.Infusion=new OilInfusion { Flavors=new(state.Tastes) };
        SaveVessel(bottle, state);
        // Preserve native 1x2 (250 mL) mini_bottle grid shape, tags and capacity.
        string initialSprite = BottleLook.Key(BottleLook.OilStyle(id, 2), BottleLook.LiquidTone(id, Liquid.LIQUID_FAT), BottleLook.Max);
        bottle.SetSprite(ModEntry.Id, initialSprite);
        bottle.useSpriteFromMod = true;
        // Allow equipping oil bottles via right-click -> Equip to click-pour into woks.
        bottle.canUseOutsideCombat = true;
        bottle.maySelectSlotItemFunc = (cur, _, _) => GeneralHelper.IsItemEffectivelyOwned(cur);
        bottle.canSelectSlotItemFunc = (cur, _, _) => GeneralHelper.IsItemEffectivelyOwned(cur) && WaterHelper.GetCurrentCapacityUL(cur) > 0;
        bottle.mayThisTargetItemFunc += (cur, target) => target != null && IsWok(target) && CanDrop(target, cur);
        bottle.canThisTargetItemFunc += (cur, target) => target != null && IsWok(target) && CanDrop(target, cur);
        // Pure room-temperature cooking oil has no vanilla chemical reactions;
        // fast-path its per-second/360x-night tick while passing through mixed or heated liquids.
        var nativeTick = bottle.onOneSecondItemFunc;
        if (nativeTick != null)
        {
            string fatTag = Liquid.GetCurrentPartFromId(Liquid.LIQUID_FAT);
            bottle.onOneSecondItemFunc = (cur, inv, slot) =>
            {
                int vol = WaterHelper.GetCurrentCapacityUL(cur);
                if (vol > 0 && cur.ReadTagInt(fatTag) == vol && !cur.IsTag("HEATING_TAG"))
                {
                    double temp = cur.ReadTagDouble("CONTAINER_TEMP_TAG");
                    if (Math.Abs(temp - 26.0) < 0.05) return;
                    ChemicalHelper.HandleAmbientTempDrop(cur);
                    return;
                }
                nativeTick(cur, inv, slot);
            };
        }
#if COOKING_WALL
        // The native transparent-bottle overlay appends _blue_25 and _hl_25 to
        // spritePath and looks them up in Items/water_container3. Our sprites
        // already include the contents, so keep only the MOD's full bottle art.
        bottle.getItemSpriteModifierForItemFunc = null;
        // The donor bottle may already have visible native liquid and gloss layers.
        if (bottle is GameItemElement view && !view.IsDestroyed()) view.HandleInnateModSprite();
        RefreshOilSkin(bottle);
        bottle.onLoaded += RestoreVanillaOilContainer;
        bottle.onLoaded += RefreshOilSkin;
#endif
        return bottle;
    }

    private static void ApplyServingIcon(GameItem item, bool package, FinishedPortion serving)
    {
        bool empty = serving.IsEmpty, seasoningOnly = serving.IsSeasoningOnly;
        string sprite = package
            ? (empty ? "cooking_empty_package" : seasoningOnly ? "cooking_packaged_seasoning" : PackagedFoodId)
            : (empty ? PlateId : seasoningOnly ? "cooking_plated_seasoning" : PlatedFoodId);
        if (!package && !empty)
        {
            string special = PanVisual.Special(serving.LooseItems.Count, serving.Tags, serving.Preparation);
            if (special.Length > 0) sprite = "cooking_plated" + special;
        }
#if COOKING_WALL
        if (ServingArtwork.Bind(item, sprite == PlatedFoodId ? serving : null, out bool refresh)) sprite = PlateId;
#endif
        item.SetSprite(ModEntry.Id, sprite);
        item.useSpriteFromMod = true;
#if COOKING_WALL
        if (refresh) ServingArtwork.Refresh(item);
#endif
    }

    private static bool IsSeasoning(GameItem item) => Seasonings.ContainsKey(item.identifier);

    private static SeasoningPortion? AddSeasoning(Pan pan, GameItem item)
    {
        var definition = Seasonings[item.identifier];
        if(IsSpicePack(item.identifier))
            return pan.AddSeasoningDose(definition.Name,item.identifier,1m/SpiceUses,definition.Tags,definition.Tastes,SeasoningCost(item));
        var portion = pan.AddSeasoning(definition.Name, trackDoneness: definition.Name is "梦尘" or "梦魇尘",
            tags: definition.Tags, tastes: definition.Tastes, cost: SeasoningCost(item), effects: definition.Effects);
        portion?.RecordSalt(item.identifier, 1m / SpiceUses);
        return portion;
    }

    private static IngredientPortion? AddRawIngredient(Pan pan, GameItem item)
    {
#if COOKING_WALL
        if(item.IsTag(PreserveRecord))
        {
            try
            {
                var state=Newtonsoft.Json.JsonConvert.DeserializeObject<PanState>(item.ReadTagString(PreserveRecord));
                if(state==null)return null;
                var source=Pan.RestoreState(PanKind.StewPot,state);
                if(source.Ingredients.Count!=1 || source.LiquidMicroliters!=0)return null;
                var piece=source.Ingredients.Single();
                if(!source.TryTransferIngredient(piece.Slot,pan))return null;
                pan.TrySetCut(piece.Slot,ReadCut(item));
                return piece;
            }
            catch(Newtonsoft.Json.JsonException){return null;}
        }
#endif
#if COOKING_WALL
        if (item.IsTag(PulpTag))
        {
            try
            {
                var part = ReadDrinkSolid(item);
                return part == null ? null : pan.AddPressResidue(part,ReadCut(item));
            }
            catch (Newtonsoft.Json.JsonException) { return null; }
        }
#endif
        bool meat = item.IsTag(FoodItemHelper.MEAT_FOOD_TAG);
        PantryFoods.TryGetValue(item.identifier, out var custom);
        string[] tags = custom?.Tags ?? NativeFoodProfiles.Tags(item, meat);
        tags = MeatOrigin.Apply(item, tags);
        if (IsBatter(item)) tags = BatterTags;
        // Both the stove and the drink press read this unit. Never add an
        // instance feature to the catalog array used by the next unit.
        if (!tags.Contains("奢侈品") && (item.IsGameItemType("LUXURY_ITEM") || item.IsTag("LUXURY_ITEM")))
            tags = tags.Append("奢侈品").ToArray();
        var tastes = custom == null ? NativeFoodProfiles.Tastes(item.identifier, meat)
            : custom.Tastes ?? (meat ? new Dictionary<string, decimal> { ["鲜味"] = 1 } : null);
        string profile = tags.FirstOrDefault(tag => tag is "鱼卵" or "营养果" or "淀粉根" or "石头果" or "肉") ?? item.name;
        var cut = ReadCut(item);
        var (releaseWater, releaseFat) = EstimateIntrinsicLiquids(item, tags, cut);
        if (IsBatter(item) || item.identifier == PreserveBatch.Curd) releaseWater = 0;
        bool bone=item.identifier==FishFrame.Id;
        var ingredient = pan.AddIngredient(item.name, cut: cut, tags: tags, tastes: bone?null:tastes, cost: BaseCost(item),
            calories: Math.Max(0, item.ReadTagInt(FoodItemHelper.CALORIE_VALUE_TAG)),
            foodThermal: FoodThermalProfile.ForFood(profile),
            releasableWaterMicroliters: bone?0:releaseWater,
            releasableFatMicroliters: bone?0:releaseFat);
        if(bone && ingredient!=null) ingredient.Frame=new FishFrame{InitialCost=ingredient.Cost,InitialCalories=ingredient.Calories};
        if (ingredient != null && item.identifier == PreserveBatch.Curd)
        {
            // Unsealed test samples have no jar record. A real jar returned its measured ledger above.
            var material = ingredient.Contents.Material;
            material.SourceAmounts.Clear();
            foreach (string id in new[] { PreserveBatch.Yogurt, PreserveBatch.MilkPowder })
            {
                material.SourceAmounts[PantryFoods[id].Name] = ingredient.SolidAmount;
                material.IngredientAmountsById[id] = ingredient.SolidAmount;
            }
        }
        else if (ingredient != null) ingredient.Contents.Material.IngredientAmountsById[item.identifier] = ingredient.SolidAmount;
        return ingredient;
    }

    private static (long WaterUL, long FatUL) EstimateIntrinsicLiquids(GameItem item, string[] tags, CutLevel cut)
    {
        // Cooking releases 10% (Whole) -> 22% (VeryFinelyMinced) of free cellular moisture / rendered fat.
        double releaseFraction = 0.10 + (int)cut * 0.02;

        // First honor vanilla ChemicalHelper composition (e.g. Nutrifruit S/M/L/XL 118..628 mL, Coffee beans 5 mL fat).
        long nativeWater = item.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_WATER));
        long nativeFat = item.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_FAT));
        if (nativeWater > 0 || nativeFat > 0)
        {
            long w = Math.Min(120000L, (long)Math.Round(nativeWater * releaseFraction));
            long f = Math.Min(60000L, (long)Math.Round(nativeFat * releaseFraction));
            return (w, f);
        }

        // Mod & vanilla non-blendable foods calibrated to the same 200 mL Nutrifruit benchmark.
        bool HasTag(string t) => Array.IndexOf(tags, t) >= 0;
        long baseWaterUL = 40000L; // default ~40 mL total -> 4-9 mL released
        long baseFatUL = 0L;

        if (HasTag("脂肪") || item.identifier is "fat_meat" or "cooking_fat_paste")
        {
            baseWaterUL = 60000L;
            baseFatUL = 160000L; // renders 16-35 mL oil when cooked!
        }
        else if (HasTag("面条") || HasTag("粉末") || HasTag("配给品") || HasTag("谷物") || HasTag("淀粉根") || HasTag("块茎"))
        {
            baseWaterUL = 35000L; // dry staples: only 3.5-8 mL moisture
        }
        else if (HasTag("菌类"))
        {
            baseWaterUL = 45000L; // aligned with vanilla dream_cap
        }
        else if (HasTag("蔬菜") || HasTag("叶菜") || HasTag("茄果") || HasTag("水果") || HasTag("甜品") || HasTag("乳制品") || HasTag("果制品"))
        {
            baseWaterUL = 220000L; // juicy produce: 22-48 mL moisture
        }
        else if (HasTag("肉") || HasTag("鱼") || HasTag("水产") || HasTag("血制品") || HasTag("蛋") || HasTag("豆类") || HasTag("合成蛋白"))
        {
            baseWaterUL = 140000L; // fresh protein: 14-31 mL moisture
            if (HasTag("肉") || HasTag("鱼")) baseFatUL = 25000L; // subtle natural grease 2.5-5.5 mL
        }

        return ((long)Math.Round(baseWaterUL * releaseFraction), (long)Math.Round(baseFatUL * releaseFraction));
    }
}
