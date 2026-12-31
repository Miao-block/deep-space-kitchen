namespace ProbablyStolenCooking.Core;

public sealed partial class Pan
{
    // Keep physical objects out of the seasoning list. A recoverable item has
    // no calories, source cost, taste weight or ability to create a serving.
    private readonly Dictionary<int,string> looseItems = new();
    private readonly HashSet<int> oreSlots = new();
    private bool foreignTrace;
    private readonly HashSet<string> residues = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<int,string> LooseItems => new System.Collections.ObjectModel.ReadOnlyDictionary<int,string>(looseItems);
    public int UsedSeasoningSlots => seasonings.Count + looseItems.Count + StarterSlots;
    public IReadOnlyList<string> Residues => residues.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    public static bool IsLooseSlot(int slot) => slot is <= -101 and >= -108;
    public static bool IsResidue(string tag) => tag is
        "塑料味" or "胶皮味" or "铁锈味" or "碎玻璃味" or "杂物味" or "纸浆味" or
        "消毒药水味" or "硝烟枪油味" or "电路焦糊味" or "机油铁锈味" or "油墨纸浆味" or "刺鼻化学味";
    public int AddLooseItem(string trace, string? itemId = null)
    {
        if (IsCovered || !IsResidue(trace) || UsedSeasoningSlots>=SeasoningCapacity) return 0;
        int slot=-101;
        while (looseItems.ContainsKey(slot)) slot--;
        Changed();
        looseItems.Add(slot,trace);
        residues.Add(trace);
        if (itemId == "common_ore" && trace == "铁锈味") oreSlots.Add(slot);
        else foreignTrace = true;
        return slot;
    }
    public bool TakeLooseItem(int slot)
    {
        // Retrieving the object leaves a trace on the pan, even when dry.
        // Serving a batch or transferring its last contents clears it normally.
        if (IsCovered || !looseItems.Remove(slot)) return false;
        oreSlots.Remove(slot);
        Changed();
        return true;
    }
    private void RestoreLooseItems(PanState state)
    {
        if (state.LooseItems==null || state.Residues==null || state.OreSlots == null ||
            state.OreSlots.Any(slot => state.LooseItems.GetValueOrDefault(slot) != "铁锈味") ||
            state.LooseItems.Count+seasonings.Count+StarterSlots>SeasoningCapacity ||
            state.Residues.Any(x=>!IsResidue(x)) ||
            state.LooseItems.Any(p=>!IsLooseSlot(p.Key) || !state.Residues.Contains(p.Value)))
            throw new ArgumentException("Invalid recoverable pan items.",nameof(state));
        foreach (var pair in state.LooseItems) looseItems.Add(pair.Key,pair.Value);
        residues.UnionWith(state.Residues);
        oreSlots.UnionWith(state.OreSlots);
        foreignTrace = state.ForeignTrace ?? state.Residues.Length != 0;
    }
    private void ClearTracesIfEmpty()
    {
        if (looseItems.Count==0 && LiquidMicroliters==0 && !CanFinish)
        {
            residues.Clear();
            foreignTrace = false;
        }
    }
    // Traces are presence markers, not additional points in the flavor pool.
    private PortionContents WithTraces(PortionContents contents)
    {
        if (residues.Count==0) return contents;
        var tags=new Dictionary<string,decimal>(contents.Tags);
        foreach(var name in residues) tags[name]=Math.Max(1m,tags.GetValueOrDefault(name));
        var material=contents.Material.Copy();
        material.ForeignTrace |= foreignTrace;
        return new PortionContents(tags,contents.Effects,contents.Cost,contents.Calories,contents.Sources,
            contents.WasIrradiated,contents.ProcessingHistory,material);
    }
}
