#if COOKING_WALL
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ProbablyStolenCooking.Core;
using static ProbablyStolenCooking.Integration.CookingGameplay;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Create the test supply from real ingredient records and the same heat,
    // extraction and plating routines as the player's food. Never set a night tag.
    internal static GameItem? TestOvernightSample(string id)
    {
        IngredientPortion? Load(Pan pan, string key, CutLevel cut = CutLevel.Whole)
        {
            var raw = ModHelper.SpawnItem(key);
            if (raw == null) return null;
            try
            {
                if (cut != CutLevel.Whole) raw.ModifyTag(CutTag,t => t.Enable().SetInt((int)cut),false);
                return TryLoadFood(pan,raw);
            }
            finally { raw.Destroy(); }
        }

        Pan? Cook(string key, CutLevel cut)
        {
            var pot = new Pan(PanKind.StewPot) { Heat = HeatLevel.High };
            if (Load(pot,key,cut) is not { } solid || !pot.TryPourWater(800)) return null;
            pot.IsCovered = true;
            for (int t=0; t<240 && solid.Thermal.Maturity<100; t++) pot.AdvanceDaytimeTick();
            pot.Heat = HeatLevel.Off;
            pot.IsCovered = false;
            return solid.Thermal.Maturity >= 100 && solid.Thermal.Charring < 25 ? pot : null;
        }

        bool fish = id == "sample_fish_soup";
        var sample = ModHelper.SpawnItem(fish ? BowlId : PlatedFoodId);
        if (sample == null) return null;
        bool ready = false;
        try
        {
            if (fish)
            {
                if (Cook("cooking_vat_fillet",CutLevel.Whole) is not { } pot ||
                    !pot.TryTakeLiquid(UtensilRules.BowlMilliliters*1000L,LiquidTool.Ladle,out var portion) || portion == null)
                    return null;
                using var writing = new KitchenVesselWrite(sample);
                WaterHelper.AddLiquid(sample,Liquid.LIQUID_WATER,checked((int)portion.WaterMicroliters));
                WaterHelper.AddLiquid(sample,Liquid.LIQUID_FAT,checked((int)portion.OilMicroliters));
                sample.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG,t => t.Enable().SetDouble(portion.MixedTemperatureCelsius),false);
                var state = new VesselState();
                state.Receive(portion);
                if (state.Volume != WaterHelper.GetCurrentCapacityUL(sample)) return null;
                SaveVessel(sample,state);
            }
            else
            {
                var tray = new Pan(PanKind.StewPot);
                var layout = new string[6];
                var artwork = new string[6];
                void Cell(int index,string key,IngredientPortion piece)
                {
                    layout[index] = piece.Name;
                    artwork[index] = ColdPlateArt.Cell(key,piece,piece.Cut);
                }
                if (id == "sample_acid_root")
                {
                    if (Cook("cooking_starch_root",CutLevel.RoughChopped) is not { } pot ||
                        !pot.TryTakeLiquid(pot.LiquidMicroliters,LiquidTool.Ladle,out _)) return null;
                    var root = pot.FinishScored("熟淀粉根",1).Single();
                    if (tray.AddFinishedPortion(root,coldAssembly:true) is not { } piece) return null;
                    Cell(0,PlatedFoodId,piece);
                }
                int i = id == "sample_acid_root" ? 1 : 0;
                foreach (string key in id == "sample_acid_root" ? new[]{"cooking_acid_grass"} :
                    new[]{"cooking_sugar_pod","cooking_pectin_jam","cooking_space_yogurt"})
                {
                    if (Load(tray,key) is not { } piece) return null;
                    Cell(i++,key,piece);
                }
                if (tray.FinishCold(layout,20,artwork) is not { } plate) return null;
                plate.ColdDressing = "plain";
                WriteServing(sample,plate,false,StoreStation.GetDayCounter());
            }
            ready = OvernightRecipe(sample) == (fish ? FishJelly : id == "sample_acid_root" ? ColdRecipe.Root : ColdRecipe.Pudding);
            return ready ? sample : null;
        }
        finally { if (!ready) sample.Destroy(); }
    }

    internal static IEnumerable<string> TestPantryFoods() => PantryFoods.Keys;
    internal static IEnumerable<string> TestSpices() => Oils.Keys.Concat(Seasonings.Keys.Where(
        id => id.StartsWith("cooking_", StringComparison.Ordinal))).Concat(BottleLook.JarIds);
}

