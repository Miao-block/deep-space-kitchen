using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string LidId = "cooking_lid";
    internal const string LadleId = "cooking_ladle";
    internal const string BowlId = "cooking_bowl";
#if COOKING_WALL && !COOKING_DISABLE_STARTER
    private const string StarterLadleHint="按住 Shift 松开汤勺，可把隔夜高汤留作下一锅的底汤。";
#else
    private const string StarterLadleHint="";
#endif
    // Ingredient slots start at +1, seasoning slots at -1.
    private const int LidSlot = 0;

    private static void RegisterUtensils(ModItemDirectory directory)
    {
        directory.Add(SteamerId, MakeSteamer);
        directory.Add(LidId, () => MakeTool(LidId,"伸缩锅盖","先把锅放上灶，再把盖拖到锅上。四种锅都能用。").SetValue(14).SetStack(1));
        directory.Add(LadleId, () => MakeTool(LadleId,"汤勺","空搪瓷碗可放在台面、背包或烟机挂架上。\n揭盖后把汤勺拖到锅上，每次最多舀 400 mL。"+StarterLadleHint).SetValue(11).SetStack(1));
        directory.Add(BowlId, () => MakeBowl());
    }

    private static GameItem MakeBowl(int probeId=0)
    {
            var bowl = MakeTool(BowlId,"搪瓷碗",EmptyBowlHint).SetValue(0).SetStack(1);
            // WaterFeature binds the owner ID during initialization, before the factory returns.
            if (probeId<0) bowl.uniqueId=probeId;
            WaterHelper.InitLiquidContainerItem(bowl,UtensilRules.BowlMilliliters,4,false,false,false,false,0);
            bowl.SetGameItemType(TypeHelper.TOOL);
            bowl.getItemSpriteModifierForItemFunc = null;
            BindWasteBowl(bowl);
            BindBatterBowl(bowl);
#if COOKING_WALL
            if(probeId>=0)AttachDoughStation(bowl);
            BindSoupBowl(bowl);
#endif
            bowl.onLoaded += loaded => { loaded.SetGameItemType(TypeHelper.TOOL); RefreshBowl(loaded); };
#if !COOKING_WALL
            bowl.onOneSecondItemFunc += (item,_,_) => RefreshBowl(item);
#endif
            RefreshBowl(bowl);
            return bowl;
    }

    private const string EmptyBowlHint = "空碗，能装 400 mL 汤。整份菜请用空盘。\n把汤勺拖到锅上舀汤，或把锅拖到碗上倒汤。\n废料桶也能往空碗里倒一份。";
    private const string FilledBowlHint = "碗里有液体。把碗拖到锅上，倒回锅里。\n汤勺只往空碗里舀。";

#if COOKING_WALL
    // A prepared soup already prices the liquid. Exclude only its native water
    // modifier while quoting, leaving the scanner's live feature and conditions intact.
    [HarmonyLib.HarmonyPatch(typeof(GameItem), "AccumulateFeatureStages")]
    private static class SoupWaterPrice
    {
        private static void Postfix(GameItem __instance, ref long __0)
        {
            if (__instance.identifier != BowlId || !__instance.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) ||
                __instance.FindItemFeatureByCategory("CATEGORY_WATER_PURITY") is not { isDisabled: false } purity ||
                purity.GetValueStage() != ItemFeature.ValueStage.Innate) return;
            int percent = purity.GetCurrentValueMod();
            if (percent != 0 && IsSoupForPricing(__instance)) __0 -= percent;
        }
    }
