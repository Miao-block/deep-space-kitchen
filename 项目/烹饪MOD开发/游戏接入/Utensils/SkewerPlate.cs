#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static bool PlateCanLeaveSauce(GameItem item)=>item.identifier==PlatedFoodId &&
        !ReadOvernight(item).Pending && OvernightProduct(item)==null;

    // Stage a single serving in isolation. Removing sauce from the actual
    // skewer would also take tastes from the pieces already threaded on it.
    private static bool SeparatePlate(FinishedPortion meal,out FinishedPortion dry,out FinishedPortion? sauce)
    {
        dry=meal;
        sauce=null;
        long amount=meal.WaterMicroliters+meal.OilMicroliters;
        if(amount==0)return true;
        var split=new Pan(PanKind.StewPot);
        if(!split.PutOnPlate(meal,"分取") || !split.TryTakeLiquid(amount,LiquidTool.Pour,out var liquid) ||
            liquid==null || liquid.TotalMicroliters!=amount || split.LiquidMicroliters!=0 ||
            split.IngredientCount!=1)return false;
        var piece=split.Ingredients[0].Contents;
        if(Math.Abs(piece.Cost+liquid.Cost-meal.Cost)>0.00000001m ||
            piece.Calories+liquid.Calories!=meal.Calories)return false;
        long value=meal.Cost<=0 ? 0 : (long)decimal.Floor(meal.Value*Math.Min(1m,liquid.Cost/meal.Cost));
        dry=new FinishedPortion(meal.Name,meal.Score,meal.Value-value,meal.TemperatureCelsius,piece,
            split.Tastes,meal.Ingredients,meal.Preparation,0,0,false,false);
        sauce=new FinishedPortion(liquid.WaterMicroliters==0?"余油":"余汁",meal.Score,value,
            liquid.MixedTemperatureCelsius,liquid.Contents,liquid.Tastes,Array.Empty<string>(),
            Array.Empty<CookedIngredientState>(),liquid.WaterMicroliters,liquid.OilMicroliters,false,false)
            {NativeSolutes=liquid.NativeSolutes,PlateCelsius=meal.PlateCelsius};
        return true;
    }

    private static Func<bool>? StageThread(GameItem item,GrillPlace spit)
    {
        if(!spit.CanLoad || !spit.Skewer || !FreeForPlating(item) || !DryHeatFood(item) ||
            ReadProcessableMeal(item) is not { } meal || meal.IsDrink || meal.IsSeasoningOnly ||
            (meal.WaterMicroliters+meal.OilMicroliters>0 && !PlateCanLeaveSauce(item)))return null;
        var home=item.parentInventory;
        string saved=item.ReadTagString(FinishedTag);
        int day=FoodOriginDay(item);
        var food=spit.Read();
        if(food.LiquidMicroliters!=0 || !SeparatePlate(meal,out var dry,out var sauce) ||
            food.AddFinishedPortion(dry)==null || !spit.Insert(food,day))return null;
        return ()=>
        {
            if(!ReferenceEquals(item.parentInventory,home) || !FreeForPlating(item) ||
                saved!=item.ReadTagString(FinishedTag))return false;
            if(sauce==null)return ConsumeDryHeatFood(item);
            try
            {
                WriteServing(item,sauce,false,day);
                return true;
            }
            catch
            {
                WriteServing(item,meal,false,day);
                throw;
            }
        };
    }
}
#endif