internal static partial class WallPreview
{
    private const string TestScenario = ModEntry.Id + ".kitchen_test";
    private const string TestIssued = PrefixKey + "test.issued.v1";
    private const string TestPending = PrefixKey + "test.pending.v1.";
    private const string OreRestock = PrefixKey + "test.restock.soup.ore";
    private const string TeaRestock=PrefixKey+"test.restock.tea.052";
    private static readonly string[] TeaKit={"cooking_taro", "cooking_popping", "cooking_coconut"};
    private static IEnumerable<string> TeaSupplies(string key)=>key switch
    {
        "machines"=>new[]{"energy_credit"},
        "drinks"=>TeaKit.Concat(new[]{"kotton_fabric","kotton_fabric","base_water","coffee_bean",
            "small_raw_meat","sample_mince",DrinkCupId,DrinkBottleId}),
        _=>Array.Empty<string>()
    };
    private const string PowderRestock = PrefixKey + "test.restock.powder.051";
    private static readonly string[] TestPowders = {"cooking_dough_corn_flour","cooking_dough_corn_starch",MetalDustId};
    private const string DoughRestock = PrefixKey + "test.restock.dough.050";
    private const string TestRestock48 = PrefixKey + "test.restock.048";
    private const string TestRestock50 = PrefixKey + "test.restock.050";
    private const string BakeRestock=PrefixKey+"test.restock.bake.01";
    private static readonly string[] BakeKit={"small_raw_meat","small_raw_meat","sample_pie","energy_credit",PlateId};
    private const string WineRestock=PrefixKey+"test.restock.wine.01";
    private static readonly string[] WineKit={ "wine_bottle","wine_bottle","wine_bottle","pure_water","pure_water",
        "wine_yeast","wine_yeast","wine_superyeast","wine_berry","cooking_hydro_apple","cooking_hydro_apple",
        "cooking_earth_apple","cooking_stone_fruit","cooking_sugar_pod" };
    private const string ColdRestock=PrefixKey+"test.restock.cold.01";
    private static readonly string[] ColdKit={ ColdTrayId, PlateId, PlateId, "cooking_hydro_apple","cooking_red_tomato","cooking_leaf_cabbage","cooking_vinegar" };
    private const string GrillRestock=PrefixKey+"test.restock.grill.01";
    private static readonly string[] GrillKit={GrillId,BrushId,SkewerId,SkewerId,SkewerId,"energy_credit",
        "cooking_soy",PlateId,PlateId,PlateId,"small_raw_meat","small_raw_meat","cooking_starch_root"};
    private const string ManualsRestock = PrefixKey + "test.restock.manuals.053";
    private static readonly string[] ExtraManuals = { DrinkManualId, DoughManualId };
    private const string TestBox = "cooking_test_box_";
    // Persistent suffixes. Never reuse a key for another kind of box.
    private static readonly (string Key, string Title)[] Boxes =
    {
        ("machines","设备与供电"), ("tools","锅具与工具"), ("service","杯瓶与餐具"),
        ("water","水与原版瓶"), ("drinks","调饮原料"), ("food","食材样本"),
        ("spices","调料与油"), ("papers","证件与补给"),
        ("bakery","白案工具与蒸笼"), ("flour","面粉、馅料与面坯")
    };

