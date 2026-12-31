using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static bool CommitLiquidChange(GameItem wok, WokBinding source, Pan staged,
        GameItem? other = null, WokBinding? target = null, Pan? incoming = null)
    {
        var original = source.Pan;
        var originalTarget = target?.Pan;
        var expected = source.ExpectedParts;
        int choice = source.PortionChoice;
        int targetChoice = target?.PortionChoice ?? 0;
        var detached = new List<GameItem>();
        bool saving = false;

        bool Detach(int slot)
        {
            var native = source.Storage.childItems.Single(item => item.ReadTagInt(PartTag) == slot);
            if(slot<0)
            {
                if(original.Seasonings.SingleOrDefault(s=>s.Slot==-slot) is not { } spice || !MeasuredItem(spice,native))
                    return false;
            }
            else if (ReadServing(native) is not { SolidAmount: 0, IsEmpty: false } serving ||
                serving.WaterMicroliters + serving.OilMicroliters == 0)
                return false;
            bool locked = source.Storage.overrideLockRemove;
            source.Storage.overrideLockRemove = false;
            try
            {
                return source.Storage.Expel(native);
            }
            finally
            {
                source.Storage.overrideLockRemove = locked;
                if (!source.Storage.childItems.Contains(native))
                    detached.Add(native);
            }
        }

        bool SaveBoth()
        {
            source.Pan = staged;
            var kept = expected.Where(part => !detached.Any(item =>
                item.ReadTagString(PartIdentityTag) == part.Identity)).ToArray();
            if (!NativePartsMatch(source, kept))
                return false;
            source.ExpectedParts = kept;
            saving = true;
            Save(wok, staged);
            if (target != null)
            {
                target.Pan = incoming!;
                Save(other!, incoming!);
            }
            return !source.Unreadable && target?.Unreadable != true;
        }

        void RestoreBoth()
        {
            source.Pan = original;
            source.ExpectedParts = expected;
            source.PortionChoice = choice;
            if (target != null)
            {
                target.Pan = originalTarget!;
                target.PortionChoice = targetChoice;
            }
            RestoreNativeParts(source, detached);
            if (!saving)
                return;
            try
            {
                Save(wok, original);
            }
            finally
            {
                if (target != null)
                    Save(other!, originalTarget!);
            }
        }

        try
        {
            if (!LiquidTransferPlan.Commit(original, staged, Detach, SaveBoth, RestoreBoth))
                return false;
        }
        catch (Exception error)
        {
            log?.Log($"[COOKING_LIQUID_COMMIT_FAILED] {error.Message}");
            return false;
        }

        // The owner has committed. Never roll back into a bottle after this point.
        foreach (var item in detached)
        {
            try { item.Destroy(); }
            catch (Exception error) { log?.Log($"[COOKING_CARRIER_CLEANUP_FAILED] {error.Message}"); }
        }
        return true;
    }
}
