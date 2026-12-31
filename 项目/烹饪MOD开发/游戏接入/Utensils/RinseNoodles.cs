#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using System.Runtime.CompilerServices;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Called for every drag frame. Do not inspect arbitrary liquid containers
    // (pipettes, pots, a ladle's selected bowl, etc.) or load their recipes.
    internal static bool RinseCarrier(GameItem item)=>item.identifier is "water_pitcher" or
        "bottled_water_premium" or DrinkBottleId or DrinkCupId || BottleBase(item)!=null;

    // The physical dough item has a single id for strips, wrappers and buns.
    // Read the immutable recipe once per change, irrespective of its display name.
    private sealed class DoughForm
    {
        internal string? Record,Recovered;
        internal bool Noodles,Cooked;
        internal CutLevel Cut;
    }
    private static readonly ConditionalWeakTable<GameItem,DoughForm> bowlForms=new();
    private static bool NoodlePiece(GameItem? item)
    {
        if(item==null)return false;
        if(item.identifier is "cooking_dry_noodle" or "cup_noodle")return true;
        if(item.identifier!=DoughPieceKey || !item.IsTag(DoughRecord))return false;
        var form=bowlForms.GetValue(item,_=>new DoughForm());
        string record=item.ReadTagString(DoughRecord);
        if(!ReferenceEquals(form.Record,record))
        {
            form.Record=record;
            form.Noodles=RawDough(item)?.Name=="面条";
            form.Recovered=null;
        }
        return form.Noodles;
    }

    static partial void RecoveredNoodles(GameItem item,ref bool take)
    {
        if(!item.IsTag(RecoveredTag) || item.unitCount!=1 || !DryHeatFood(item) || !NoodlePiece(item) ||
            !bowlForms.TryGetValue(item,out var form))return;
        string record=item.ReadTagString(RecoveredTag);
        var cut=ReadCut(item);
        if(!ReferenceEquals(form.Recovered,record) || form.Cut!=cut)
        {
            form.Recovered=record;
            form.Cut=cut;
            form.Cooked=RinseFood(item)!=null;
        }
        take=form.Cooked;
    }

    private static bool OwnsRinse(GameItem source,GameItem bowl)=>
        bowl?.identifier==BowlId && source!=null && RinseCarrier(source) &&
        (choice?.Rinse!=null && ReferenceEquals(choice.Held,source) && ReferenceEquals(choice.Target,bowl) ||
         NoodlePiece(BowlPiece(bowl)));

    private static bool RinseReady(GameItem source,GameItem bowl,GameItem food)=>
        KitchenRelease.ActiveGroup==null && !KitchenRelease.Blocked &&
        source.unitCount==1 && bowl.unitCount==1 && food.unitCount==1 &&
        source.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && !source.IsTag(DrinkSeal) &&
        WaterHelper.GetFilterItem(source)==null && WaterHelper.GetFilterItem(bowl)==null &&
        WaterHelper.GetCurrentCapacityUL(bowl)==0 && !bowl.IsTag(WasteSample) &&
        string.IsNullOrEmpty(bowl.ReadTagString(DoughMachineRecord)) &&
        doughStations.TryGetValue(bowl,out var station) && station.CanRinse &&
        KitchenDropTargets.CanTake(source) && KitchenDropTargets.CanTake(bowl) && KitchenDropTargets.CanTake(food) &&
        PourGridContains(source.parentInventory,source) && PourGridContains(bowl.parentInventory,bowl) &&
        ReferenceEquals(food,BowlPiece(bowl)) && NoodlePiece(food);

    private static Pan? RinseFood(GameItem food)
    {
        var portion=new Pan(PanKind.Wok);
        return ReturnIngredient(portion,food)!=0 && portion.CanRinseNoodles() ? portion:null;
    }

    // A gesture reserves identities, not food or liquid. Keep the expensive
    // deserialization out of subsequent drag frames. Commit reloads both records.
    private sealed class RinsePlan
    {
        internal readonly GameItem Food;
        internal readonly string Record,Ledger;
        internal readonly NativeVesselSnapshot Source;
        internal readonly string? Issue;
        internal RinsePlan(GameItem source,GameItem food)
        {
            Food=food;
            Record=food.ReadTagString(RecoveredTag);
            Ledger=source.ReadTagString(VesselStateTag);
            Source=new NativeVesselSnapshot(source);
            if(Source.Volume<=0)Issue="瓶里没有水";
            else if(!PlainBottle(source,Source,out _))Issue="过水请用清水";
            else if(RinseFood(food)==null)Issue="先把面煮熟";
        }

        internal bool Matches(GameItem source,GameItem bowl)
        {
            if(!RinseReady(source,bowl,Food) || Record!=Food.ReadTagString(RecoveredTag) ||
                Ledger!=source.ReadTagString(VesselStateTag) || Source.Parts.Length!=Liquid.Liquids.Count)return false;
            for(int i=0;i<Source.Parts.Length;i++)
                if(Source.Parts[i]!=source.ReadTagInt(Liquid.Liquids[i].currentPart))return false;
            return true;
        }
    }

    private static bool PreviewRinse(GameItem source,GameItem bowl,int scroll)
    {
        if(!OwnsRinse(source,bowl))return false;
        if(choice?.Rinse==null || !ReferenceEquals(choice.Held,source) || !ReferenceEquals(choice.Target,bowl))
        {
            if(BowlPiece(bowl) is not { } food)return false;
            choice=new PourChoice(source,bowl){Rinse=new RinsePlan(source,food)};
        }
        var plan=choice.Rinse;
        if(!choice.Valid() || !plan.Matches(source,bowl))choice.Lost=true;
        string? issue=choice.Lost?"面或水不可用 · 请重新拖入":plan.Issue;
        if(issue!=null)
        {
            WallPreview.ShowPour(source,issue,null);
            return true;
        }
        long volume=plan.Source.Volume,limit=Math.Min(volume,100000L);
        if(scroll!=0)choice.Adjust(scroll,limit);
        long amount=Math.Min(choice.Requested,limit);
        if(choice.LastAmount!=amount)
        {
            choice.LastAmount=amount;
            choice.Hint=$"过水 {amount/1000m:0.###} mL · 沥干\n余 {(volume-amount)/1000m:0.###} mL · 滚轮调量";
        }
        WallPreview.ShowPour(source,choice.Hint,bowl);
        return true;
    }

    private static bool CanRinse(GameItem source,GameItem bowl)
    {
        if(choice?.Rinse is { } plan && ReferenceEquals(choice.Held,source))
            return ReferenceEquals(choice.Target,bowl) && choice.Valid() && plan.Issue==null && plan.Matches(source,bowl);
        if(BowlPiece(bowl) is not { } food || !RinseReady(source,bowl,food))return false;
        var before=new NativeVesselSnapshot(source);
        return before.Volume>0 && PlainBottle(source,before,out _) && RinseFood(food)!=null;
    }

    private sealed partial class NativeVesselSnapshot
    {
        internal void PreserveRinseLabel(GameItem source)
        {
            // Native removal clears STRIP_TESTED_TAG even when the same
            // mixture remains. Restore the test, never the old full price.
            if(advertised is not int purity)return;
            WaterFeatureHelper.SetPresumedPurity(source,purity);
            var feature=WaterFeatureHelper.GetWaterFeature(source);
            feature.isFeatureMatch=matched;
            feature.SetExposed(exposed);
            if(tested)source.EnableTag(WaterHelper.STRIP_TESTED_TAG,false);
        }
    }

    private static void Rinse(GameItem source,GameItem bowl)
    {
        if(!CanRinse(source,bowl) || BowlPiece(bowl) is not { } food || RinseFood(food) is not { } portion)return;
        var before=new NativeVesselSnapshot(source);
        if(!PlainBottle(source,before,out decimal cost))return;
        long requested=100000;
        if(choice?.Rinse!=null && ReferenceEquals(choice.Held,source))
        {
            requested=Math.Min(requested,choice.Requested);
            choice.Lost=true;
        }
        int amount=(int)Math.Min(requested,before.Volume);
        if(!portion.RinseNoodles(amount,before.Temperature))return;
        string original=food.ReadTagString(RecoveredTag);
        string record=JsonConvert.SerializeObject(portion.CaptureState());
        using var scope=new KitchenVesselWrite(source);
        before.RememberWaterLabel(source);
        bool committed=false,wrote=false;
        try
        {
            var parts=WaterHelper.RemoveAndReturn(source,amount);
            if(!before.DebitsMatch(source,parts) || parts.Sum(p=>(long)p.Value)!=amount ||
                WaterHelper.GetCurrentCapacityUL(source)!=before.Volume-amount)return;
            decimal left=cost-OvenCycle.WaterDebit(cost,before.Volume,amount);
            // The remainder is still the same tested water. Keep its feature,
            // temperature and the player's test strip result on partial pours.
            if(before.Volume>amount)before.PreserveRinseLabel(source);
            SaveVessel(source,before.Volume==amount?null:WaterState(WaterHelper.GetLiquidParts(source),left));
            if(!RinseReady(source,bowl,food) || original!=food.ReadTagString(RecoveredTag))return;
            wrote=true;
            food.ModifyTag(RecoveredTag,t=>t.Enable().SetString(record),false);
            committed=record==food.ReadTagString(RecoveredTag) && ReferenceEquals(food,BowlPiece(bowl));
        }
        catch(Exception error){log?.Log("[Cooking rinse] "+error.Message);}
        finally
        {
            if(!committed)
            {
                try
                {
                    if(wrote && record==food.ReadTagString(RecoveredTag))
                        food.ModifyTag(RecoveredTag,t=>t.Enable().SetString(original),false);
                }
                finally{before.Restore(source);}
            }
        }
    }

    private static void BindRinseBowl(GameItem bowl)
    {
        var may=bowl.mayItemTargetThisFunc;
        var can=bowl.canItemTargetThisFunc;
        var act=bowl.onItemTargetThisFunc;
        bowl.mayItemTargetThisFunc=(src,dst)=>OwnsRinse(src,dst) || may(src,dst);
        bowl.canItemTargetThisFunc=(src,dst)=>OwnsRinse(src,dst)?CanRinse(src,dst):can(src,dst);
        bowl.onItemTargetThisFunc=(src,dst)=>
        {
            if(OwnsRinse(src,dst))Rinse(src,dst);
            else act(src,dst);
        };
    }
}
#endif