    private static void RegisterKitchenTestStart() =>
        ModHelper.AddStartingScenario(ModEntry.Id, id: TestScenario, title: () => "厨房测试",
            description: () => "独立测试档。吧台下打开各分类箱即可试菜、调饮和灌装。测试物资只发一次，正常经营请选「深空厨师」。",
            startWith: new Func<string>[]
            {
                () => "三级厨房，双灶、双探头、冰箱、烤箱、摄像头和工作台已就绪",
                () => "白案箱和粉料箱有蒸笼、面皮和面条。储物区放不下时，查看柜台后侧",
                () => "杯瓶与餐具箱内有满杯托、满瓶托和盘架。咖啡豆在调饮原料箱",
                () => "厨师证在证件箱，选一张摆进展示柜即可接单"
            }, onStart: StartKitchenTest, iconKey: ModEntry.Id + ":" + JuicerId,
            tag: () => "测试专用", tagTone: StartingScenario.TagTone.Positive,
            skipIntro: true, comingSoon: false);

    internal static void RegisterTestBoxes(ModItemDirectory directory)
    {
        foreach (var box in Boxes)
        {
            directory.Add(TestBox + box.Key, () =>
            {
                var (window, grid) = DirectoryUtils.CreateInventoryWindow(17, 10);
                var item = ItemDirectory.CreateEmptyItem(TestBox + box.Key);
                item.SetName("试用箱 · " + box.Title).SetContentWindow(window)
                    .SetSpriteAndShapeFromMod(ModEntry.Id, ChefStorageBayId).SetValue(0);
                item.SetGameItemType("STORAGE");
                item.SetStack(1);
                item.shortDescription = box.Key switch
                {
                    "machines" => "烤架、烤签、酱刷和肉在这里。肉馅饼生坯可入烤箱。鱼汤、布丁底和酸根盘请放冰箱，明早取。",
                    "bakery" => "和面盆、专业白案台和自动揉面机都能做面。蒸笼放到煮锅或炖锅上。",
                    "flour" => "一份小麦粉先试 35 mL 水。面皮可放回白案包馅，面条能直接下锅。",
                    "service" => "饮料杯托和饮料瓶托各一件。点击托架取一只，拖入同款空杯或空瓶补充。",
                    "drinks" => "用水、茶叶和植脂乳粉调奶茶，另加珍珠或芋圆。咖啡豆先磨粉。",
                    "water" => "有温室酸梨酒和地球葡萄酒。自己酿时，酸梨在食材箱。",
                    "food" => "有火星土豆、黄油和未登记异星原料。未登记菌簇做成菜仍属轻度违禁。",
                    _ => "打开取用。仅「厨房测试」档会收到新版本的增补物资。"
                };
                ContainerHelper.InitContainerItemIncludeContainer(grid, item);
                var allowed = grid.mayInventoryAddItemFunc;
                grid.mayInventoryAddItemFunc = (child, target) => child != null &&
                    !child.identifier.StartsWith(TestBox, StringComparison.Ordinal) &&
                    !child.IsGameItemType("STORAGE") &&
                    !child.IsTag("BACKPACK_TAG") && (allowed == null || allowed(child, target));
                return item;
            });
        }
    }

    // Keep each release delta immutable. Both fresh starts and earlier test saves use it.
    private static IEnumerable<string> Supplies48(string key) => key switch
    {
        "service" => new[] { CupRackId, BottleRackId },
        "machines" => new[] { "cooking_temper_station" },
        "drinks" => Enumerable.Repeat("coffee_bean",6),
        "water" => new[] { "mini_bottle", "small_bottled_water" },
        _ => Array.Empty<string>()
    };

    private static IEnumerable<string> Supplies50(string key) => key switch
    {
        "machines" => new[] { MincerId, TrashModuleId },
        "drinks" => new[] { "cooking_green_tea", "cooking_green_tea", "cooking_black_tea", "cooking_black_tea",
            "cooking_milk_powder", "cooking_milk_powder", "cooking_tapioca_pearl", "cooking_tapioca_pearl" },
        "papers" => new[] { DrinkTeaPack },
        _ => Array.Empty<string>()
    };

