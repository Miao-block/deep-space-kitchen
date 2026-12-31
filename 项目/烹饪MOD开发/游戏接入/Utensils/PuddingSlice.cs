#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;
internal static partial class CookingGameplay
{
    // As for the counter, cache only the immutable ledger. Eligibility is
    // checked against the item, owner, locks and actual overnight seal again.
    internal static int PuddingQuarters(GameItem item)
    {
        if(item.identifier!=PlatedFoodId||item.unitCount!=1||IsSoldMeal(item)||
            item.IsTag(PartTag)||OvernightProduct(item)!=ColdRecipe.Pudding)return 0;
#if COOKING_DINER
        var dish=DishOnCounter(item);
#else
        var dish=ReadServing(item);
#endif
        if(dish==null||ColdRecipe.Recipe(dish)!=ColdRecipe.Pudding)return 0;
        return dish.DessertCut?.Count??(PuddingCut.Whole(dish)?4:0);
    }

    internal static bool PlateCuttable(GameItem item)=>PuddingQuarters(item)>=2;
    internal static bool IsPuddingSlice(GameItem item)=>PuddingQuarters(item)==1;

    static partial void ReplatePudding(GameSlotInventory[] cells,ref FinishedPortion portion,ref Action<GameItem>? carry)
    {
        if(cells[6].childItem!=null||!portion.ProcessingHistory.Contains(PuddingCut.Step))return;
        var slices=new List<FinishedPortion>();
        OvernightStamp oldest=default;
        string ledger="";
        for(int i=0;i<6;i++)
        {
            if(cells[i].childItem is not {} item)continue;
            if(PuddingQuarters(item)==0||ReadServing(item) is not {} slice)return;
            var stamp=ReadOvernight(item);
            if(slices.Count==0||stamp.Day<oldest.Day)
            {
                oldest=stamp;
                ledger=OvernightLedger(item);
            }
            slices.Add(slice);
        }
        if(!slices.Any(s=>s.DessertCut!=null))return;
        portion=PuddingCut.Replate(portion,slices);
        if(ColdRecipe.Recipe(portion)!=ColdRecipe.Pudding)throw new InvalidOperationException("布丁份量已变");
        carry=product=>
        {
            var seal=oldest.OnSamePlate(ledger,OvernightLedger(product),ColdRecipe.Pudding);
            if(seal.Kind==null)throw new InvalidOperationException("布丁定型记录已变");
            WriteOvernight(product,seal);
            RefreshOvernightProduct(product,ColdRecipe.Pudding);
        };
    }

    internal static string PlateCut(GameItem original,Func<GameItem,bool> place)
    {
        if(plating||!PlateCuttable(original)||!FreeForPlating(original)||
           ReadProcessableMeal(original) is not {} whole||
           !PuddingCut.Divide(whole,out var piece,out var rest))return "需要一盘已定型的布丁";
        var empty=OwnedItems().FirstOrDefault(i=>i.identifier==PlateId&&i.unitCount==1&&FreeForPlating(i));
        if(empty==null)return "切下一块需要一只空盘";
        var holder=original.parentInventory;
        var from=empty.parentInventory!;
        var shape=empty.modifiedShape;
        var old=OvernightLedger(original);
        var stamp=ReadOvernight(original);
        int day=FoodOriginDay(original);
        bool committed=false,written=false,removing=false;
        GameItem? slice=null;
        plating=true;
        try
        {
            slice=ModHelper.SpawnItem(PlatedFoodId);
            if(slice==null)return "没能备好小盘";
            ModHelper.SetItemOwnerShip(slice,true);
            WriteServing(slice,ApplyPlate(piece,empty),false,day);
            var seal=stamp.OnSamePlate(old,OvernightLedger(slice),ColdRecipe.Pudding);
            if(seal.Kind==null)return "布丁定型记录已变";
            WriteOvernight(slice,seal);
            RefreshOvernightProduct(slice,ColdRecipe.Pudding);
            string expected=OvernightLedger(slice);
            if(!place(slice)||slice.parentInventory==null)return "右边先腾个位置";
            if(!ReferenceEquals(holder,original.parentInventory)||!FreeForPlating(original)||
               !ReferenceEquals(from,empty.parentInventory)||!FreeForPlating(empty)||empty.unitCount!=1||
               OvernightLedger(original)!=old||ReadOvernight(original)!=stamp||
               OvernightLedger(slice)!=expected||ReadOvernight(slice)!=seal)return "物品已移动，请再切";
            written=true;
            RewritePlate(original,rest,day,ColdRecipe.Pudding);
            removing=true;
            if(!from.Expel(empty)||empty.parentInventory!=null)return "无法取用空盘";
            committed=true;
            empty.Destroy();
            return "";
        }
        catch(Exception ex)
        {
            log?.Log("[PUDDING_CUT] "+ex.Message);
            return committed?"":"分切失败，原盘未动";
        }
        finally
        {
            try
            {
                if(!committed)
                {
                    if(slice!=null){slice.parentInventory?.Expel(slice);slice.Destroy();}
                    if(written)
                    {
                        WriteServing(original,whole,false,day);
                        original.ModifyTag(FinishedTag,t=>t.Enable().SetString(old),false);
                        WriteOvernight(original,stamp);
                        RefreshOvernightProduct(original,ColdRecipe.Pudding);
                    }
                    if(removing&&empty.parentInventory==null)
                    {
                        empty.modifiedShape=shape;
                        if(!from.UncheckedAccept(empty))throw new InvalidOperationException("无法退回空盘");
                    }
                }
            }
            finally{plating=false;}
        }
    }
}
#endif
