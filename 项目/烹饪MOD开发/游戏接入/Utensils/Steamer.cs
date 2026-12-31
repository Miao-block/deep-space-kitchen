using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string SteamerId="cooking_steamer";

    private static GameItem MakeSteamer()
    {
        var basket=MakePan(SteamerId,"蒸笼",PanKind.StewPot,32);
        basket.shortDescription="六个食材位。架在加水的炖锅或煮锅上，烧开后蒸。\n点盖钮揭盖，沿下锅边缘添水。点侧把手取笼。";
        return basket;
    }

    internal static GameItem? Basket(GameItem? pot)
    {
        if (pot?.identifier is not (StewPotId or BoilingPotId) ||
            !woks.TryGetValue(pot,out var binding) || !binding.Pan.IsCovered) return null;
        return binding.Storage.childItems.Find(child=>child.identifier==SteamerId);
    }

    private static bool InStack(GameItem basket) => basket.identifier==SteamerId &&
        ReferenceEquals(Basket(basket.parentInventory?.GetParentItem()),basket);

    private static bool PourToBase(GameItem item)=>!IsWok(item) &&
        item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && WaterHelper.GetCurrentCapacityUL(item)>0;

    // An uncovered basket may stay in place while topping up the lower pot.
    // Water sold on station includes traces. A juice, broth, oil, or solvent
    // does not gain access to a covered pot by being poured from a bottle.
    private static string SteamWater(GameItem pot,Pan lower,GameItem basket,GameItem item,bool commit)
    {
        if(!woks.TryGetValue(basket,out var top)||top.Unreadable)return "蒸笼记录不可读";
        if(top.Pan.IsCovered)return "先揭笼盖，再沿下锅边添水";
        if(top.Servings.Count>0)return "先取完笼中余份";
        if(lower.LiquidMicroliters>=lower.LiquidCapacityMicroliters)return "下锅水已满";
        if(item.unitCount!=1||item.parentInventory==null||item.parentInventory.IsRemoveLocked()||
            ItemPinHelper.IsPinned(item)||!item.MayRemove()||item.MaxNumRemove()<1||
            !GeneralHelper.IsItemEffectivelyOwned(item)||!GeneralHelper.IsItemEffectivelyOwned(basket)||
            ItemPinHelper.IsPinned(pot)||ItemPinHelper.IsPinned(basket))return "容器或锅具不可用";
#if COOKING_WALL
        if(!WallPreview.AtLowerRim(pot))return "对准下锅边缘添水";
#endif
        const string onlyWater="沿锅边只能添水";
        if(item.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_WATER))<=0)return onlyWater;
        var parts=WaterHelper.GetLiquidParts(item);
        for(int i=0;i<parts.Length;i++)
            if(parts[i]>0 && (!NativeLiquidProfiles.All.TryGetValue(Liquid.Liquids[i].identifier,out var part) ||
                part.Category is not ("水" or "杂质")))return onlyWater;
        if(!string.IsNullOrEmpty(item.ReadTagString(VesselStateTag)))return onlyWater;
        if(commit && !CheckNativeParts(basket,top))return "请检查蒸笼内物品";
        return "";
    }

    private static bool CanFitBasket(GameItem pot,GameItem basket) =>
        pot.identifier is StewPotId or BoilingPotId && basket.identifier==SteamerId &&
        basket.unitCount==1 && !InStack(basket) &&
        TryGetPanForAction(pot,out var pan) && !pan.IsCovered &&
        // Moving a basket does not add ingredients to it. Its frozen portions
        // remain attached to the basket and are still dispensed one plate at a time.
        TryGetPanForAction(basket,out _,allowServing:true);

    private static bool FitBasket(GameItem pot,GameItem basket)
    {
        if (!CanFitBasket(pot,basket) || !woks.TryGetValue(pot,out var binding) ||
            !MoveIntoPan(basket,binding.Storage,LidSlot)) return false;
        if (basket.contentWindow?.IsVisible()==true) basket.contentWindow.Hide();
        binding.Pan.IsCovered=true;
        binding.ExpectedParts=CaptureNativeParts(binding);
        Save(pot,binding.Pan);
        return true;
    }

    private static bool BasketInput(GameItem item)
    {
        if (item.identifier is LidId or BoardId) return true;
#if COOKING_WALL
        if (item.identifier==DoughPieceKey) return true;
#endif
        if (IsWok(item) || item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) || IsSeasoning(item) ||
            IsDryFlour(item) || IsBatter(item) || item.identifier is SpatulaId or LadleId or CharcoalId or "cooking_stolen_paste") return false;
        if (IsFinishedFood(item))
            return ReadProcessableMeal(item) is { WaterMicroliters:0, OilMicroliters:0 };
        return IsFood(item) && LooseTrace(item)==null;
    }
}