    private static IEnumerable<string> TestContents(string key) =>
        key=="flour"?DoughSupplies(key).Concat(TestPowders):key=="bakery"?DoughSupplies(key) : BaseSupplies(key).Concat(Supplies48(key)).Concat(Supplies50(key)).Concat(TeaSupplies(key));

    private static IEnumerable<string> DoughSupplies(string key)
    {
        static IEnumerable<string> Copies(string id,int count) => Enumerable.Repeat(id,count);
        return key switch
        {
            "bakery" => new[] { "cooking_dough_bench","cooking_dough_kneader", SteamerId, StewPotId,
                "welder", "cooking_dough_basin","cooking_dough_roller","cooking_dough_scraper",
                LidId, KnifeId, "system_module_performance","system_module_quality" }
                .Concat(Copies("energy_credit",3)).Concat(Copies("cooking_dough_film",6)),
            "flour" => new[] { "base_water","pure_water","sample_skins","sample_noodles",
                "cooking_dough_alkali","cooking_dough_soda","cooking_dough_gluten",
                "cooking_dough_starch","cooking_dough_rice_flour",SaltId,"cooking_hot_grain_powder" }
                .Concat(Copies("cooking_dough_wheat_flour",8)).Concat(Copies(PreparationRules.FlourId,3))
                .Concat(Copies("wine_yeast",4)).Concat(Copies("small_raw_meat",4))
                .Concat(Copies("cooking_leaf_cabbage",2)),
            _ => Array.Empty<string>()
        };
    }

    // Exercise the real station format. A naked factory-spawned dough piece has no recipe.
    private static GameItem? TestDough(bool strips,bool filled=false)
    {
        var batch=new DoughBatch();
        // Read the live supply just like DoughStation.Mix. A second hard-coded
        // wheat profile made test skins carry 300 kcal instead of the actual 185.
        var flour=ModHelper.SpawnItem("cooking_dough_wheat_flour");
        if(flour==null)return null;
        try
        {
            var input=BeverageMachine.Portion(flour,"food");
            if(input==null || !batch.Add(input,"flour",100000))return null;
        }
        finally { flour.Destroy(); }
        if(!batch.Add(new DrinkInput {Name="水",Cost=.14m},"water",35000))return null;
        batch.AutoKnead();
        if(!batch.Preset(strips?"strip":"round",strips||filled?1:12)) return null;
        if(filled)
        {
            var meat=ModHelper.SpawnItem("small_raw_meat");
            if(meat==null)return null;
            try
            {
                var part=BeverageMachine.Portion(meat,"food");
                if(part==null || !part.Mince(0) || !batch.Add(part,"filling",50000) ||
                    !batch.Form("fold",1,true))return null;
            }
            finally { meat.Destroy(); }
        }
        var piece=ModHelper.SpawnItem("cooking_dough_piece");
        if(piece==null)return null;
        WriteDough(piece,batch);
        if(ReadDough(piece)?.Count==batch.Count)return piece;
        piece.Destroy();
        return null;
    }

