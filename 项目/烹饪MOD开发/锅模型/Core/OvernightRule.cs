using System.Security.Cryptography;
using System.Text;

namespace ProbablyStolenCooking.Core;

public readonly record struct KitchenPower
{
    public bool Known { get; }
    public bool StationBlackout { get; }
    public bool LocalBlackout { get; }
    public bool Powered => Known && !LocalBlackout;

    public KitchenPower(bool? stationBlackout, bool? affected) : this(stationBlackout, affected, true) { }

    public KitchenPower(bool? stationBlackout, bool? affected, bool? storePowered)
    {
        Known = stationBlackout.HasValue && affected.HasValue && storePowered.HasValue;
        StationBlackout = Known && stationBlackout == true;
        LocalBlackout = Known && (storePowered == false || (StationBlackout && affected == true));
    }
}

// Only the day and this short, versioned kind travel with the original item.
// The signature binds the recipe to the existing ingredient ledger, including
// the native liquid composition. No duplicate portion, cost, or clock is saved.
public record struct OvernightStamp(int Day, string? Kind)
{
    public bool Pending => Kind?.StartsWith("1?", StringComparison.Ordinal) == true;

    public string? Recipe(string? ledger)
    {
        if (Day < 0 || Kind == null || Kind.Length < 4 || string.IsNullOrEmpty(ledger) ||
            !(Pending || Kind.StartsWith("1!", StringComparison.Ordinal))) return null;
        int end = Kind.LastIndexOf('.');
        if (end < 3 || Kind.Substring(end + 1) != Signature(ledger!)) return null;
        return Kind.Substring(2, end - 2);
    }

    public bool Ready(int day, string? registered, string? ledger) =>
        Pending && day > Day && !string.IsNullOrEmpty(registered) && Recipe(ledger) == registered;

    public OvernightStamp Leave(int day, bool inFridge, KitchenPower power, string? registered, string? ledger)
    {
        if (day < 0 || day == int.MaxValue || !inFridge || !power.Powered ||
            string.IsNullOrEmpty(registered) || string.IsNullOrEmpty(ledger)) return this;
        if (!Pending && Recipe(ledger) == registered) return this;
        return new OvernightStamp(day, "1?" + registered + "." + Signature(ledger!));
    }

    public OvernightStamp Take(int day, bool acceptedOutside, string? registered, string? ledger)
    {
        if (!Pending || !acceptedOutside) return this;
        // An early withdrawal or a replacement cannot earn yesterday's credit.
        return Ready(day, registered, ledger) ? new OvernightStamp(Day, "1!" + Kind!.Substring(2)) : default;
    }

    internal OvernightStamp OnSamePlate(string original,string updated,string? recipe)
    {
        if(Pending||string.IsNullOrEmpty(recipe)||string.IsNullOrEmpty(updated)||Recipe(original)!=recipe)
            return default;
        return new OvernightStamp(Day,"1!"+recipe+"."+Signature(updated));
    }

    private static string Signature(string ledger)
    {
        using var sha = SHA256.Create();
        return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(ledger)));
    }
}