#endif

    private static void RefreshBowl(GameItem item)
    {
        if (item.identifier != BowlId) return;
#if COOKING_WALL
        if (SoldBowl(item)) return;
#endif
        bool powder = item.IsTag(WasteSample);
        bool filled = powder || WaterHelper.GetCurrentCapacityUL(item) > 0;
        var hint = powder
            ? $"废料一份。取样后桶里还剩 {item.ReadTagInt(WasteSample)} 份。\n拖食盐或钾盐到碗上，留一格放成品。\n把碗拖回未满的废料桶可退回一份。"
            : filled ? FilledBowlHint : EmptyBowlHint;
#if COOKING_WALL
        bool hasSoup = TryReadSoup(item, out var soup);
        var starter=StarterState(item);
        var cloth=MountedCloth(item);
        var portion=BowlPiece(item);
        string label = portion!=null?"暂放 · "+portion.name:starter!=null?StarterBroth.Name(starter.Tags):hasSoup ? soup.Label : "搪瓷碗";
        // Vanilla adds the shell at checkout. Old bowls without a shell price
        // keep their original value until they have a native container tag.
        long price = hasSoup ? soup.Portion.Value :
            filled && !powder && starter == null ? WaterFeatureHelper.GetWaterPrice(item) : 0;
        if (!item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) ||
            item.ReadTagInt(WaterHelper.LIQUID_CONTAINER_BASE_PRICE_TAG) <= 0) price += BowlPrice;
        if(cloth!=null)label=filled?"已滤 · "+label:"挂布 · 搪瓷碗";
        if (item.name != label) item.SetName(label);
        if (item.unitValue != price) item.SetValue(price);
        if (hasSoup)
        {
            hint = soup.Label + (soup.IsJelly ? "。原碗交给客人，回锅就化成汤。" : "。可直接端到柜台，也可倒回锅里。");
            if (soup.DustUnits > 0) hint += "\n" + soup.Warning;
        }
        else if(starter!=null)hint=StarterHint(starter);
        else if(portion!=null)
        {
            filled=true;
            hint="碗中暂放"+portion.name+"。拖碗到锅里回锅，或打开取用格取回原件。";
        }
        else if(DoughInBowl(item))
        {
            filled=true;
            hint="白案使用中。打开搪瓷碗继续和面，或先取出面坯再舀汤。";
        }
        else if(!powder) hint+="\n打开碗可和面，碗内液体按每次用量加入。";
        if(cloth!=null)
            hint="碗口挂着韧棉，耐久 "+DurabilityHelper.GetRealDurability(cloth)+"。打开取用格卸布、取渣。"+(filled?"\n"+hint:"");
        else if(!filled)hint+="\n也可拖到锅窗的一行，暂放这份食材。";
#endif
        if (item.shortDescription != hint) item.shortDescription = hint;
        string key = filled ? "cooking_bowl_full" : BowlId;
#if COOKING_WALL
        if (hasSoup)
        {
            string kind = soup.DustUnits > 0 ? "dust" : soup.OreWaterUl > 0 ? "iron" : "clear";
            string depth = soup.VolumeUl < 200000 ? "shallow" : "deep";
            string bowl = $"cooking_bowl_soup_{kind}_{depth}";
            if (ModLoader.Mods.Find(m => m.Manifest.ID == ModEntry.Id)?.Sprites.TryGetValue(bowl, out var sprite) == true && sprite != null)
                key = bowl;
            const string jelly = "cooking_bowl_fish_jelly";
            if (soup.IsJelly && ModLoader.Mods.Find(m => m.Manifest.ID == ModEntry.Id)?.Sprites.TryGetValue(jelly, out var gel) == true &&
                gel != null && gel.rect.width == 32 && gel.rect.height == 16) key = jelly;
        }
        if(portion!=null)key=portion.identifier is "cooking_dry_noodle" or DoughPieceKey or "cup_noodle" ?
            "cooking_bowl_noodles":"cooking_bowl_portion";
        else if(cloth!=null)key=filled?"cooking_bowl_filtered":"cooking_bowl_filter";
        BottleSprite(item,key);
#else
        if (!item.useSpriteFromMod || item.spritePath != key)
        {
            item.SetSprite(ModEntry.Id,key);
            item.useSpriteFromMod = true;
        }
#endif
    }

    private static bool AttachedToStove(GameItem wok) =>
        wok.parentInventory?.GetParentItem() is { } stove && stoves.TryGetValue(stove,out var slot) &&
        ReferenceEquals(slot.childItem,wok);

#if COOKING_WALL
    internal static void RefreshPanCover(GameItem wok,Pan pan)
    {
        if (wok.identifier is not (WokId or FryingPanId or StewPotId or BoilingPotId)) return;
        string key = LegacyFootprint(wok.identifier,wok.shape.width,wok.shape.height)
            ? "cooking_legacy_" + wok.identifier.Substring("cooking_".Length) : wok.identifier;
        key += PanVisual.Suffix(pan, woks.TryGetValue(wok, out var binding) ? binding.Servings : null);
        BottleSprite(wok, key);
    }