    private static IEnumerable<string> BaseSupplies(string key)
    {
        static IEnumerable<string> Copies(string id,int count) => Enumerable.Repeat(id,count);
        return key switch
        {
            "machines" => new[] { "printer", PreserveJarId, PackagerId, JuicerId, MixerId, PlateChipId, DrinkChipId }
                .Concat(Copies("energy_credit",3)).Concat(Copies("system_module_performance",2))
                .Concat(Copies("system_module_quality",2)).Concat(Copies("printer_plastic",8)),
            "tools" => new[] { BoilingPotId, StewPotId, WokId, FryingPanId, BoardId, KnifeId,
                "kitchen_knife", SpatulaId, LadleId, LidId, LidId, "common_ore" }.Concat(Copies(BowlId,4)),
            "service" => new[] { PlateRackId }.Concat(Copies(DrinkCupId,8))
                .Concat(Copies(DrinkBottleId,8)).Concat(Copies(PlateId,4)),
            "water" => Copies("base_water",2).Concat(Copies("pure_water",2))
                .Concat(Copies("large_bottled_water",2)).Concat(Copies("bottled_water",4)),
            "drinks" => Copies(EarthColaId,1).Concat(Copies("cooking_earth_apple",8)).Concat(Copies("nutrifruit",8))
                .Concat(Copies("cooking_space_yogurt",8)).Concat(Copies("coffee_bean",6))
                .Concat(Copies("cooking_sugar_pod",4)).Concat(Copies("small_raw_meat",4)),
            "food" => TestPantryFoods().Except(TeaKit),
            "spices" => TestSpices(),
            "papers" => new[] { DrinkBasic, DrinkPlus, DrinkFine, ChefManualId, DrinkManualId, DoughManualId, CardId, PostcardId, ChefCert1Id, ChefCert2Id,
                ChefCert3Id, "sign_food", BasicPantryPackId, FinePantryPackId },
            _ => throw new ArgumentException(key)
        };
    }

    private static readonly (string Batch,string Box,string Item,int Count,bool InOriginalBox)[] SupplyBatches =
    {
        (OreRestock,"tools","common_ore",1,true),
        (PrefixKey+"test.restock.yogurt_curd.v1","food","cooking_yogurt_curd",1,true),
        (PrefixKey+"test.restock.milk_block.v1","food","cooking_milk_block",1,true),
        (PrefixKey+"test.restock.algae_sheet.v1","food","cooking_algae_sheet",1,true),
        (PrefixKey+"test.restock.toasted_grub.v1","food","cooking_toasted_grub",1,true),
        (PrefixKey+"test.restock.breakfast.v1","food","cooking_ration_ham",1,true),
        (PrefixKey+"test.restock.breakfast.v1","food","cooking_earth_chicken",1,true),
        (PrefixKey+"test.restock.cola.v1","drinks",EarthColaId,1,true),
        (PrefixKey+"test.restock.overnight.v1","machines","sample_fish_soup",1,false),
        (PrefixKey+"test.restock.overnight.v1","machines","sample_pudding_base",1,false),
        (PrefixKey+"test.restock.overnight.v1","machines","sample_acid_root",1,false),
        (PrefixKey+"test.restock.preserve.v1","machines",PreserveJarId,1,true),
        (PrefixKey+"test.restock.preserve.v1","food","cooking_pickled_cucumber",1,true),
        (PrefixKey+"test.restock.earthfoods.v1","food","cooking_earth_egg",1,true),
        (PrefixKey+"test.restock.earthfoods.v1","food","cooking_earth_steak",1,true),
        (PrefixKey+"test.restock.earthfoods.v1","food","cooking_earth_potato",1,true),
        (PrefixKey+"test.restock.market.v1","food",MarsPotatoId,1,true),
        (PrefixKey+"test.restock.market.v1","food",AnimalButterId,1,true),
        (PrefixKey+"test.restock.market.v1","food",AlienCargoId,1,true),
        (PrefixKey+"test.restock.market.v1","water",EarthWineId,1,false),
        (PrefixKey+"test.restock.grainwine.v1","water","sample_grain_wine",1,false),
        (PrefixKey+"test.restock.grainwine.v1","water","sample_grain_spirit",1,false),
        (PrefixKey+"test.restock.pearwine.v1","water","sample_pear_wine",1,false),

        (PrefixKey+"test.restock.hydroproduce.v1","food","cooking_cucumber",1,true),
        (PrefixKey+"test.restock.hydroproduce.v1","food","cooking_purple_lettuce",1,true),
        (PrefixKey+"test.restock.hydroproduce.v1","food","cooking_sour_pear",1,true),
        (PrefixKey+"test.restock.framegrain.v1","food","cooking_fish_frame",1,true),
        (PrefixKey+"test.restock.framegrain.v1","food","cooking_malt_grain",1,true)
    };

