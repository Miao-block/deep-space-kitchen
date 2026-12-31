#if COOKING_WALL && COOKING_DINER
using System.Runtime.CompilerServices;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Only follow the actual spawned unit and the queued snapshots of its batch.
    // A shop copy, a merged stack or a new load cannot inherit these receipts.
    private static readonly ConditionalWeakTable<GameItem, string> processedUnits = new();
    private static readonly ConditionalWeakTable<FinishedPortionState, Tuple<string,string>> processedQueue = new();

    private static void ProcessLine(string scope, string stage, string fields) =>
        log?.Log($"[COOKING_PROCESS] stage={stage} day={StoreStation.GetDayCounter()} {scope}{fields}");

    private static void ProcessUnit(string stage, GameItem original, GameItem product,
        int before, int after, GameItem? bowl = null)
    {
        if (log == null) return;
        string scope = ServingScope();
        string via = bowl == null ? "" : $" bowl={bowl.uniqueId}";
        ProcessLine(scope, stage, $"source={original.uniqueId} item={original.identifier}{via} before={before} after={after} " +
            $"product={product.uniqueId} result={product.identifier}");
        if (product.uniqueId > 0 && product.unitCount == 1 && product.parentInventory != null)
            processedUnits.Add(product, scope);
    }

    static partial void TracePaste(GameItem bucket, GameItem portion, int before, GameItem? wok)
    {
        try
        {
            ProcessUnit("paste", bucket, portion, before, bucket.ReadTagInt(PasteRemaining));
            // Direct dispensing already completed its inner TryDrop before the
            // bucket debit. Mark the product only now, then report its placement.
            if (wok != null) TraceProcessedDrop(wok, portion);
        }
        catch (Exception) { /* Never undo a committed interaction for a log. */ }
    }

    static partial void TraceCargo(GameItem cargo, GameItem meat)
    {
        try { ProcessUnit("cargo", cargo, meat, 1, 0); }
        catch (Exception) { }
    }

    static partial void TraceSample(GameItem drum, GameItem bowl, int before, int after)
    {
        try
        {
            ProcessLine(ServingScope(), after < before ? "sample" : "return",
                $"source={drum.uniqueId} item={drum.identifier} bowl={bowl.uniqueId} before={before} after={after}");
        }
        catch (Exception) { }
    }

    static partial void TraceMix(GameItem input, GameItem bowl, int before, GameItem product)
    {
        try { ProcessUnit("mix", input, product, before, before - 1, bowl); }
        catch (Exception) { }
    }

    static partial void TraceProcessedDrop(GameItem wok, GameItem carried)
    {
        try
        {
            if (!processedUnits.TryGetValue(carried, out var scope) || scope != ServingScope() ||
                !woks.TryGetValue(wok, out var binding) || !ReferenceEquals(carried.parentInventory, binding.Storage)) return;
            ProcessLine(scope, "add", $"input={carried.uniqueId} item={carried.identifier} pot={wok.uniqueId}");
        }
        catch (Exception) { }
    }

    static partial void TraceProcessedRelease(GameItem wok, List<GameItem> removed,
        List<FinishedPortionState> issued, List<FinishedPortionState> pending, List<GameItem> outputs)
    {
        try
        {
            // Use the detached parts rather than the last item dropped. A cut
            // may have been recovered or moved to another pot before serving.
            string inputs;
            if (processedQueue.TryGetValue(issued[0], out var batch))
            {
                if (batch.Item1 != ServingScope()) return;
                inputs = batch.Item2;
            }
            else
            {
                List<int>? ids = null;
                foreach (var part in removed)
                    if (processedUnits.TryGetValue(part, out var scope) && scope == ServingScope())
                        (ids ??= new()).Add(part.uniqueId);
                if (ids == null) return;
                inputs = string.Join(",", ids);
                if (pending.Count != 0)
                {
                    batch = Tuple.Create(ServingScope(), inputs);
                    foreach (var portion in pending) processedQueue.Add(portion, batch);
                }
            }
            ProcessLine(ServingScope(), "release", $"pot={wok.uniqueId} inputs={inputs} " +
                $"outputs={string.Join(",", outputs.Select(o => o.uniqueId))} remaining={pending.Count}");
        }
        catch (Exception) { }
    }
}
#endif
