namespace ProbablyStolenCooking.Core;

// Solid ingredients use the original item count. A cooking-oil lot uses
// 250 mL per item, and can only be credited against measured fat.
public static class IngredientOrigin
{
    public const string NativeOil="cooking_native_plant_oil";
    public const string SyntheticOil="cooking_test_oil";
    public const string Apple="cooking_earth_apple";
    public const string Nutrifruit="nutrifruit";
    public const int LotUl=250000;
    private static readonly (string Id,string Name)[] Oils={
        (NativeOil,"原生植物油"),(SyntheticOil,"合成植物油"),
        ("cooking_kelp_oil","藻油"),("cooking_fungus_oil","菌香油"),
        ("cooking_native_animal_oil","原生动物油"),("cooking_synthetic_animal_oil","合成动物油")
    };

    public static decimal Amount(FinishedPortion dish,string id)
    {
        if(dish.IsConsumed||dish.IsEmpty||id.Length==0)return 0;
        if(Oils.Any(o=>o.Id==id))return OilMicroliters(dish,id)/(decimal)LotUl;
        return Math.Max(0,dish.Contents.Material.IngredientAmountsById.GetValueOrDefault(id));
    }

    internal static bool Valid(MaterialState material,long oil)
    {
        if(material.IngredientAmountsById==null||oil<0)return false;
        foreach(var (id,_) in Oils)
        {
            var units=material.IngredientAmountsById.GetValueOrDefault(id);
            if(units<0||units>oil/(decimal)LotUl||units*LotUl!=decimal.Truncate(units*LotUl))return false;
            oil-=(long)(units*LotUl);
        }
        return true;
    }

    internal static long Verified(MaterialState material,long oil,string id)
    {
        if(oil<=0||!Valid(material,oil))return 0;
        long result=0;
        foreach(var (key,_) in Oils)
            if(id==""||key==id)result+=(long)(material.IngredientAmountsById.GetValueOrDefault(key)*LotUl);
        return result;
    }

    // A filling and the surrounding oil can have the same origin. Only the liquid
    // share is pourable. Retain all ingredient IDs in the complete serving.
    internal static MaterialState FreeOil(FinishedPortion dish) =>
        dish.SolidAmount>0 && dish.Contents.Material.BoundLiquids.GetValueOrDefault("fat")>0
            ? dish.LiquidContents.Material : dish.Contents.Material;

    public static long OilMicroliters(FinishedPortion dish,string id) =>
        dish.IsConsumed||dish.IsEmpty||string.IsNullOrEmpty(id)?0:Verified(FreeOil(dish),dish.OilMicroliters,id);

    public static long UnknownOilMicroliters(FinishedPortion dish) =>
        dish.IsConsumed||dish.IsEmpty?0:dish.OilMicroliters-Verified(FreeOil(dish),dish.OilMicroliters,"");

    // Split the measured interval [offset,offset+take) from each oil in
    // turn. Round down on the source side, leaving indivisible microliters
    // for later servings. All sources together can never exceed this interval.
    internal static void SplitOil(MaterialState source,MaterialState part,long total,long offset,long take,
        IReadOnlyDictionary<string,decimal> originalTags,Dictionary<string,decimal> tags,
        PortionContents? liquid=null,Func<decimal,decimal>? byFood=null)
    {
        if(offset<0||take<0||offset>total-take)throw new ArgumentOutOfRangeException(nameof(take));
        if(total==0)return;
        decimal Share(decimal value)
        {
            // Reserve decimal precision for the later addition of solid
            // and liquid costs. The last interval takes the exact balance.
            decimal To(long n)=>n==total?value:Math.Min(value,decimal.Round(value*n/total,12));
            return To(offset+take)-To(offset);
        }
        var free=liquid?.Material??source;
        decimal Held(decimal all,decimal pourable)=>byFood==null?0:byFood(all-pourable);
        part.OilCost=Share(free.OilCost)+Held(source.OilCost,free.OilCost);
        bool known=Valid(free,total);
        long remaining=total,start=offset,end=offset+take;
        foreach(var (id,label) in Oils)
        {
            decimal units=free.IngredientAmountsById.GetValueOrDefault(id);
            long origin=known?(long)(units*LotUl):0;
            long first=origin==0?0:(long)((decimal)origin*start/remaining);
            long last=origin==0?0:(long)((decimal)origin*end/remaining);
            decimal amount=(last-first)/(decimal)LotUl;
            decimal combined=amount+Held(source.IngredientAmountsById.GetValueOrDefault(id),units);
            if(combined>0)part.IngredientAmountsById[id]=combined;
            else part.IngredientAmountsById.Remove(id);
            // Old display labels can move, but must never mint an item ID.
            decimal Label(decimal value)=>known&&value>=units?amount+Share(value-units):Share(value);
            if(source.SourceAmounts.TryGetValue(label,out var named))
            {
                decimal available=free.SourceAmounts.GetValueOrDefault(label);
                part.SourceAmounts[label]=Label(available)+Held(named,available);
            }
            if(originalTags.TryGetValue(label,out var tagged))
            {
                decimal available=(liquid?.Tags??originalTags).GetValueOrDefault(label);
                tags[label]=Label(available)+Held(tagged,available);
            }
            start-=first;end-=last;remaining-=origin;
        }
        const string unmarked="未标来源油脂";
        if(source.SourceAmounts.TryGetValue(unmarked,out var raw))
        {
            decimal available=free.SourceAmounts.GetValueOrDefault(unmarked);
            part.SourceAmounts[unmarked]=Share(available)+Held(raw,available);
        }
    }

    internal static bool IsOilLabel(string label)=>label=="未标来源油脂"||Oils.Any(o=>o.Name==label);

    public static string OilLine(MaterialState material,long oil)
    {
        if(oil<=0)return "";
        var parts=new List<string>();
        foreach(var (id,label) in Oils)
        {
            long amount=Verified(material,oil,id);
            if(amount>0)parts.Add($"{label} {amount/1000m:0.###} mL");
        }
        long unknown=oil-Verified(material,oil,"");
        if(unknown>0)parts.Add($"来源不明 {unknown/1000m:0.###} mL");
        return "用油　"+string.Join(" · ",parts);
    }

    public static string ItemLine(FinishedPortion dish)
    {
        var parts=new List<string>();
        foreach(var (id,label) in new[]{(Apple,"Earth™苹果"),(Nutrifruit,"营养果"),
            ("cooking_meat_fungus","真肉菌"),("cooking_meat_brick","合成肉砖")})
        {
            var n=Amount(dish,id);
            if(n>0)parts.Add($"{label} ×{n:0.###}");
        }
        return parts.Count==0?"":"原料　"+string.Join(" · ",parts);
    }
}