    private static void QueueSupplyBatches(Dictionary<string,string> data, bool newTest)
    {
        foreach (var batch in SupplyBatches.GroupBy(entry => entry.Batch))
        {
            if (data.ContainsKey(batch.Key)) continue;
            foreach (var box in batch.GroupBy(entry => entry.Box))
            {
                string key = TestPending + box.Key;
                var pending = data.TryGetValue(key,out string? raw) && !string.IsNullOrEmpty(raw)
                    ? raw.Split(',').ToList() : new List<string>();
                foreach (var entry in box)
                {
                    if (newTest && entry.InOriginalBox) continue;
                    // A previously queued copy of the ore from C1 counts toward this one-off delivery.
                    int count = entry.Batch == OreRestock ? Math.Max(0,entry.Count-pending.Count(id=>id==entry.Item)) : entry.Count;
                    pending.AddRange(Enumerable.Repeat(entry.Item,count));
                }
                if (pending.Count>0) data[key]=string.Join(",",pending);
            }
            data[batch.Key]="1";
        }
    }

    private static void StartKitchenTest()
    {
        var store = PlayerStore.Instance;
        if (store == null || store.startScenarioId != TestScenario) return;
        var data = store.ModData();
        if (data.ContainsKey(TestIssued)) return;
        EnsureKitchenNetworkUpgradesRegistered();
        NetworkUpgrade.AddMissingAfterLoad();
        if (store.networkUpgrade != null && store.networkUpgrade.TryGetValue(UpgradeKitchen1, out var upgrade))
            upgrade.state = 2;
        data[PermitKey] = ((int)Permit.Both).ToString();
        data[GrantedTierKey] = "3";
        data[RetiredChefDueKey] = "2";
        data[PrefixKey + "installed"] = ((int)Repairs.Known).ToString();
        ModHelper.SetModDataBool(ModEntry.Id, Delivered, true);
        ModHelper.SetModDataBool(ModEntry.Id, Met, true);
        data[PaperReceipt(LicenseId)] = "1";
        foreach (var box in Boxes) data[TestPending + box.Key] = string.Join(",", TestContents(box.Key));
        QueueSupplyBatches(data, true);
        data[TestRestock48] = "1";
        data[TestRestock50] = "1";
        data[DoughRestock] = "1";
        data[PowderRestock] = "1";
        data[TeaRestock] = "1";
        data[ManualsRestock] = "1";
        data[TestIssued] = "1";
        EnqueueCareerGrants(store, new[] { ChefStorageBayId });
        DeliverTestBoxes(store);
    }

    private static GameItem? TestMince()
    {
        var meat=ModHelper.SpawnItem("small_raw_meat");
        if(meat==null)return null;
        try
        {
            var part=BeverageMachine.Portion(meat,"food");
            return part!=null && part.Mince(0)?MakeDrinkResidue(part):null;
        }
        finally { meat.Destroy(); }
    }

