#if COOKING_WALL && COOKING_DINER
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Only queued portions retain the shared text. Never hold a pan, a native
    // item, or a second save-state graph alive for diagnostics.
    private sealed class HeatReceipt
    {
        internal readonly string Scope;
        internal readonly int Pot, Batch;
        internal readonly string Readings;

        internal HeatReceipt(string scope, int pot, int batch, Pan pan, List<GameItem> removed)
        {
            Scope = scope;
            Pot = pot;
            Batch = batch;

            // PartTag uses stable ingredient letters (+1) and seasoning numbers
            // (negative), independent of the current order after stirring.
            var parts = removed.ToDictionary(part => part.ReadTagInt(PartTag));
            object Read(int key, string slot, string name, ThermalState heat, bool tracks)
            {
                parts.TryGetValue(key, out var part);
                return new
                {
                    slot, input = part?.uniqueId, item = part?.identifier, name,
                    temp_c = Math.Round(heat.TemperatureCelsius, 3),
                    peak_c = Math.Round(heat.PeakTemperatureCelsius, 3),
                    maturity = tracks ? Math.Round(heat.Maturity, 3) : (double?)null,
                    charring = tracks ? Math.Round(heat.Charring, 3) : (double?)null
                };
            }

            Readings = JsonConvert.SerializeObject(new
            {
                solids = pan.Ingredients.Select(s => Read((int)s.Slot + 1, s.Slot.ToString(), s.Name, s.Thermal, true)),
                seasonings = pan.Seasonings.Select(s => Read(-s.Slot, s.Slot.ToString(), s.Name, s.Thermal, s.TracksDoneness))
            }, Formatting.None);
        }
    }

    private static readonly ConditionalWeakTable<FinishedPortionState, HeatReceipt> servingHeat = new();

    static partial void TraceServingHeat(GameItem wok, Pan? finishedPan, List<GameItem> removed,
        List<FinishedPortionState> issued, List<FinishedPortionState> pending, List<GameItem> outputs)
    {
        if (log == null) return;
        try
        {
            var scope = ServingScope();
            HeatReceipt? receipt;
            if (finishedPan != null)
            {
                receipt = new HeatReceipt(scope, wok.uniqueId, outputs[0].uniqueId, finishedPan, removed);
                foreach (var portion in pending) servingHeat.Add(portion, receipt);
            }
            else if (!servingHeat.TryGetValue(issued[0], out receipt) || receipt.Scope != scope ||
                receipt.Pot != wok.uniqueId || issued.Any(p => !servingHeat.TryGetValue(p, out var match) ||
                    !ReferenceEquals(match, receipt)))
            {
                // A restored queue has no per-slot readings in the save file.
                // Report that fact, never the now-empty pan or reheated food.
                receipt = null;
            }
            string sample = receipt == null ? "unavailable" : finishedPan == null ? "queued" : "finish";
            string ids = string.Join(",", outputs.Select(o => o.uniqueId));
            log.Log($"[COOKING_HEAT] day={StoreStation.GetDayCounter()} {scope}pot={wok.uniqueId} " +
                $"batch={receipt?.Batch.ToString() ?? "-"} outputs={ids} remaining={pending.Count} " +
                $"sample={sample} readings={receipt?.Readings ?? "null"}");
        }
        catch (Exception) { /* A receipt failure cannot undo a committed serving. */ }
    }
}
#endif
