using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal class VesselLedger
{
    public long Volume { get; set; }
    public int[]? NativeParts { get; set; }
    public Dictionary<string, decimal> Tastes { get; set; } = new();
    public Dictionary<string, decimal> Tags { get; set; } = new();
    public Dictionary<string, decimal> Effects { get; set; } = new();
    public decimal Cost { get; set; }
    public int Calories { get; set; }
    public string[] Sources { get; set; } = Array.Empty<string>();
    public string[] Processing { get; set; } = Array.Empty<string>();
    public bool Irradiated { get; set; }
    public MaterialState Material { get; set; } = new();

    internal PortionContents Share(decimal fraction,long oil=0,long takeOil=0) =>
        ShareAmounts(n=>n*fraction,oil,takeOil);

    // Use the same measured volume as the mixer. Multiplying by an already
    // rounded fraction changes exact recipe boundaries across repeated pours.
    internal LiquidPortion DrinkShare(long amount,long oil,long takeOil,double temperature)
    {
        decimal Take(decimal n)=>amount==Volume ? n : n*amount/Volume;
        var part=ShareAmounts(Take,oil,takeOil);
        if(amount<Volume && part.Material.DrinkWeights.Count>0)
        {
            part.Material.ServingLot??=Guid.NewGuid().ToString("N");
            part.Material.Pour=PourOffset.Split(Material,Cost,part.Material,part.Cost).taken;
        }
        return new LiquidPortion(amount-takeOil,takeOil,temperature,temperature,
            TakeAmounts(Tastes,Take),part);
    }

    private static Dictionary<string,decimal> TakeAmounts(Dictionary<string,decimal> source,Func<decimal,decimal> take) =>
        source.Where(p=>take(p.Value)!=0).ToDictionary(p=>p.Key,p=>take(p.Value));

    private PortionContents ShareAmounts(Func<decimal,decimal> take,long oil,long takeOil)
    {
        var tags=TakeAmounts(Tags,take);
        var part=Material.Map(take);
        part.Pour=Material.Pour;
        IngredientOrigin.SplitOil(Material,part,oil,0,takeOil,Tags,tags);
        decimal cost=oil>0?take(Cost-Material.OilCost)+part.OilCost:take(Cost);
        var portion = new PortionContents(tags,TakeAmounts(Effects,take),
            cost,(int)take(Calories),Sources,Irradiated,Processing,part);
        portion.Material.ValueLimit = decimal.Floor(portion.Material.ValueLimit);
        return portion;
    }

    internal PortionContents ShareLiquid(long water, long oil, long takeWater, long takeOil) =>
        Soup.Share(new PortionContents(Tags, Effects, Cost, Calories, Sources, Irradiated, Processing, Material),
            water, oil, takeWater, takeOil);

    // Only the unbound background flavor follows the total volume. Salt in
    // broth and aromatics in oil follow the phases that actually left.
    internal Dictionary<string,decimal> TasteShare(PortionContents contents,decimal fraction)
    {
        var result=Pan.ScaleAmounts(Tastes,fraction);
        if(Material.AppliedTaste==null)return result;
        foreach(var p in Material.AppliedTaste)
        {
            decimal available=Tastes.GetValueOrDefault(p.Key);
            decimal carried=contents.Material.AppliedTaste?.GetValueOrDefault(p.Key)??0;
            decimal value=Math.Min(available,Math.Max(0,available-p.Value)*fraction+carried);
            if(value>0)result[p.Key]=value;
            else result.Remove(p.Key);
        }
        return result;
    }

    internal void Consume(long amount, IReadOnlyDictionary<string, decimal> tastes, PortionContents contents)
    {
        Material.ServingLot??=contents.Material.ServingLot;
        Material.Pour=amount<Volume && contents.Material.DrinkWeights.Count>0
            ?PourOffset.Split(Material,Cost,contents.Material,contents.Cost).left:null;
        Volume = Math.Max(0, Volume - amount);
        foreach (var pair in tastes)
            Tastes[pair.Key] -= pair.Value;
        foreach (var pair in contents.Tags)
            Tags[pair.Key] -= pair.Value;
        foreach (var pair in contents.Effects)
            Effects[pair.Key] -= pair.Value;
        foreach (var pair in contents.Material.IngredientAmountsById)
            Material.IngredientAmountsById[pair.Key] -= pair.Value;
        foreach (var pair in contents.Material.SourceAmounts)
            Material.SourceAmounts[pair.Key] -= pair.Value;
        if(contents.Material.SourceAmounts.Count>0)
            Sources=Sources.Where(key=>!contents.Material.SourceAmounts.ContainsKey(key) ||
                Material.SourceAmounts.GetValueOrDefault(key)>0).ToArray();
        foreach (var pair in contents.Material.SolidTags)
            Material.SolidTags[pair.Key] -= pair.Value;
        foreach (var pair in contents.Material.BoundLiquids)
            Material.BoundLiquids[pair.Key] -= pair.Value;
        foreach (var pair in contents.Material.DrinkWeights)
            Material.DrinkWeights[pair.Key] -= pair.Value;
        Cost -= contents.Cost;
        Material.DebitSoup(contents.Material);
        Material.CharcoalCost -= contents.Material.CharcoalCost;
        Material.ReheatedCost -= contents.Material.ReheatedCost;
        Material.ValueLimit -= contents.Material.ValueLimit;
        Calories -= contents.Calories;
    }

    internal void Receive(LiquidPortion amount)
    {
        var offset=PourOffset.Join(Material,Cost,amount.Contents.Material,amount.Cost);
        Volume += amount.TotalMicroliters;
        Core.Check.AddAmounts(Tastes, amount.Tastes);
        Core.Check.AddAmounts(Tags, amount.Tags);
        Core.Check.AddAmounts(Effects, amount.Effects);
        Material.Merge(amount.Contents.Material);
        Material.Pour=offset;
        Cost += amount.Cost;
        Calories = checked(Calories + amount.Calories);
        Sources = Sources.Concat(amount.Contents.Sources).Distinct().ToArray();
        Processing = Processing.Concat(amount.Contents.ProcessingHistory).Distinct().ToArray();
        Irradiated |= amount.Contents.WasIrradiated;
    }
}
