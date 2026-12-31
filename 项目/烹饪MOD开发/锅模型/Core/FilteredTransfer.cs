namespace ProbablyStolenCooking.Core;

public static class FilteredTransfer
{
    // Debit already carries the source's proportional ledger. Retain recipe
    // flavour by volume, and native flavour by the passage of its own solute.
    public static Dictionary<string,decimal> CreditTastes(
        IReadOnlyDictionary<string,decimal> debitedTastes, MaterialState debited,
        IReadOnlyDictionary<string,int> removed, IReadOnlyDictionary<string,int> received,
        MaterialState credited)
    {
        decimal fraction = (decimal)received.Values.Sum() / removed.Values.Sum();
        var extra = new Dictionary<string,decimal>(debitedTastes);
        var retained = new Dictionary<string,decimal>();
        credited.NativeTasteUl = null;
        if (debited.NativeTasteUl is { } provenance)
            foreach (var p in provenance)
            {
                int debit = removed.GetValueOrDefault(p.Key);
                if (debit <= 0 || p.Value <= 0 || !NativeLiquidProfiles.All.ContainsKey(p.Key)) continue;
                decimal passed = p.Value * received.GetValueOrDefault(p.Key) / debit;
                if (passed > 0) (credited.NativeTasteUl ??= new())[p.Key] = passed;
                foreach (var taste in NativeLiquidProfiles.Tastes(new Dictionary<string,int> { [p.Key] = 1000 }))
                {
                    decimal perUl = taste.Value / 1000m;
                    extra[taste.Key] = extra.GetValueOrDefault(taste.Key) - perUl * p.Value;
                    retained[taste.Key] = retained.GetValueOrDefault(taste.Key) + perUl * passed;
                }
            }
        foreach (var taste in extra)
        {
            // Historical or rounded records cannot establish more native taste
            // than was actually debited from this bottle.
            decimal value = Math.Min(debitedTastes.GetValueOrDefault(taste.Key),
                retained.GetValueOrDefault(taste.Key) + Math.Max(0,taste.Value) * fraction);
            if (value > 0) retained[taste.Key] = value;
            else retained.Remove(taste.Key);
        }
        return retained;
    }
}
