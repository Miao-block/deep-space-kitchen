#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static bool FilterCloth(GameItem item) =>
        item.identifier=="kotton_fabric" && item.IsTag("WATER_FILTER");

    internal static GameItem? MountedCloth(GameItem bowl) =>
        bowl.identifier==BowlId && doughStations.TryGetValue(bowl,out var station)?station.Filter:null;

    internal static bool MountCloth(GameItem cloth,GameItem bowl)
    {
        if(!FilterCloth(cloth) || !KitchenDropTargets.CanTake(cloth) || cloth.unitCount!=1 ||
            DurabilityHelper.GetRealDurability(cloth)<=0 || !KitchenDropTargets.CanTake(bowl) ||
            !EmptyBowl(bowl) || !doughStations.TryGetValue(bowl,out var station) ||
            !station.MountFilter(cloth))return false;
        RefreshBowl(bowl);
        return true;
    }

    // Use the drink filter's actual particle-size check, native durability
    // quanta and separation of intrinsic taste from seasoning. One pass makes
    // at most one real portion of sediment in the bowl's existing output grid.
    internal sealed partial class BeverageMachine
    {
        internal static DrinkInput? FilterSoup(LiquidPortion input,GameItem cloth,
            out int wear,out LiquidPortion output)
        {
            output=input;
            wear=0;
            if(input.NativeSolutes.Count==0)return null;
            var trial=new DrinkBatch
            {
                Parts=new(input.NativeSolutes),Tastes=new(input.Tastes),
                Material=input.CaptureMaterial(),Temperature=input.MixedTemperatureCelsius
            };
            long pure=input.WaterMicroliters-input.NativeSolutes.Values.Sum();
            if(pure>0)trial.Parts[Liquid.LIQUID_WATER]=pure;
            var residue=Collect(trial,cloth.ReadTagInt("FILTER_SIZE_TAG"),out wear);
            if(residue==null)return null;
            if(residue.Water<=0 || residue.Water>=input.WaterMicroliters || wear<=0 ||
                !trial.Parts.Any())throw new InvalidOperationException("滤渣量与接收量不符");
            trial.Parts.Remove(Liquid.LIQUID_WATER);
            var contents=input.Contents;
            var strained=new PortionContents(input.Tags,input.Effects,input.Cost,input.Calories,
                contents.Sources,contents.WasIrradiated,contents.ProcessingHistory,trial.Material);
            output=new LiquidPortion(input.WaterMicroliters-residue.Water,input.OilMicroliters,
                input.WaterTemperatureCelsius,input.OilTemperatureCelsius,trial.Tastes,strained)
                {NativeSolutes=trial.Parts};
            return residue;
        }
    }

    private sealed class BowlFilter : IDisposable
    {
        private readonly GameItem cloth;
        private readonly DoughStation receiver;
        private GameItem? pulp;
        private readonly int initial;
        internal bool Committed;

        private BowlFilter(GameItem cloth,DoughStation station)
        {
            this.cloth=cloth;
            receiver=station;
            initial=DurabilityHelper.GetRealDurability(cloth);
        }
        internal static BowlFilter? At(GameItem bowl) =>
            MountedCloth(bowl) is { } filter && doughStations.TryGetValue(bowl,out var station)
                ?new BowlFilter(filter,station):null;

        internal bool Apply(ref LiquidPortion? portion)
        {
            if(portion==null || !KitchenDropTargets.CanTake(cloth) || initial<=0 ||
                !ReferenceEquals(cloth,receiver.Filter))return false;
            var residue=BeverageMachine.FilterSoup(portion,cloth,out int wear,out var filtered);
            if(residue==null)return true;
            if(initial<wear || receiver.Output.IsInsertLocked() || receiver.Output.IsRemoveLocked())return false;
            pulp=MakeDrinkResidue(residue);
            if(pulp==null || !receiver.StorePulp(pulp) || !ReferenceEquals(cloth,receiver.Filter) ||
                !KitchenDropTargets.CanTake(cloth) || DurabilityHelper.GetRealDurability(cloth)!=initial)return false;
            DurabilityHelper.ChangeDurability(cloth,-wear);
            if(DurabilityHelper.GetRealDurability(cloth)!=initial-wear)return false;
            portion=filtered;
            return true;
        }
        public void Dispose()
        {
            if(Committed || pulp==null)return;
            int delta=initial-DurabilityHelper.GetRealDurability(cloth);
            if(delta!=0)DurabilityHelper.ChangeDurability(cloth,delta);
            if(pulp.parentInventory!=null && !pulp.parentInventory.Expel(pulp))
                throw new InvalidOperationException("未能撤销滤渣");
            pulp.Destroy();
        }
    }
}
#endif
