namespace ProbablyStolenCooking.Core;

// A single tray, not one reservoir per serving. Native parts are recorded at
// the last transfer. Evaporation never rounds the same impurity on every tick.
public sealed partial class OvenCycle
{
    public const int BathCapacity=100000;
    public int BathWater {get;set;}
    public double BathTemperature {get;set;}=20;
    public decimal BathCost {get;set;}
    public bool BathRaised {get;set;}
    public Dictionary<string,int>? BathContents {get;set;}
    public bool ShouldSerializeBathWater()=>BathWater>0;
    public bool ShouldSerializeBathTemperature()=>BathWater>0;
    public bool ShouldSerializeBathCost()=>BathWater>0;
    public bool ShouldSerializeBathRaised()=>BathRaised;
    public bool ShouldSerializeBathContents()=>BathContents!=null;

    internal static bool PlainWater(IReadOnlyDictionary<string,int> parts)
    {
        long total=0;
        foreach(var p in parts)
        {
            if(p.Value<0 || (p.Value>0 && p.Key!="water" &&
                (!NativeLiquidProfiles.All.TryGetValue(p.Key,out var profile)||profile.Category!="杂质")))return false;
            total+=p.Value;
        }
        return total>0 && 2L*parts.GetValueOrDefault("water")>=total;
    }

    private static readonly decimal PureWaterPrice=DrinkBatch.RawWaterCost(new Dictionary<string,long>{{"water",1000000}});
    internal static decimal WaterLimit(long amount)=>amount*PureWaterPrice/1000000m;
    internal static decimal WaterDebit(decimal total,long volume,int amount)
    {
        // The cap applies independently on both sides of a transfer. Keep the
        // last decimal place on whichever side can still hold it.
        if(amount==volume)return total;
        return Math.Clamp(total*amount/volume,Math.Max(0,total-WaterLimit(volume-amount)),
            Math.Min(total,WaterLimit(amount)));
    }

    internal bool ValidBath()
    {
        if(BathWater==0)return BathContents==null && !BathRaised && BathCost==0;
        if(BathWater is <0 or >BathCapacity || BathCost<0 || BathCost>WaterLimit(BathWater) ||
            !(BathTemperature is >=0 and <=100) || BathRaised&&Tray==null ||
            BathContents==null || !PlainWater(BathContents))return false;
        long source=BathContents.Values.Sum(n=>(long)n);
        return source>=BathWater && source<=BathCapacity;
    }

    // Cumulative integer shares give exactly the intended microlitres even
    // when the source contains several trace components. No isolated rounding.
    private static Dictionary<string,int> Portion(Dictionary<string,int> source,int amount)
    {
        var taken=new Dictionary<string,int>();
        long total=source.Values.Sum(n=>(long)n),sum=0;
        int prior=0;
        foreach(var p in source.OrderBy(p=>p.Key=="water"?0:1).ThenBy(p=>p.Key,StringComparer.Ordinal))
        {
            sum+=p.Value;
            int cursor=(int)((sum*amount+total/2)/total);
            if(cursor>prior)taken[p.Key]=cursor-prior;
            prior=cursor;
        }
        return taken;
    }

    public bool FillBath(Dictionary<string,int> parts,double temperature,decimal cost)
    {
        if(!Open||Running||Tray==null||cost<0||!PlainWater(parts)||!ValidBath()||
            double.IsNaN(temperature)||double.IsInfinity(temperature))return false;
        long amount=parts.Values.Sum(n=>(long)n);
        if(amount>BathCapacity-BathWater || cost>WaterLimit(amount))return false;
        var next=BathWater==0?new Dictionary<string,int>():Portion(BathContents!,BathWater);
        foreach(var p in parts)if(p.Value>0)next[p.Key]=next.GetValueOrDefault(p.Key)+p.Value;
        BathContents=next;
        BathTemperature=(BathTemperature*BathWater+Math.Clamp(temperature,0,100)*amount)/(BathWater+amount);
        BathCost+=cost;
        BathWater+=(int)amount;
        BathRaised=true;
        return true;
    }

    public Dictionary<string,int>? TakeBath(int amount,out decimal cost)
    {
        cost=0;
        if(!Open||Running||amount<=0||amount>BathWater||!ValidBath())return null;
        var current=Portion(BathContents!,BathWater);
        var left=Portion(current,BathWater-amount);
        foreach(var p in left)current[p.Key]-=p.Value;
        var before=BathCost;
        ReleaseBathWater(amount);
        if(BathWater>0)BathContents=left;
        cost=before-BathCost;
        return current;
    }

    private void ReleaseBathWater(int amount)
    {
        if(amount<=0)return;
        BathCost-=WaterDebit(BathCost,BathWater,amount);
        BathWater-=amount;
        if(BathWater>0)return;
        BathContents=null;BathTemperature=20;BathRaised=false;
    }

    public void RestBath()
    {
        if(BathWater>0)BathTemperature=ThermalProfile.Approach(BathTemperature,20,Open?.033:.016,1);
    }
}
