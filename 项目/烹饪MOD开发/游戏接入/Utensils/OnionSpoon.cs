#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string OnionSpoonTag=ModEntry.Id+".onion_spoon.v1";

    internal static bool OnionRow(GameItem wok,int slot,GameItem item)=>
        slot>0 && OnionScope(wok,(IngredientSlot)(slot-1),item,out _);

    private static bool OnionScope(GameItem wok,IngredientSlot slot,GameItem expected,out Pan pan)
    {
        pan=null!;
        return TryGetPan(wok,out pan) && Basket(wok)==null &&
            ReferenceEquals(FindTransferableIngredient(wok,slot),expected) && pan.CanTakeWithSplash(slot);
    }

    // Keep the oil in the exact same saved portion as the onion. The bowl is a
    // temporary holder. Neither draining it nor taking out the child creates oil.
    private static bool ScoopOnion(GameItem wok,WokBinding binding,Pan staged,IngredientSlot slot,
        GameItem original,GameItem ladle,out string message)
    {
        message="碎葱和油仍留锅中";
        var bowl=SelectedBowl(wok,ladle);
        if(bowl==null || !EmptyBowl(bowl) || MountedCloth(bowl)!=null ||
            !doughStations.TryGetValue(bowl,out var station))
        {message="需要一只空碗，不挂滤布";return false;}
        long amount=Math.Min(ScoopLimit(wok,ladle,bowl),UtensilRules.BowlMilliliters*1000L);
        if(amount<=0 || !OnionScope(wok,slot,original,out _) ||
            !staged.TryTakeWithSplash(slot,amount,out var oil,out var onions) || oil==null || onions==null ||
            !onions.TryReceiveLiquid(oil))return false;
        var piece=onions.Ingredients.Single();
        var rest=staged.Ingredients.SingleOrDefault(p=>p.Slot==slot);
        var fresh=ModHelper.SpawnItem(PulpId);
        if(fresh==null)return false;
        bool done=false;
        var old=binding.Pan;
        var parts=binding.ExpectedParts;
        try
        {
            ModHelper.SetItemOwnerShip(fresh,true);
            fresh.SetName($"碎葱 {piece.SolidAmount:0.###} 份 · 油 {oil.OilMicroliters/1000m:0.###} mL");
            fresh.ModifyTag(OnionSpoonTag,t=>t.Enable(),false);
            fresh.ModifyTag(MadeDayTag,t=>t.Enable().SetInt(FoodOriginDay(original)),false);
            fresh.ModifyTag(RecoveredTag,t=>t.Enable().SetString(JsonConvert.SerializeObject(onions.CaptureState())),false);
            RefreshPulpSprite(fresh);
            SetPortionValue(fresh,piece);
            done=WithRetiredSpices(binding,staged,()=>
            {
                if(!ReferenceEquals(SelectedBowl(wok,ladle),bowl) || !station.StoreFromPan(fresh))return false;
                if(rest==null)
                {
                    bool locked=binding.Storage.overrideLockRemove;
                    binding.Storage.overrideLockRemove=false;
                    try{if(!binding.Storage.Expel(original))return false;}
                    finally{binding.Storage.overrideLockRemove=locked;}
                }
                binding.Pan=staged;
                binding.ExpectedParts=CaptureNativeParts(binding);
                Save(wok,staged);
                return true;
            });
            if(!done)return false;
            if(rest==null)original.Destroy();
            else SetPortionValue(original,rest);
            message=fresh.name;
            return true;
        }
        finally
        {
            if(!done)
            {
                fresh.parentInventory?.Expel(fresh);
                fresh.Destroy();
                if(original.parentInventory==null)RestoreNativeParts(binding,new(){original});
                if(binding.Pan!=old)
                {
                    binding.Pan=old;binding.ExpectedParts=parts;
                    Save(wok,old);
                }
            }
        }
    }

    private static void SetPortionValue(GameItem item,IngredientPortion part)
    {
        item.SetValue((long)part.Cost);
        item.unitBaseValue=(long)part.Cost;
        item.ModifyTag(FoodItemHelper.CALORIE_VALUE_TAG,t=>t.Enable().SetInt(part.Calories),false);
    }
}
#endif
