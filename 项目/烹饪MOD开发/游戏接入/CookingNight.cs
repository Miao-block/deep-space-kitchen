using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static void SettleNight()
    {
        int night = StoreStation.GetDayCounter();
#if COOKING_WALL
        Oven.Step(true);
        StepGrills(true);
#endif
        // Keep the original order: covered dough rests first, cookware settles
        // next and burners switch off last. Retain only equipment, for this call.
        var pots = new List<GameItem>();
        var burners = new List<GameItem>();
        foreach (var item in OwnedItems())
        {
#if COOKING_WALL
            if (doughStations.TryGetValue(item,out var station)) station.Overnight();
#endif
            if (IsWok(item)) pots.Add(item);
            else if (item.identifier == StoveId) burners.Add(item);
        }
        bool inventoryChanged = false;
        foreach (var wok in pots)
        {
            if (InStack(wok) || !woks.TryGetValue(wok, out var binding) || binding.Unreadable)
                continue;
            SyncStove(wok);
            var pan = StagePan(binding.Pan);
            double before = pan.BodyTemperatureCelsius;
            var stove = FindInstalledStove(wok);
            // Pending servings are frozen dishes outside the active pan.
            // Cool their empty vessel without reheating or consuming them.
            if (binding.Servings.Count != 0) pan.Heat = HeatLevel.Off;
            NightOutcome outcome;
            if (Basket(wok) is { } basket)
            {
                if (!woks.TryGetValue(basket,out var upper) || upper.Unreadable)
                {
                    pan.Heat=HeatLevel.Off;
                    outcome=pan.SettleNight(night);
                }
                else
                {
                    var stagedBasket=StagePan(upper.Pan);
                    bool settled=pan.LastSettledNight>=night;
                    pan.SteamNight(stagedBasket,night);
                    upper.Pan=stagedBasket;
                    outcome=settled?NightOutcome.AlreadySettled:pan.IngredientCount>binding.Pan.IngredientCount
                        ? NightOutcome.SoupBase : NightOutcome.Unchanged;
                }
            }
            else outcome = pan.SettleNight(night);
            if (stove != null)
                stove.ModifyTag(HeatTag, tag => tag.Enable().SetInt(0), false);
            if (outcome is NightOutcome.Broth or NightOutcome.SoupBase)
            {
                // Native replacement may detach or destroy actual inventory items.
                // Re-evaluate ownership after a replacement or failed rollback.
                inventoryChanged = true;
                var soupBase = outcome == NightOutcome.SoupBase ? pan.Ingredients.SingleOrDefault(i=>i.Name=="汤底" && i.Frame==null) : null;
                var keepFrames=pan.Ingredients.Where(i=>i.Frame!=null).Select(i=>(int)i.Slot+1).ToHashSet();
                if (!TryReplaceNativeParts(wok, binding, soupBase,keepFrames))
                {
                    // The item transfer was rolled back. Preserve those
                    // contents and let the original pot cool without boiling.
                    if (binding.Unreadable) continue;
                    pan = StagePan(binding.Pan);
                    pan.Heat = HeatLevel.Off;
                    outcome = pan.SettleNight(night);
                }
            }
            binding.Pan = pan;
            Save(wok, pan);
            log?.Log($"[COOKING_NIGHT] day={night} pot={wok.identifier} mounted={stove!=null} " +
                $"outcome={outcome} body={before:0.#}->{pan.BodyTemperatureCelsius:0.#}C " +
                $"water={pan.WaterMicroliters}uL pending={binding.Servings.Count}");
        }
        foreach (var stove in inventoryChanged ? OwnedItems().Where(item => item.identifier == StoveId) : burners)
        {
            stove.ModifyTag(HeatTag, tag => tag.Enable().SetInt(0), false);
#if COOKING_WALL
            WallPreview.HeatChanged(stove, false);
#endif
        }
    }
}
