namespace ProbablyStolenCooking.Integration;

internal sealed class PanStoredPart
{
    public int Slot { get; set; }
    public string ItemId { get; set; } = "";
    public string Identity { get; set; } = "";
    public int Units { get; set; }

    internal static bool MatchesWithLid(IEnumerable<int> slots, PanStoredPart[] actual,
        PanStoredPart[]? saved, bool covered, string lidId, int lidSlot)
    {
        if (actual.Any(p => p.ItemId == lidId))
        {
            if (!covered || actual.Any(p => (p.ItemId == lidId) != (p.Slot == lidSlot))) return false;
            slots = slots.Append(lidSlot);
        }
        return Matches(slots, actual, saved);
    }

    internal static bool Matches(IEnumerable<int> modelSlots, PanStoredPart[] native, PanStoredPart[]? saved)
    {
        if (native.Any(part => part.Units != 1 || string.IsNullOrWhiteSpace(part.ItemId)) ||
            !modelSlots.OrderBy(slot => slot).SequenceEqual(native.Select(part => part.Slot).OrderBy(slot => slot)))
            return false;
        if (saved is null)
            return true;
        if (saved.Length != native.Length || saved.Any(part => part is null || part.Units != 1) ||
            native.Any(part => !Guid.TryParseExact(part.Identity, "N", out _)) ||
            native.Select(part => part.Identity).Distinct(StringComparer.Ordinal).Count() != native.Length)
            return false;
        return saved.OrderBy(part => part.Slot).Zip(native.OrderBy(part => part.Slot), (prior, current) =>
            prior.Slot == current.Slot && prior.ItemId == current.ItemId && prior.Identity == current.Identity).All(match => match);
    }
}
