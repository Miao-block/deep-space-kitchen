using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static class CharcoalPlan
{
    internal static FinishedPortion? Read(string data)
    {
        if (string.IsNullOrWhiteSpace(data))
            return null;
        var state = JsonConvert.DeserializeObject<FinishedPortionState>(data);
        return state is { IsCharcoal: true, IsConsumed: false } ? FinishedPortion.RestoreState(state) : null;
    }

    // Inventory operations are ordered so an output-space failure can never consume a raw item.
    // Callers supply compensating actions for any partial native move, including exceptions.
    internal static bool TryExtract(Pan original, IngredientSlot slot, Func<FinishedPortion, bool> store,
        Func<bool> detach, Action<Pan> commit, Action rollback)
    {
        var staged = Pan.RestoreState(original.Kind, original.CaptureState());
        staged.IsOnStove = original.IsOnStove;
        if (!staged.TryExtractCharcoal(slot, out var charcoal))
            return false;
        bool committed = false;
        try
        {
            if (!store(charcoal!) || !detach())
                return false;
            commit(staged);
            committed = true;
            return true;
        }
        finally
        {
            if (!committed)
                rollback();
        }
    }
}