    private static GameItem? TestSupply(string id)
    {
        var item = id switch
        {
            "sample_mince"=>TestMince(),
            "sample_fish_soup" or "sample_pudding_base" or "sample_acid_root" => TestOvernightSample(id),
            "sample_grain_wine"=>Cellar.GrainSample(),
            "sample_grain_spirit"=>CookingGameplay.GrainSpiritSample(),
            "sample_pear_wine"=>Cellar.PearSample(),

            "sample_pie"=>TestDough(false,true),
            "sample_skins" or "sample_noodles" => TestDough(id=="sample_noodles"),
            "printer" => PreBuiltItemHelper.CreatePrinter(),
            "nutrifruit" => PreBuiltItemHelper.CreateNutrifruitNormal(),
            "system_module_performance" => PreBuiltItemHelper.RandomPerformanceModule(),
            "system_module_quality" => PreBuiltItemHelper.RandomQualityModule(),
            "base_water" or "pure_water" => SpawnGrant("large_bottled_water"),
            _ => SpawnGrant(id)
        };
        if (item == null) return null;
        ModHelper.SetItemOwnerShip(item,true);
        if (id == PlateRackId) SetPlateRackCount(item, PlateRackMax);
        if (id is CupRackId or BottleRackId) SetRackQuantity(item,RackLimit(item));
        if (id == "energy_credit") PowerHelper.SetPowerSourceAt(item, item.ReadTagInt("power_source_item_max_energy"));
        if (id == "base_water") WaterHelper.FillWithBaseWater(item);
        if (id == "pure_water") WaterHelper.FillWithPureWater(item);
        return item;
    }

    private static void QueueRestock48(PlayerStore store)
    {
        var data = store.ModData();
        if (data.ContainsKey(TestRestock48)) return;
        // 0.4.47 already included the two count racks in NEW saves. The old eight-slot
        // carrier is a separate item and never gets converted, emptied or removed.
        var owned = EmporiumEntry.Instance.GetAllItems().Where(GeneralHelper.IsItemEffectivelyOwned)
            .Select(i => i.identifier).ToHashSet();
        foreach (var box in Boxes)
        {
            var key = TestPending + box.Key;
            var pending = data.TryGetValue(key,out var raw) && !string.IsNullOrEmpty(raw)
                ? raw.Split(',').ToList() : new List<string>();
            foreach (var id in Supplies48(box.Key))
            {
                if (id is CupRackId or BottleRackId && (owned.Contains(id) || pending.Contains(id))) continue;
                pending.Add(id);
            }
            if (pending.Count > 0) data[key] = string.Join(",",pending);
        }
        // Failed placement is retried through the persisted pending lists only.
        data[TestRestock48] = "1";
    }

    private static void QueueRestock50(PlayerStore store)
    {
        var data = store.ModData();
        if (data.ContainsKey(TestRestock50)) return;
        foreach (var box in Boxes)
        {
            var key = TestPending + box.Key;
            var pending = data.TryGetValue(key, out var raw) && !string.IsNullOrEmpty(raw)
                ? raw.Split(',').ToList() : new List<string>();
            pending.AddRange(Supplies50(box.Key));
            if (pending.Count > 0) data[key] = string.Join(",", pending);
        }
        data[TestRestock50] = "1";
    }

