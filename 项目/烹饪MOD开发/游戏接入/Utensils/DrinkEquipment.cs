#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string JuicerId = "cooking_juicer", MixerId = "cooking_drink_mixer",
        PulpId = "cooking_pulp", DrinkCupId = "cooking_drink_cup",
        DrinkBottleId = "cooking_drink_bottle", DrinkChipId = "cooking_drink_chip";
    internal const int CupMl = 250, BottleMl = 500, CupPrice = 2, BottlePrice = 4;
    private const int JuicerPrice = 125, MixerPrice = 165, CupChipPrice = 45, PrintedCups = 3;

    private static void RegisterDrinkEquipment(ModItemDirectory directory)
    {
        directory.Add(DrinkRackId, MakeDrinkRack);
        directory.Add(CupRackId,()=>MakeEmptyRack(true));
        directory.Add(BottleRackId,()=>MakeEmptyRack(false));
        directory.Add(TemperId,MakeTemperStation);
        directory.Add(JuicerId, () => DrinkMachine(true));
        directory.Add(MixerId, () => DrinkMachine(false));
        directory.Add(ColdTrayId,MakeColdTray);
        directory.Add(GrillId,MakeGrill);
        directory.Add(SkewerId,()=>GrillTool(false));
        directory.Add(BrushId,()=>GrillTool(true));
        directory.Add(MincerId, MakeMincer);
        directory.Add(TrashModuleId, MakeTrashModule);
        directory.Add(DrinkCupId, () => DrinkContainer(true));
        directory.Add(DrinkBottleId, () => DrinkContainer(false));
        directory.Add(EarthColaId,MakeEarthCola);
        directory.Add(DrinkChipId, () =>
        {
            var chip = MakeTool(DrinkChipId, $"3D打印芯片（×{PrintedCups} 饮料杯）",
                $"放入打印机芯片槽，消耗 1 份打印材料，印出 {PrintedCups} 只 {CupMl} mL 饮料杯。").SetValue(CupChipPrice);
            chip.EnableTag("PRINTER_CHIP_TAG");
            MachineProgressHelper.SetSingleAdditionalRequiredItem(chip, "printer_plastic", 1);
            MachineProgressHelper.InitProgressSourceItem(chip, 16, DrinkCupId, useDefaultTooltip: true, PrintedCups);
            AudioHelper.InitSmallModule(chip);
            return chip;
        });
        directory.Add(PulpId, () =>
        {
            var item=MakeFood(PulpId,"压榨残渣","压榨后剩下的固体。",PulpId).SetStack(1);
            item.onLoaded+=RefreshPulpSprite;
            return item;
        });
    }

    internal static DrinkInput? ReadDrinkSolid(GameItem item)
    {
        if(!item.IsTag(PulpTag))return null;
        try
        {
            var saved=JsonConvert.DeserializeObject<DrinkInput>(item.ReadTagString(PulpTag));
            if(saved==null || saved.Amount<=0 || saved.Tags==null || saved.Material==null)return null;
            return saved;
        }
        catch(JsonException){return null;}
    }

    static partial void LookAtBoardFood(GameItem item,ref string key);

    private static void RefreshPulpSprite(GameItem item)
    {
        string key=PulpAppearance.Sprite(ReadDrinkSolid(item));
        LookAtBoardFood(item,ref key);
        if (key!=PulpId && !(ModLoader.Mods?.Find(m=>m.Manifest.ID==ModEntry.Id)?.Sprites.TryGetValue(key,out var icon)==true && icon!=null))
            key=PulpId;
        BottleSprite(item,key);
    }

    internal static GameItem MakeDrinkResidue(DrinkInput input)
    {
        var pulp=ModHelper.SpawnItem(PulpId) ?? throw new InvalidOperationException("无法生成残渣");
        ModHelper.SetItemOwnerShip(pulp,true);
        // Old saves labelled every pressed input 果渣. New batches classify before
        // shedding the original item identifier, which also works with translated names.
        string label=input.Kind=="residue" && input.Name=="果渣" ? input.ResidueName() : input.Name;
        if (input.Kind=="seasoning") label=$"{label}（未溶 {input.Amount:0.#####} 份）";
        pulp.SetName(label).SetStack(1);
        pulp.SetValue((long)input.Cost);
        pulp.unitBaseValue=(long)input.Cost;
        FoodItemHelper.SetCalories(pulp,input.Calories);
        pulp.ModifyTag(PulpTag,t=>t.Enable().SetString(JsonConvert.SerializeObject(input)),false);
        RefreshPulpSprite(pulp);
        pulp.shortDescription=string.Empty; // Dynamic hover is rendered by IntermediateSummary.
        return pulp;
    }

    private static GameItem DrinkMachine(bool juicer)
    {
        var item = juicer
            ? MakeTool(JuicerId, "榨汁机", "装好电池。果蔬榨汁，奶块、藻片和粉虫可干磨。1 颗咖啡豆出 4 份咖啡粉。绞馅和碎杂物请用绞馅机。").SetValue(JuicerPrice)
            : MakeTool(MixerId, "调饮机", "装入电池。放入茶叶、乳粉、珍珠、酸奶、果料或咖啡粉调制热饮/冷饮/奶茶/果茶。取液后用真空辐照包装机封口。").SetValue(MixerPrice);
        item.SetStack(1);
        AttachDrinkMachine(item, juicer);
        return item;
    }

    private static GameItem DrinkContainer(bool cup)
    {
        int volume = cup ? CupMl : BottleMl, price = cup ? CupPrice : BottlePrice;
        var item = MakeTool(cup ? DrinkCupId : DrinkBottleId, cup ? "饮料杯" : "饮料瓶",
            $"容量 {volume} mL。退休咖啡师每周三带来杯托、器材与耗材。").SetValue(price).SetStack(1);
        WaterHelper.InitLiquidContainerItem(item, volume, price, false, false, false, false, 0);
        var may=item.mayThisTargetItemFunc;
        var can=item.canThisTargetItemFunc;
        item.mayThisTargetItemFunc=(i,target)=>target?.identifier is CupRackId or BottleRackId
            ? CanPackVessel(i,target) : !IsDrinkBottle(i) && may?.InvokeAllReduce(i,target,InvokeFuncExtensions.BoolReduceOR)==true;
        item.canThisTargetItemFunc=(i,target)=>target?.identifier is CupRackId or BottleRackId
            ? CanPackVessel(i,target) : !IsDrinkBottle(i) && can?.InvokeAllReduce(i,target,InvokeFuncExtensions.BoolReduceOR)==true;
        item.getItemSpriteModifierForItemFunc = null;
        item.onLoaded += RefreshDrinkContainer;
        if(cup)
        {
            BindCupToppings(item);
            BindCupRim(item);
        }
        return item;
    }

    private static void RefreshDrinkContainer(GameItem vessel) =>
        RefreshDrinkLook(vessel, IsDrinkBottle(vessel) ||
            (vessel.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && WaterHelper.GetCurrentCapacityUL(vessel) > 0));

    private static void RestoreDrinkAppearance(GameItem vessel)
    {
        RepairBottleBase(vessel);
        // Older opened drinks retained a disabled kitchen date and a second
        // shell price. Never reprice ordinary bottles or their remaining liquid.
        if (!IsDrinkBottle(vessel) && PackagingVessel(vessel) && vessel.unitValue>0 &&
            !vessel.IsTag(MadeDayTag) && vessel.state.dict.ContainsKey(MadeDayTag) &&
            WaterHelper.GetCurrentCapacityUL(vessel)==0 && vessel.unitValue==WaterHelper.GetContainerPrice(vessel))
            vessel.SetValue(0);
        if (ReadSeal(vessel) is not { } seal || ReadDrinkBottle(vessel) is not { } drink) return;
        bool updated = false;
        if (seal.EmptyDescription == null)
        {
            // Upgrade older seals before replacing the empty vessel's persisted description.
            seal.EmptyDescription=vessel.shortDescription ?? "";
            updated = true;
        }
        if (seal.EmptyValue == 0)
        {
            long emptyPrice = ContainerEmptyValue(vessel);
            if (emptyPrice > 0)
            {
                seal.EmptyValue = emptyPrice;
                updated = true;
            }
        }
        if (updated)
        {
            WriteDrinkSeal(vessel,seal);
            return;
        }
        vessel.DisableTag(WaterHelper.LIQUID_CONTAINER_TAG,false);
        SyncDrinkProduct(vessel,seal,drink);
    }

    private const string BottleAtlas="Items/water_container3";
    private static string? BottleBase(GameItem vessel) => vessel.identifier switch {
        "mini_bottle"=>"mini", "small_bottled_water"=>"small",
        "bottled_water"=>"normal", "large_bottled_water"=>"large", _=>null };

    private static void RepairBottleBase(GameItem vessel)
    {
        // Pre-0.4.47 seals could save "normal100" as the base, even after being emptied.
        if (BottleBase(vessel) is not { } key || vessel.spriteAtlasPath!=BottleAtlas ||
            vessel.spritePath is not { } path || !path.StartsWith(key,StringComparison.Ordinal) ||
            !int.TryParse(path.Substring(key.Length),out _)) return;
        vessel.SetSprite(BottleAtlas,key);
    }

    private static void BindNativeDrinkSprite(GameItem vessel)
    {
        if (BottleBase(vessel)==null) return;
        var native=vessel.getItemSpriteModifierForItemFunc;
        vessel.getItemSpriteModifierForItemFunc=item=>
        {
            RepairBottleBase(item);
            if (!IsDrinkBottle(item) || BottleBase(item) is not { } key) return native?.Invoke(item);
            var state=ReadSeal(item)?.Serving;
            if (state==null) return null;
            long volume=state.WaterMicroliters+state.OilMicroliters;
            long capacity=Math.Max(1,item.ReadTagInt("LIQUID_CONTAINER_CAPACITY"));
            string level=SpriteHelper.MapCapacity((int)Math.Clamp(volume*100L/capacity,1L,100L));
            // Match the native bottle's two independent overlay layers. No dummy water in a seal.
            return new List<ItemSpriteModifier> {
                new(RenderHandler.LoadFromAtlas(BottleAtlas,key+"_blue_"+level),default,0,false,0,false,UnityEngine.Color.white),
                new(RenderHandler.LoadFromAtlas(BottleAtlas,key+"_hl_"+level),default,0,false,0,false,default)
            };
        };
    }

    internal static string DrinkArt(string id,long volume,bool capped,IReadOnlyDictionary<string,decimal>? weights)
        =>SelectDrinkArt(id,volume,capped,weights,true);

    private static string SelectDrinkArt(string id,long volume,bool capped,IReadOnlyDictionary<string,decimal>? weights,bool showFoam)
    {
        if(volume<=0)return id;
        long capacity=(id==DrinkCupId?CupMl:BottleMl)*1000L;
        int band=(int)((Math.Min(volume,capacity)*4+capacity-1)/capacity);
        if(showFoam && id==DrinkCupId && weights!=null && CupLayer.Volume(weights)>0)
            return id+"_foam"+band+(capped?"1":"0");
        bool Has(string k)=>weights!=null && weights.GetValueOrDefault(k)>0;
        int tone=Has("乳制品")||Has("乳粉")?3:Has("咖啡豆")||Has("茶")||Has("红茶")||Has("绿茶")?1:
            Has("浆果")||Has("水果")||Has("苹果")||Has("营养果")?2:0;
        return id+"_v"+tone+band+(capped?"1":"0");
    }

    internal static void RefreshDrinkLook(GameItem vessel, bool filled)
    {
        if(filled && TryVerifyGrainSpirit(vessel,out _,out _) &&
            ModLoader.Mods?.Find(m=>m.Manifest.ID==ModEntry.Id)?.Sprites?.TryGetValue("cooking_grain_spirit_seal",out var grainIcon)==true && grainIcon!=null)
        {BottleSprite(vessel,"cooking_grain_spirit_seal");return;}
        if (vessel.identifier == EarthColaId) { RefreshEarthCola(vessel); return; }
        if (vessel.identifier is DrinkCupId or DrinkBottleId)
        {
            var seal=filled?ReadSeal(vessel)?.Serving:null;
            long volume=!filled?0:seal!=null?seal.WaterMicroliters+seal.OilMicroliters:
                WaterHelper.GetCurrentCapacityUL(vessel);
            IReadOnlyDictionary<string,decimal>? weights=seal?.Material?.DrinkWeights;
            if(seal==null && volume>0 && !string.IsNullOrEmpty(vessel.ReadTagString(VesselStateTag)))
                weights=ReadVessel(vessel,new NativeVesselSnapshot(vessel))?.Material.DrinkWeights;
            var art=DrinkArt(vessel.identifier,volume,seal!=null,weights);
            if(weights!=null && CupLayer.Volume(weights)>0 && !(ModLoader.Mods?.Find(m=>m.Manifest.ID==ModEntry.Id)?.Sprites?.TryGetValue(art,out var sprite)==true && sprite!=null))
                art=SelectDrinkArt(vessel.identifier,volume,seal!=null,weights,false);
            BottleSprite(vessel,art);
            return;
        }
        if (BottleBase(vessel)==null) return;
        RepairBottleBase(vessel);
        if (!filled || !IsDrinkBottle(vessel))
        {
            SpriteHelper.UpdateWaterContainerSprite(vessel);
            return;
        }
        if (vessel is GameItemElement view && !view.IsDestroyed() && view.background!=null && view.fakeBackground!=null)
        {
            view.ValidatePartialSprite();
            view.HandleInnateModSprite();
        }
    }
}
#endif
