using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static class LiquidTransferPlan
{
    // Retire only consumed liquid carriers and seasonings with no remaining dose.
    internal static bool Commit(Pan before, Pan after, Func<int, bool> detach, Func<bool> save, Action restore)
    {
        bool complete = false;
        try
        {
            var retired = before.Ingredients.Where(old => !after.Ingredients.Any(p => p.Slot == old.Slot)).ToArray();
            if (retired.Any(item => !item.IsLiquidCarrier || !item.IsPrepared || item.SolidAmount != 0 ||
                before.LiquidMicroliters == 0 || after.LiquidMicroliters != 0))
                return false;
            foreach (var item in retired)
                if (!detach((int)item.Slot + 1))
                    return false;
            foreach(var old in before.Seasonings)
                if(!after.Seasonings.Any(s=>s.Slot==old.Slot) && !detach(-old.Slot))return false;
            complete = save();
            return complete;
        }
        finally
        {
            if (!complete)
                restore();
        }
    }
}
