#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    // Resolve the topmost raw hit again on release. An image without a native
    // grid controller (e.g. the face of another machine) still occludes a dish.
    internal static Action? PlateRelease(GameItemElement held)
    {
        if(KitchenRelease.ActiveGroup!=null||!CookingGameplay.PlateTool(held))return null;
        GameItemElement? FrontPlate()
        {
            var hit=FrontObjectAt(held,KitchenInput.Position);
            var item=hit==null?null:hit.GetComponent<TreeNodeRender>()?.FindParentElement() as GameItemElement;
            return item!=null && !item.IsDestroyed() ? item:null;
        }
        var receiver=FrontPlate();
        if(receiver==null||!CookingGameplay.PlatePair(held,receiver)||
           !GeneralHelper.IsItemEffectivelyOwned(held)||!GeneralHelper.IsItemEffectivelyOwned(receiver))return null;
        var source=held.parentInventory;
        var target=receiver.parentInventory;
        return ()=>
        {
            if(held.IsDestroyed()||receiver.IsDestroyed()||!ReferenceEquals(source,held.parentInventory)||
                !ReferenceEquals(target,receiver.parentInventory)||!ReferenceEquals(receiver,FrontPlate()))return;
            CookingGameplay.FinishPlate(held,receiver);
        };
    }
}