    // Only undelivered names survive. A used, sold or moved test item is never replaced.
    private static void DeliverTestBoxes(PlayerStore store)
    {
        if (store.startScenarioId != TestScenario || !store.ModData().ContainsKey(TestIssued)) return;
        var inventory = EmporiumEntry.Instance?.invElement;
        if (inventory == null) return;
        QueueRestock48(store);
        QueueRestock50(store);
        var data = store.ModData();
        QueueSupplyBatches(data, false);
        if(!data.ContainsKey(TeaRestock))
        {
            foreach(var category in new[]{"machines","drinks"})
            {
                var pendingKey=TestPending+category;
                string extra=string.Join(",",TeaSupplies(category));
                data[pendingKey]=data.TryGetValue(pendingKey,out var earlier)&&!string.IsNullOrEmpty(earlier)
                    ?earlier+","+extra:extra;
            }
            data[TeaRestock]="1";
        }
        if(!data.ContainsKey(DoughRestock))
        {
            foreach(var box in Boxes)
            {
                var added=DoughSupplies(box.Key).ToArray();
                if(added.Length>0 && !data.ContainsKey(TestPending+box.Key))
                    data[TestPending+box.Key]=string.Join(",",added);
            }
            data[DoughRestock]="1";
        }
        if(!data.ContainsKey(PowderRestock))
        {
            var key=TestPending+"flour";
            var more=string.Join(",",TestPowders);
            data[key]=data.TryGetValue(key,out var old) && !string.IsNullOrEmpty(old)?old+","+more:more;
            data[PowderRestock]="1";
        }
        if(!data.ContainsKey(WineRestock))
        {
            var key=TestPending+"water";
            var more=string.Join(",",WineKit);
            data[key]=data.TryGetValue(key,out var old)&&!string.IsNullOrEmpty(old)?old+","+more:more;
            data[WineRestock]="1";
        }
        if(!data.ContainsKey(ColdRestock))
        {
            var key=TestPending+"machines";
            var more=string.Join(",",ColdKit);
            data[key]=data.TryGetValue(key,out var old)&&!string.IsNullOrEmpty(old)?old+","+more:more;
            data[ColdRestock]="1";
        }
        if(!data.ContainsKey(GrillRestock))
        {
            var key=TestPending+"machines";
            var more=string.Join(",",GrillKit);
            data[key]=data.TryGetValue(key,out var old)&&!string.IsNullOrEmpty(old)?old+","+more:more;
            data[GrillRestock]="1";
        }
        if(!data.ContainsKey(BakeRestock))
        {
            var key=TestPending+"machines";
            var more=string.Join(",",BakeKit);
            data[key]=data.TryGetValue(key,out var old)&&!string.IsNullOrEmpty(old)?old+","+more:more;
            data[BakeRestock]="1";
        }
        if(!data.ContainsKey(ManualsRestock))
        {
            var key=TestPending+"papers";
            var more=string.Join(",",ExtraManuals);
            data[key]=data.TryGetValue(key,out var old) && !string.IsNullOrEmpty(old)?old+","+more:more;
            data[ManualsRestock]="1";
        }
        foreach (var box in Boxes)
        {
            string key = TestPending + box.Key;
            if (!data.TryGetValue(key, out var raw) || string.IsNullOrEmpty(raw)) continue;
            var pending = raw.Split(',').ToList();
            // Keep first-run boxes in their original area. With an existing full test
            // inventory use the player's side of the counter, never the client's side.
            var spare = box.Key is "bakery" or "flour" or "machines" or "drinks" ? EmporiumEntry.Instance?.backInvinvElement : null;
            var crates = inventory.childItems.AsEnumerable();
            if(spare!=null)crates=crates.Concat(spare.childItems);
            var grids = crates.Where(i => i.identifier == TestBox + box.Key)
                .Select(i => i.contentWindow?.childElement).OfType<GameGridInventory>().ToList();
            foreach (string id in pending.ToArray())
            {
                try
                {
                    var item = TestSupply(id);
                    if (item == null) { Debug.LogWarning("[COOKING_TEST] Missing " + id); continue; }
                    if (!grids.Any(grid => GraphUtils.TryAcceptAll(grid,item,-1) == 0))
                    {
                        var crate = TestSupply(TestBox + box.Key);
                        if (crate?.contentWindow?.childElement is not GameGridInventory extra ||
                            GraphUtils.TryAcceptAll(extra,item,-1) != 0 ||
                            (!RoomMove(crate, inventory) && (spare==null || !RoomMove(crate,spare))))
                        {
                            // Discard unplaced transient objects only. The saved grant remains outstanding.
                            if (item.parentInventory == null) item.Destroy();
                            crate?.Destroy();
                            Debug.LogWarning("[COOKING_TEST] Pending " + box.Title + " " + id);
                            break;
                        }
                        grids.Add(extra);
                    }
                    pending.Remove(id);
                    if (pending.Count == 0) data.Remove(key);
                    else data[key] = string.Join(",",pending);
                }
                catch (Exception ex) { Debug.LogWarning("[COOKING_TEST] Pending " + id + " " + ex.Message); }
            }
            Debug.Log($"[COOKING_TEST] {box.Title} boxes={grids.Count} pending={pending.Count}");
        }
    }
}
#endif
