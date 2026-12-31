using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

#if COOKING_WALL && COOKING_DINER
internal static partial class WallPreview
{
    // Load creates a new wall even when the game reuses the PlayerStore.
    // Turning, buying fixtures and sleeping leave this object in place.
    internal static object ServingLoadIdentity => wall;
}
#endif

internal static partial class CookingGameplay
{
#if COOKING_WALL && COOKING_DINER
    private sealed class ServingLogScope
    {
        internal object? Load;
        internal int Slot;
        internal uint Run;
        internal string Fields = "";
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlayerStore,ServingLogScope>
        servingLogScopes = new();
#endif

    private static string ServingScope()
    {
#if COOKING_WALL && COOKING_DINER
        if (PlayerStore.HasInstance)
        {
            var store = PlayerStore.Instance;
            var scope = servingLogScopes.GetValue(store, _ => new ServingLogScope());
            var load = WallPreview.ServingLoadIdentity;
            uint run = VisitSeed(store);
            int slot = store.saveSlotId;
            if (scope.Slot != slot || scope.Run != run || !ReferenceEquals(scope.Load, load))
            {
                // Local diagnostic nonce only. No runID, save writes or draws from game RNG.
                string session = Guid.NewGuid().ToString("N").ToUpperInvariant();
                scope.Fields = $"slot={slot} run={run:X8} session={session} ";
                scope.Slot = slot;
                scope.Run = run;
                scope.Load = load;
            }
            return scope.Fields;
        }
#endif
        return "";
    }

    // Intermediate fields are whitespace-delimited. The final ingredients field
    // remains an ordinary JSON array for existing receipt readers.
    private static string ReceiptArray(IEnumerable<string> names)
    {
        string json = JsonConvert.SerializeObject(names.ToArray(), Formatting.None);
        if (!json.Any(char.IsWhiteSpace)) return json;
        var text = new System.Text.StringBuilder(json.Length);
        foreach (char c in json)
            if (char.IsWhiteSpace(c)) text.Append("\\u").Append(((int)c).ToString("X4"));
            else text.Append(c);
        return text.ToString();
    }

    private static string ServingEvidence(GameItem item, FinishedPortionState portion, string[] solids)
    {
        // The name of a butcher's cut can be identical to an ordinary cut.
        // Never infer flesh from source history, broth tags or a display name.
        var tags = solids.Length == 0 ? null : portion.Material?.SolidTags;
        decimal Solid(string key) => tags != null && tags.TryGetValue(key, out var n) ? n : 0;
        var origins = new List<string>();
        if (Solid("人肉") > 0) origins.Add("human");
        if (Solid("肉源不明") > 0) origins.Add("unknown");
        if (Solid("鱼肉") > 0) origins.Add("fish");
        if (Solid("鼠肉") > 0) origins.Add("rat");
        if (Math.Max(Solid("动物来源"), Solid("动物肉")) > Solid("鱼肉")) origins.Add("animal");
        if (origins.Count == 0) origins.Add(Solid("肉") > 0 ? "other" : "none");

        var flavors = new List<string>();
        if (portion.Tags.GetValueOrDefault("人肉味") > 0) flavors.Add("human");
        if (portion.Tags.GetValueOrDefault("鼠肉味") > 0) flavors.Add("rat");
        if (portion.Tags.GetValueOrDefault("肉味") > 0) flavors.Add("meat");
        if (flavors.Count == 0) flavors.Add("none");

        // Only one serving inherits physical objects. A recovered bottle leaves
        // a taste but must not be counted as an object or as a dose of water.
        string objects = mealStorage.TryGetValue(item, out var grid) && grid.childItems.Count > 0
            ? ReceiptArray(grid.childItems.Select(child => child.identifier)) : "[]";
        var residue = portion.Tags.Where(p => p.Value > 0 && Pan.IsResidue(p.Key)).Select(p => p.Key);
        return $"solid_meat={string.Join(",", origins)} meat_taste={string.Join(",", flavors)} " +
            $"solid_names={ReceiptArray(solids)} objects={objects} residue={ReceiptArray(residue)}";
    }