internal static partial class CookingGameplay
{
    private static bool plating;
    private static bool FruitFinish(GameItem input)=>input.identifier=="cooking_pectin_jam"||
        input.identifier==PulpId && PulpAppearance.Sprite(ReadDrinkSolid(input))=="cooking_pulp_fruit";
    private static bool PourableFinish(GameItem source)=>source.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)&&
        (Oils.ContainsKey(source.identifier)||source.identifier==BowlId&&CanContainSoup(source)&&
            OvernightProduct(source)!=FishJelly) && IsCookingLiquid(source);
    internal static bool PlateTool(GameItem input)=>input.identifier is PlatedFoodId or BowlId or LadleId or PulpId or "cooking_pectin_jam"||
        IsWok(input)||IsSpicePack(input.identifier)||Oils.ContainsKey(input.identifier);
    internal static bool PlatePair(GameItem input,GameItem receiver)=>
        !ReferenceEquals(input,receiver) &&
        (receiver.identifier==PlatedFoodId && PlateTool(input)||
         receiver.identifier==BowlId && input.identifier=="cooking_vinegar" && CanDressBowl(receiver));

    private static bool FreeForPlating(GameItem item)=>!item.IsTag(PartTag)&&!IsSoldMeal(item)&&
        KitchenDropTargets.CanTake(item)&&FreshForKitchen(item);

    // A cooked plate remains the same native object, including its place,
    // date and sale identity. Preserve a completed chill only for a verified
    // surface change on that object. New cooking or mixing never gets a seal.
    private static void RewritePlate(GameItem item,FinishedPortion result,int day,string? keep)
    {
        var before=ReadOvernight(item);
        string old=OvernightLedger(item);
        WriteServing(item,result,false,day);
        if(keep==null)return;
        var renewed=before.OnSamePlate(old,OvernightLedger(item),keep);
        if(renewed.Kind==null||ColdRecipe.Recipe(result)!=keep)
            throw new InvalidOperationException("原盘冷藏状态已变");
        WriteOvernight(item,renewed);
        RefreshOvernightProduct(item,keep);
    }

    internal static bool FinishPlate(GameItem source,GameItem target)
    {
        if(plating||!PlatePair(source,target)||target.unitCount!=1||ReadOvernight(target).Pending||
           !FreeForPlating(source)||!FreeForPlating(target))return false;
        plating=true;
        try
        {
            if(target.identifier==BowlId)return MixDressing(source,target);
            if(ReadProcessableMeal(target) is not { } basis||basis.IsSeasoningOnly)return false;
            var finishedCold=OvernightProduct(target);
            if(finishedCold!=null && (finishedCold!=ColdRecipe.Pudding||!FruitFinish(source)||
                ColdRecipe.Recipe(basis)!=ColdRecipe.Pudding))return false;
            return FinishPlateCore(source,target,basis,finishedCold);
        }
        catch(Exception ex){ log?.Log("[PLATE_REJECTED] "+ex.Message);return false; }
        finally{ plating=false; }
    }

    private static bool FinishPlateCore(GameItem source,GameItem plate,FinishedPortion basis,string? finishedCold)
    {
        var origin=source.parentInventory!;
        var destination=plate.parentInventory;
        var shape=source.modifiedShape;
        string original=OvernightLedger(plate);
        var stamp=ReadOvernight(plate);
        int day=FoodOriginDay(plate);
        int count=source.unitCount;
        GameItem? returned=null;
        NativeVesselSnapshot? snapshot=null;
        WokBinding? pot=null;
        Pan? remainder=null;
        bool committed=false,written=false,consume=false;
        int doses=0;
        decimal price=0;
        try
        {
            FinishedPortion? result;
            if(source.identifier==LadleId)
            {
                if(basis.ColdLayout==null||basis.ColdDressing is not ("drizzle" or "sprinkle"))return false;
                var stirred=basis.CaptureState();
                stirred.ColdDressing="plain";
                stirred.ProcessingHistory=stirred.ProcessingHistory.Append("拌匀").Distinct().ToArray();
                result=FinishedPortion.RestoreState(stirred);
            }
            else if(source.identifier==PlatedFoodId)
            {
                if(count!=1||ReadProcessableMeal(source) is not { } side||
                   (result=Pan.JoinHotPlates(basis,side))==null)return false;
                consume=true;
            }
            else
            {
                var staged=new Pan(PanKind.StewPot);
                bool fruit=FruitFinish(source);
                string style="drizzle";
                if(!staged.PutOnPlate(basis,fruit?"淋果酱":"盘上调味"))return false;
                if(fruit)
                {
                    if(TryLoadFood(staged,source)==null)return false;
                    consume=true;
                }
                else if(IsSpicePack(source.identifier))
                {
                    doses=SpiceLeft(source);
                    if(count!=1||doses is <=0 or >SpiceUses||AddSeasoning(staged,source)==null)return false;
                    price=SpicePrice(source);
                    consume=doses==1;
                    if(source.identifier is not ("cooking_soy" or "cooking_vinegar" or "cooking_fish_sauce" or "cooking_pod_syrup"))
                        style="sprinkle";
                }
                else if(IsWok(source))
                {
                    if(!CanLiftPan(source)||KitchenDropTargets.LockedPan(source)||Basket(source)!=null||
                       !woks.TryGetValue(source,out pot)||pot.Unreadable||pot.Pan.IsCovered||pot.Servings.Count!=0||
                       !CheckNativeParts(source,pot))return false;
                    remainder=StagePan(pot.Pan);
                    long amount=Math.Min(remainder.LiquidMicroliters,
                        Math.Min(staged.LiquidCapacityMicroliters-staged.LiquidMicroliters,
                            remainder.OilMicroliters>0?20000L:100000L));
                    if(amount<=0||!remainder.TryTransferLiquid(staged,amount,LiquidTool.Pour))return false;
                }
                else if(PourableFinish(source))
                {
                    snapshot=new NativeVesselSnapshot(source);
                    if(!SafeDressingLiquid(source,snapshot)||!TryPourIn(source,staged,snapshot))return false;
                }
                else return false;
                result=staged.DressPlate(basis,style);
                result.DressedPudding=finishedCold==ColdRecipe.Pudding;
                if(finishedCold!=null&&ColdRecipe.Recipe(result)!=finishedCold)return false;
            }
            if(!ReferenceEquals(source.parentInventory,origin)||source.unitCount!=count||!FreeForPlating(source))return false;
            int made=source.identifier==LadleId?day:Math.Min(day,FoodOriginDay(source));
            if(consume&&count==1)
            {
                if(!origin.Expel(source)||source.parentInventory!=null)return false;
                if(source.identifier==PlatedFoodId&&!TryReturnPlate(plate,origin,out returned))return false;
            }
            if(!ReferenceEquals(destination,plate.parentInventory)||!FreeForPlating(plate)||
                !string.Equals(original,OvernightLedger(plate),StringComparison.Ordinal))return false;
            written=true;
            RewritePlate(plate,result,made,finishedCold);
            if(consume&&count>1)source.SetUnitCount(count-1);
            if(doses>1)MarkSpice(source,price,doses-1);
            if(pot!=null && !CommitLiquidChange(source,pot,remainder!))return false;
            committed=true;
            if(consume&&count==1){source.CloseContentWindow(true);source.Destroy();}
            return true;
        }
        finally
        {
            if(!committed)
            {
                if(snapshot!=null)snapshot.Restore(source);
                UndoReturnedPlate(returned);
                if(consume&&source.parentInventory==null)
                {
                    source.modifiedShape=shape;
                    if(!origin.UncheckedAccept(source))throw new InvalidOperationException("无法退回原料");
                }
                if(written)
                {
                    if(doses>1&&SpiceLeft(source)!=doses)MarkSpice(source,price,doses);
                    if(source.unitCount!=count)source.SetUnitCount(count);
                    WriteServing(plate,basis,false,day);
                    plate.ModifyTag(FinishedTag,t=>t.Enable().SetString(original),false);
                    WriteOvernight(plate,stamp);
                    if(finishedCold!=null)RefreshOvernightProduct(plate,finishedCold);
                }
            }
        }
    }

    private static bool SafeDressingLiquid(GameItem item,NativeVesselSnapshot before)
    {
        if(before.Volume<=0||before.Parts.Any(p=>p<0)||before.Parts.Sum()!=before.Volume)return false;
        var state=ReadVessel(item,before);
        if(state==null)return string.IsNullOrEmpty(item.ReadTagString(VesselStateTag));
        return state.Tags.GetValueOrDefault(StarterBroth.Pending)==0;
    }

    private static bool CanDressBowl(GameItem bowl)=>CanContainSoup(bowl)&&IsCookingLiquid(bowl)&&
        bowl.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_FAT))>0&&OvernightProduct(bowl)==null;

    internal static bool IsBowlDressing(GameItem bowl) => bowl.identifier==BowlId && CanDressBowl(bowl) &&
        ReadVessel(bowl,new NativeVesselSnapshot(bowl))?.Processing.Contains("调油醋汁")==true;

    static partial void PlateIntake(int n,GameItem item,ref bool take)
    {
        take=n==7 ? LayoutOnTray(item)!=null : IsBowlDressing(item);
    }

    static partial void PourDressing(GameItem bowl,Pan pan,ref Action? undo)
    {
        var snap=new NativeVesselSnapshot(bowl);
        if(IsBowlDressing(bowl)&&SafeDressingLiquid(bowl,snap)&&TryPourIn(bowl,pan,snap))undo=()=>snap.Restore(bowl);
    }

    static partial void TopOff(GameItem source,GameItem plate,ref bool changed)=>changed=FinishPlate(source,plate);

    internal static FinishedPortion? LayoutOnTray(GameItem item) => item.identifier==PlatedFoodId &&
        ReadProcessableMeal(item) is {ColdLayout.Length:6,ColdArtwork.Length:6} dish &&
        !dish.ProcessingHistory.Contains("拌匀") && !ReadOvernight(item).Pending ? dish:null;

    internal static bool MoveCold(GameItem owner,ColdTray tray,GameItem item,int from,int to)=>
        ChangeLayout(owner,tray,item,from,to,false);

    internal static bool DressFruit(GameItem owner,ColdTray tray,GameItem item,int cell)=>
        ChangeLayout(owner,tray,item,cell,cell,true);

    private static bool ChangeLayout(GameItem owner,ColdTray tray,GameItem item,int from,int to,bool shape)
    {
        if(plating||!GeneralHelper.IsItemEffectivelyOwned(owner)||!tray.ClearBoard||
           !ReferenceEquals(tray.Cells[7].childItem,item)||!ReferenceEquals(item.parentInventory,tray.Cells[7])||
           !FreeForPlating(item)||LayoutOnTray(item) is not { } before||
           (shape?Pan.ShapeFruit(before,from):Pan.MoveColdCell(before,from,to)) is not { } after)return false;
        var ledger=OvernightLedger(item);
        var stamp=ReadOvernight(item);
        var kind=OvernightProduct(item);
        int day=FoodOriginDay(item);
        plating=true;
        try { RewritePlate(item,after,day,kind);return true; }
        catch(Exception ex)
        {
            WriteServing(item,before,false,day);
            item.ModifyTag(FinishedTag,t=>t.Enable().SetString(ledger),false);
            WriteOvernight(item,stamp);
            if(kind!=null)RefreshOvernightProduct(item,kind);
            log?.Log("[COLD_MOVE] "+ex.Message);
            return false;
        }
        finally { plating=false; }
    }

    private static bool MixDressing(GameItem vinegar,GameItem bowl)
    {
        var snap=new NativeVesselSnapshot(bowl);
        if(!SafeDressingLiquid(bowl,snap)||vinegar.unitCount!=1||!CanDressBowl(bowl))return false;
        int portions=SpiceLeft(vinegar);
        if(portions is <=0 or >SpiceUses)return false;
        var state=ReadVessel(bowl,snap);
        if(state==null)
        {
            var raw=snap.Parts.Select((n,i)=>new KeyValuePair<string,int>(Liquid.Liquids[i].identifier,n)).ToArray();
            var source=RawLiquid(raw);
            state=new VesselState { Volume=snap.Volume,Material=source.Material,Cost=source.Cost,Tastes=NativeLiquidProfiles.Tastes(raw) };
        }
        var spice=new Pan(PanKind.StewPot);
        if(AddSeasoning(spice,vinegar)==null)return false;
        var garnish=spice.FinishScored("醋汁",1,recordPlating:false).Single();
        state.Cost+=garnish.Cost;
        state.Calories+=garnish.Calories;
        state.Material.Merge(garnish.Contents.Material);
        Core.Check.AddAmounts(state.Tastes,garnish.RawTastes);
        Core.Check.AddAmounts(state.Tags,garnish.Tags);
        Core.Check.AddAmounts(state.Effects,garnish.Effects);
        state.Sources=state.Sources.Concat(garnish.Sources).Distinct().ToArray();
        state.Processing=state.Processing.Append("调油醋汁").Distinct().ToArray();
        var origin=vinegar.parentInventory!;
        bool done=false;
        try
        {
            SaveVessel(bowl,state);
            if(ReadVessel(bowl,new NativeVesselSnapshot(bowl))?.Cost!=state.Cost||
                !FreeForPlating(vinegar)||!FreeForPlating(bowl)||SpiceLeft(vinegar)!=portions)return false;
            if(portions>1)MarkSpice(vinegar,SpicePrice(vinegar),portions-1);
            else if(!origin.Expel(vinegar))return false;
            done=true;
            if(portions==1)vinegar.Destroy();
            return true;
        }
        finally
        {
            if(!done)
            {
                snap.Restore(bowl);
                if(vinegar.parentInventory==null)origin.UncheckedAccept(vinegar);
            }
        }
    }
}
#endif