#endif

    private static bool TryFitLid(GameItem wok,GameItem lid)
    {
        if (lid.identifier!=LidId || lid.unitCount!=1 || !TryGetPanForAction(wok,out var pan) ||
            !UtensilRules.CanFitLid(pan,wok.identifier==SteamerId || FindInstalledStove(wok)!=null) ||
            !woks.TryGetValue(wok,out var binding) || !MoveIntoPan(lid,binding.Storage,LidSlot)) return false;
        pan.IsCovered=true;
        binding.ExpectedParts=CaptureNativeParts(binding);
        Save(wok,pan);
        return true;
    }

    internal static bool CanTakeLid(GameItem wok) =>
        GeneralHelper.IsItemEffectivelyOwned(wok) && TryGetPan(wok,out var pan) && pan.IsCovered;

    internal static bool TryTakeLid(GameItem wok)
    {
        if (Basket(wok) is { } basket && CanTakeLid(basket)) return TryTakeLid(basket);
        if (!CanTakeLid(wok) || !woks.TryGetValue(wok,out var binding) || !CheckNativeParts(wok,binding)) return false;
        var lid=binding.Storage.childItems.FirstOrDefault(item=>item.identifier is LidId or SteamerId);
        // Before physical lids the boolean was the only saved state. Do not mint a free item.
        if (lid!=null)
        {
            if (!AccessibleUtensilGrids(wok).Any(grid=>MoveItem(lid,grid))) return false;
            lid.ModifyTag(PartTag,t=>t.Disable(),false);
            lid.ModifyTag(PartIdentityTag,t=>t.Disable(),false);
        }
        binding.Pan.IsCovered=false;
#if COOKING_WALL
        RefreshPanCover(wok,binding.Pan);
#endif
        binding.ExpectedParts=CaptureNativeParts(binding);
        Save(wok,binding.Pan);
        return true;
    }

    private static IEnumerable<GameGridInventory> AccessibleUtensilGrids(GameItem wok, bool forBowl=false)
    {
#if COOKING_WALL && COOKING_PLAYTEST
        // The isolated probe must never fall through to the player's bowls or worktop.
        if (ProbeGridFor(wok) is { } isolated) { yield return isolated; yield break; }
#endif
        var shop=EmporiumEntry.Instance;
        if (shop==null) yield break;
#if COOKING_WALL
        if (WallPreview.ReceivingInKitchen)
        {
            foreach(var grid in WallPreview.UtensilGrids()) yield return grid;
        }
        else
#endif
        if (shop.backInvinvElement!=null) yield return shop.backInvinvElement;
        if (shop.invElement!=null) yield return shop.invElement;
#if COOKING_WALL
        // Only the ladle may take a bowl from the rail. Lids and recovered objects
        // keep their original return grids.
        if (forBowl && WallPreview.LadleRail is { } rail) yield return rail;
#endif
    }

    private static bool EmptyBowl(GameItem item) =>
#if COOKING_WALL
        !DoughInBowl(item) &&
#endif
        item.identifier==BowlId && !item.IsTag(WasteSample) && item.unitCount==1 && GeneralHelper.IsItemEffectivelyOwned(item) &&
        item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && WaterHelper.GetCurrentCapacityUL(item)==0 &&
        WaterHelper.GetFreeCapacity(item)>0;

    internal static string StirResult(Pan pan,bool reverse)
    {
        string action=pan.IngredientCount==0?"已搅动":reverse?"反翻":"正翻";
        return pan.LiquidMicroliters>0?action+" · "+pan.SpoonCoating:action;
    }

    private static GameItem? FindBowl(GameItem wok)=>EligibleBowls(wok).FirstOrDefault();

    private static IEnumerable<GameItem> EligibleBowls(GameItem wok)
    {
        foreach (var grid in AccessibleUtensilGrids(wok, forBowl:true))
        {
            if (grid.IsRemoveLocked()) continue;
            var items=grid.childItems;
            foreach (var bowl in items)
                if (bowl.identifier==BowlId && ReferenceEquals(bowl.parentInventory,grid) &&
                    !ItemPinHelper.IsPinned(bowl) && EmptyBowl(bowl) && bowl.MayRemove() && bowl.MaxNumRemove()>0)
                    yield return bowl;
        }
    }

    private static bool CanUseLadle(GameItem wok,GameItem ladle,out GameItem? target)
    {
        target=null;
        if (ladle.identifier!=LadleId || ladle.unitCount!=1 || !GeneralHelper.IsItemEffectivelyOwned(ladle) ||
            !TryGetPan(wok,out var pan) || pan.IsCovered || pan.LiquidMicroliters<=0) return false;
#if COOKING_WALL
        target=SelectedBowl(wok,ladle);
#else
        target=FindBowl(wok);
#endif
        return target!=null;
    }

    private static bool TryUseLadle(GameItem wok,GameItem ladle,GameItem bowl) =>
#if COOKING_WALL
        TransferLiquidToVessel(wok,bowl,LiquidTool.Ladle,ladle,false,StarterGesture(),ScoopLimit(wok,ladle,bowl));
#else
        TransferToVessel(wok,bowl,LiquidTool.Ladle,ladle);
#endif
}

#if COOKING_WALL
internal static partial class WallPreview
{
    internal static GameGridInventory? LadleRail =>
        ReceivingInKitchen && wall.Has(Fixture.Hood) ? hoodRail?.Grid : null;

    internal static IEnumerable<GameGridInventory> UtensilGrids()
    {
        yield return bench!.Grid;
        yield return pass!.Grid;
        if (wall.Has(Fixture.Shelf)) yield return rack!.Grid;
    }
}
#endif