    // The native item id joins these events without storing anything on the item.
    // Use the serving snapshot, including queued portions and the sources of broth
    // and reheated meals. Never inspect the now empty pan or unseal the product.
    static partial void TraceReleasedPortion(GameItem item, FinishedPortionState portion)
    {
        if (log == null) return;
        try
        {
            IEnumerable<string> names = portion.Ingredients.Concat(portion.Sources);
            if (portion.Material != null)
                names = names.Concat(portion.Material.SourceAmounts.Where(p => p.Value > 0).Select(p => p.Key));
            var solids = portion.Preparation.Where(p => p.Amount > 0).Select(p => p.Name).Distinct(StringComparer.Ordinal).ToArray();
            var ingredients = JsonConvert.SerializeObject(names.Concat(solids).Distinct(StringComparer.Ordinal).ToArray(), Formatting.None);
            string evidence = ServingEvidence(item, portion, solids);
            log.Log($"[COOKING_PORTION] stage=made uniqueId={item.uniqueId} item={item.identifier} day={StoreStation.GetDayCounter()} " +
                $"{ServingScope()}water_uL={portion.WaterMicroliters} oil_uL={portion.OilMicroliters} score={portion.Score} {evidence} ingredients={ingredients}");
        }
        catch (Exception) { /* Diagnostic failures must not turn a committed release into a failed interaction. */ }
    }

#if COOKING_DINER
    static partial void TraceServingSale(GameItem item, bool diner) =>
        WriteSaleReceipt(item, diner ? "diner" : "counter");

    private static void WriteSaleReceipt(GameItem item, string via)
    {
        try
        {
            log?.Log($"[COOKING_PORTION] stage=sold uniqueId={item.uniqueId} item={item.identifier} day={StoreStation.GetDayCounter()} {ServingScope()}via={via}");
        }
        catch (Exception) { /* The cashier has already settled the sale. */ }
    }

#if COOKING_WALL
    // BarterOffer selects only the matching items, then uses OnItemsSold instead
    // of SellItem. Inspect the committed ledger after both counters have settled.
    [HarmonyLib.HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.AcceptBarter))]
    private static class BarterReceipts
    {
        private sealed class Pending
        {
            internal readonly StoreClient Buyer;
            internal readonly List<SoldItem> Ledger;
            internal readonly int Start;
            internal readonly GameItem[] Candidates;

            internal Pending(StoreClient buyer, List<SoldItem> ledger, GameItem[] candidates)
            {
                Buyer=buyer; Ledger=ledger; Start=ledger.Count; Candidates=candidates;
            }
        }

        private static void Prefix(PlayerStore __instance, out Pending? __state)
        {
            __state=null;
            try
            {
                if (log==null || !PlayerStore.HasInstance || !ReferenceEquals(__instance,PlayerStore.Instance)
                    || __instance.soldItemsTracker==null || EmporiumEntry.Instance==null) return;
                var buyer=AtCounter();
                if (buyer?.barterOffer==null || buyer.barterOffer.isFreeReward || buyer.isBusinessComplete) return;
                var dishes=EmporiumEntry.Instance.GetOwnedItemsBack()
                    .Where(item=>item.uniqueId>0 && IsFinishedFood(item)).ToArray();
                if (dishes.Length>0) __state=new Pending(buyer,__instance.soldItemsTracker,dishes);
            }
            catch (Exception) { /* No diagnostics may block the exchange. */ }
        }

        private static void Postfix(PlayerStore __instance, Pending? __state)
        {
            try
            {
                if (__state==null || !__state.Buyer.isBusinessComplete || !PlayerStore.HasInstance
                    || !ReferenceEquals(__instance,PlayerStore.Instance)
                    || !ReferenceEquals(__state.Ledger,__instance.soldItemsTracker)) return;
                var sold=EmporiumEntry.Instance?.soldElement;
                if (sold==null) return;
                foreach (var item in __state.Candidates)
                {
                    // TrackItem can append even after a failed transfer into the sold bag.
                    if (!ReferenceEquals(item.parentInventory,sold) || !sold.childItems.Contains(item)) continue;
                    for (int i=__state.Start; i<__state.Ledger.Count; i++)
                    {
                        var record=__state.Ledger[i];
                        if (record.itemUniqueId!=item.uniqueId || record.itemId!=item.identifier
                            || record.clientId!=__state.Buyer.identifier) continue;
                        WriteSaleReceipt(item,"barter");
                        break;
                    }
                }
            }
            catch (Exception) { /* Only observe completed barter. */ }
        }
    }
#endif
#endif
}
