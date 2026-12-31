#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string CubeTag=ModEntry.Id+".pudding_cube.v1";
    internal sealed partial class BoardLine
    {
        internal bool CanDip(GameSlotInventory slot,GameItem food)=>
            Active && !busy && board.identifier==BoardId && !KitchenDropTargets.Pinned(board) &&
            GeneralHelper.IsItemEffectivelyOwned(board) && ReferenceEquals(slot.GetParentItem(),board) &&
            (ReferenceEquals(slot,Center) || Array.IndexOf(Ready,slot)>=0) && !slot.IsInsertLocked() &&
            ReferenceEquals(slot.childItem,food) && ReferenceEquals(food.parentInventory,slot) && Available(food);
    }

    private static string DipBoardPiece(BoardLine line,GameSlotInventory slot,GameItem item,GameItem batter)
    {
        if(!line.CanDip(slot,item) || !IsPuddingSlice(item) || !FreeForPlating(item) ||
            ReadProcessableMeal(item) is not { } slice)return "只有定型后切出的单块能挂糊";
        if(!IsBatter(batter) || batter.IsTag(RecoveredTag) || batter.unitCount!=1 ||
            !KitchenDropTargets.CanTake(batter) || !FreshForKitchen(batter))return "请取一份调好的面糊";
        var tray=new Pan(PanKind.Wok);
        if(!PreparationRules.AddBatterWater(batter.ReadTagString(BatterTag),tray) ||
            AddRawIngredient(tray,batter)==null || Pan.PrepareQuarter(slice,tray) is not { } coated)
            return "面糊或冻块有缺，未挂糊";
        var home=batter.parentInventory!;
        var oldShape=batter.modifiedShape;
        var before=OvernightLedger(item);
        var seal=ReadOvernight(item);
        int day=FoodOriginDay(item);
        bool done=false,written=false;
        try
        {
            if(!home.Expel(batter) || batter.parentInventory!=null || !line.CanDip(slot,item) ||
                OvernightLedger(item)!=before || ReadOvernight(item)!=seal)return "原料已移动";
            written=true;
            RewritePlate(item,coated,Math.Min(day,FoodOriginDay(batter)),null);
            if(ReadServing(item) is not { } check || !Pan.DippedQuarter(check) ||
                OvernightProduct(item)!=null || !line.CanDip(slot,item))return "挂糊中断，原料已退回";
            done=true;
            batter.Destroy();
            return "已裹浆 · 可直接下锅";
        }
        finally
        {
            if(!done)
            {
                if(written)
                {
                    WriteServing(item,slice,false,day);
                    item.ModifyTag(FinishedTag,t=>t.Enable().SetString(before),false);
                    WriteOvernight(item,seal);
                    RefreshOvernightProduct(item,ColdRecipe.Pudding);
                }
                if(batter.parentInventory==null)
                {
                    batter.modifiedShape=oldShape;
                    if(!home.UncheckedAccept(batter))throw new InvalidOperationException("无法退还面糊");
                }
            }
        }
    }

    private static bool BoardQuarter(GameItem item)=>item.identifier==PlatedFoodId &&
        item.ReadTagString(FinishedTag).Contains("奶冻挂糊") && ReadServing(item) is { } piece && Pan.DippedQuarter(piece);

    private static int CubeStage(DoughHeat d,double charring)=>
        charring>=25?4:d.Form=="奶冻块"?1:d.SkinCook<100?2:3;

    private static string CubeKey(int stage)=>"cooking_cube_"+(stage switch {1=>"milk",2=>"batter",3=>"crust",_=>"burn"});

    private static bool? FryQuarter(GameItem wok,WokBinding binding,GameItem plate,Pan staged)
    {
        if(plate.identifier!=PlatedFoodId || (!plate.IsTag(OvernightKindTag) && !plate.ReadTagString(FinishedTag).Contains("奶冻挂糊")) ||
            ReadProcessableMeal(plate) is not { } serving)return null;
        bool wet=Pan.DippedQuarter(serving);
        if(!wet && !IsPuddingSlice(plate))return null;
        var block=wet?serving:Pan.PrepareQuarter(serving,null);
        if(block==null || !FreeForPlating(plate) || staged.AddQuarter(block) is not { } food)return false;
        var home=plate.parentInventory!;
        var layout=plate.modifiedShape;
        var old=binding.Pan;
        var oldParts=binding.ExpectedParts;
        GameItem? returned=null,actual=null;
        bool done=false;
        try
        {
            if(!TryReturnPlate(wok,home,out returned))return false;
            actual=ModHelper.SpawnItem(PulpId);
            if(actual==null)return false;
            ModHelper.SetItemOwnerShip(actual,true);
            actual.SetName(food.Name).SetValue((long)food.Cost);
            actual.unitBaseValue=(long)food.Cost;
            FoodItemHelper.SetCalories(actual,food.Calories);
            actual.ModifyTag(MadeDayTag,t=>t.Enable().SetInt(FoodOriginDay(plate)),false);
            actual.ModifyTag(CubeTag,t=>t.Enable().SetInt(wet?2:1),false);
            RefreshPulpSprite(actual);
            if(!ReferenceEquals(plate.parentInventory,home) || !FreeForPlating(plate) ||
                !MoveIntoPan(actual,binding.Storage,(int)food.Slot+1) || !home.Expel(plate) ||
                plate.parentInventory!=null)return false;
            binding.Pan=staged;
            binding.ExpectedParts=CaptureNativeParts(binding);
            Save(wok,staged);
            done=true;
            plate.Destroy();
            return true;
        }
        finally
        {
            if(!done)
            {
                if(actual!=null)
                {
                    actual.parentInventory?.Expel(actual);
                    actual.Destroy();
                }
                UndoReturnedPlate(returned);
                bool changed=!ReferenceEquals(old,binding.Pan);
                binding.Pan=old;
                binding.ExpectedParts=oldParts;
                if(changed)Save(wok,old);
                if(plate.parentInventory==null)
                {
                    plate.modifiedShape=layout;
                    if(!home.UncheckedAccept(plate))throw new InvalidOperationException("无法退回奶冻小盘");
                }
            }
        }
    }
}
#endif
