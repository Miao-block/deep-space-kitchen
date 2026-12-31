namespace ProbablyStolenCooking.Core;

// WaterMicroliters counts the entire non-fat phase. Only the residual water
// can evaporate. Native integer units are conserved independently of flavor.
public sealed partial class Pan
{
    private Dictionary<string,long> solutes = new();
    public IReadOnlyDictionary<string,long> NativeSolutes => solutes;
    private long FreeWater => WaterMicroliters - solutes.Values.Sum();

    internal static Dictionary<string,long> ValidateSolutes(IReadOnlyDictionary<string,long> parts, long volume)
    {
        if (parts == null || parts.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Key is "water" or "fat" ||
            x.Value <= 0) || parts.Values.Sum() > volume)
            throw new ArgumentException("Invalid native liquid components.");
        return parts.ToDictionary(x => x.Key, x => x.Value);
    }

    private void MergeSolutes(IReadOnlyDictionary<string,long> parts)
    {
        foreach (var pair in parts)
            solutes[pair.Key] = checked(solutes.GetValueOrDefault(pair.Key) + pair.Value);
    }

    private static Dictionary<string,long> DrawSolutes(Dictionary<string,long> source, long volume, long amount)
    {
        var result = new Dictionary<string,long>();
        if (amount == 0 || source.Count == 0) return result;
        long cumulative = 0, drawn = 0;
        foreach (var pair in source.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray())
        {
            cumulative += pair.Value;
            long target = (long)decimal.Round((decimal)cumulative * amount / volume, 0, MidpointRounding.AwayFromZero);
            long transfer = target - drawn;
            drawn = target;
            if (transfer == 0) continue;
            result.Add(pair.Key, transfer);
            if (transfer == pair.Value) source.Remove(pair.Key);
            else source[pair.Key] -= transfer;
        }
        return result;
    }
}
