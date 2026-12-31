namespace ProbablyStolenCooking.Core;

public static class StarterBroth
{
    internal const string Fish="留底鱼鲜", Fungus="留底菌鲜", Sour="留底发酵酸";
    public const string Pending="待回锅底汤", Used="已用底汤";
    public static string Name(IReadOnlyDictionary<string,decimal> tags)
    {
        decimal fish=tags.GetValueOrDefault(Fish)+tags.GetValueOrDefault("留底骨鲜"), fungus=tags.GetValueOrDefault(Fungus), sour=tags.GetValueOrDefault(Sour);
        if(Math.Max(fish,Math.Max(fungus,sour))<=0)return "";
        return fish>=fungus && fish>=sour?"鱼鲜底汤":fungus>=sour?"菌鲜底汤":"酸汤底";
    }
    internal static void Capture(Dictionary<string,decimal> tags, IReadOnlyDictionary<string,decimal> current,
        IEnumerable<IngredientPortion> ingredients,decimal boneTaste)
    {
        if(boneTaste>0)tags["留底骨鲜"]=boneTaste;
        foreach(string key in new[]{Fish,Fungus,Sour,Used})
            if(current.GetValueOrDefault(key)>0)tags[key]=current[key];
        foreach(var part in ingredients.Where(p=>!p.IsPrepared && p.Frame==null))
        {
            var ids=part.Contents.Material.IngredientAmountsById;
            void Add(string key, decimal value){if(value>0)tags[key]=tags.GetValueOrDefault(key)+value;}
            Add(Fish, Soup.FishMeat(part.Contents.Material));
            Add(Fungus,part.TagAmounts.GetValueOrDefault("菌类"));
            Add(Sour,ids.GetValueOrDefault("cooking_acid_grass"));
        }
    }
}

public sealed partial class Pan
{
    public int StarterSlots {get;private set;}
    internal bool CanReserveStarter => !IsCovered && StarterSlots==0 && looseItems.Count==0 &&
        broth.Tags.GetValueOrDefault(StarterBroth.Used)==0 && StarterBroth.Name(broth.Tags)!="";
    internal bool CanAddStarter(long volume)=>!IsCovered && volume>0 && volume<=LiquidCapacityMicroliters-LiquidMicroliters &&
        UsedSeasoningSlots<SeasoningCapacity;
    private PortionContents ContentsWithStarterHistory()
    {
        if (StarterSlots == 0 || broth.Tags.GetValueOrDefault(StarterBroth.Used) > 0) return broth;
        var tags = new Dictionary<string, decimal>(broth.Tags) { [StarterBroth.Used] = 1 };
        return new PortionContents(tags, broth.Effects, broth.Cost, broth.Calories, broth.Sources,
            broth.WasIrradiated, broth.ProcessingHistory, broth.Material);
    }
    internal void CountStarter()=>StarterSlots++;
}
