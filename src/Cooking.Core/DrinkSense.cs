namespace ProbablyStolenCooking.Core;

// Count the liquid phase, not the native bottle's display name. Sugar, protein,
// dissolved minerals, fruit and suspended material remain in the aqueous phase.
public static class DrinkSense
{
    public static (int Min,int Max) Limits(long volume,long oil,IReadOnlyDictionary<string,long> parts)
    {
        long other=oil;
        foreach(var p in parts)
            if (p.Key=="alcohol" || NativeLiquidProfiles.All.TryGetValue(p.Key,out var profile) &&
                profile.Category is "工业" or "危险")
                other+=p.Value;
        return other>volume/2 ? (-30,150) : (4,95);
    }

    // Calculate perception on demand. The actual liquid, transfer ledger and
    // native flavour amounts remain intact through repeated pours and cooking.
    internal static IReadOnlyDictionary<string,decimal> Flavor(IReadOnlyDictionary<string,decimal> raw,
        IReadOnlyDictionary<string,long> parts,IReadOnlyDictionary<string,decimal> weights)
    {
        var result=new Dictionary<string,decimal>(raw);
        void Add(string key,decimal value)
        {
            if(value==0)return;
            var n=result.GetValueOrDefault(key)+value;
            if(n<=0)result.Remove(key);
            else result[key]=n;
        }
        foreach(var p in parts)
        {
            if (p.Value<=0 || !NativeLiquidProfiles.All.TryGetValue(p.Key,out var profile) ||
                profile.Category!="杂质")continue;
            decimal ml=p.Value/1000m;
            Add("下层区水味",-ml*NativeLiquidProfiles.DistrictWaterUnitsPerMl*2/3);
            if(p.Key=="microplastic")continue;
            Add(profile.Flavor,-ml*profile.Units*2/3);
            if(NativeLiquidProfiles.Notes.TryGetValue(p.Key,out var note))
                Add(note.Flavor,-ml*note.Units*2/3);
        }
        // Nutrient fruit has no native taste map. Only its pressed share contributes.
        var fruit=weights.GetValueOrDefault(DrinkBatch.FruitKey)/DrinkTuning.DefaultYield;
        var pulp=Math.Min(fruit,weights.GetValueOrDefault("营养果"));
        Add("果香",pulp);
        Add("甜味",pulp*.5m);
        return result;
    }
}
