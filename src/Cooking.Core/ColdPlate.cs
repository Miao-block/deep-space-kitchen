namespace ProbablyStolenCooking.Core;

// Every occupied cell has three characters: silhouette, pigment, cut (0..6).
// Empty cells keep their index. A malformed or legacy skin never invalidates the meal.
internal static class ColdPlateArt
{
    internal static string Cell(string id, IngredientPortion piece, CutLevel cut)
    {
        bool Has(string tag) => piece.TagAmounts.ContainsKey(tag);
        if (piece.PreviousPreparation.Count == 1 &&
            piece.PreviousPreparation[0].IdentityTags?.Contains("淀粉根") == true)
            cut = piece.PreviousPreparation[0].Cut;
        string ink = id switch
        {
            "cooking_red_tomato" => "rR",
            "cooking_cucumber" => "rG",
            "cooking_leaf_cabbage" => "lG",
            "cooking_purple_lettuce" => "lP",
            "cooking_sour_pear" => "fY",
            "cooking_earth_apple" => "fR",
            "cooking_dream_fruit" => "fP",
            _ when piece.PreviousPreparation.Any(x => x.Dough != null) ||
                Has("面点") || Has("面条") || Has("面团") || Has("主食") => "dY",
            _ when Has("肉") || Has("肉类") || Has("鱼") => "mM",
            _ when Has("叶菜") => "lG",
            _ when Has("茄果") => "rR",
            _ when Has("水果") || Has("营养果") || Has("苹果") => "fY",
            _ => "xB"
        };
        return ink + (char)('0' + (int)cut);
    }

    internal static string[]? Copy(string[]? layout, string[]? cells)
    {
        if (layout is not { Length: 6 } || cells is not { Length: 6 }) return null;
        bool any = false;
        for (int i = 0; i < 6; i++)
        {
            string code = cells[i];
            if (string.IsNullOrEmpty(layout[i]))
            {
                if (!string.IsNullOrEmpty(code)) return null;
                continue;
            }
            if (code is not { Length: 3 } || !"rlfmdxb".Contains(code[0]) ||
                code[0]=='b' && code is not ("bY0" or "bR0") ||
                !"RGPYMB".Contains(code[1]) || code[2] is < '0' or > '6') return null;
            any = true;
        }
        return any ? cells.ToArray() : null;
    }
}

internal static class ColdRecipe
{
    internal const string Pudding = "pudding", Root = "acid-root";
    private const string Grass = "cooking_acid_grass";

    // A sealed curd is ready cold. It is not a second yogurt for the refrigerator.
    internal static bool CurdPlate(PortionContents contents, IEnumerable<CookedIngredientState> pieces)
    {
        if (!contents.Tags.ContainsKey("酸乳凝块") || contents.Material.ForeignTrace || contents.Material.DustUnits>0 ||
            contents.Tags.Keys.Any(t => Soup.IsRiskTag(t) || Pan.IsResidue(t) ||
                t is "肉" or "肉类" or "鱼" or "蛋" or "肉源不明") || contents.Effects.GetValueOrDefault("有毒")>0)
            return false;
        decimal curd=0;
        foreach(var piece in pieces)
        {
            if(piece.Charring>=25 || piece.Dough!=null || piece.Amount<=0 || piece.IdentityTags is not { } tags) return false;
            if(tags.Contains("酸乳凝块") && tags.Contains("植脂来源") && tags.Contains("发酵") && tags.Contains("乳制品"))
                curd+=piece.Amount;
            else if(!tags.Any(t => t is "水果" or "蔬菜" or "叶菜" or "茄果" or "营养果" or "苹果")) return false;
        }
        var ids=contents.Material.IngredientAmountsById;
        return curd>0 && ids.GetValueOrDefault(PreserveBatch.Yogurt)>=curd && ids.GetValueOrDefault(PreserveBatch.MilkPowder)>=curd;
    }

    internal static bool CurdPlate(FinishedPortion food) => food.ColdLayout is {Length:6} && !food.IsEmpty &&
        !food.IsConsumed && !food.IsDrink && !food.IsCharcoal && food.LooseItems.Count==0 &&
        food.WaterMicroliters==0 && food.OilMicroliters==0 && CurdPlate(food.Contents,food.Preparation);

    // Verify both actual identities and each solid's preparation. A trace of
    // flavour, a renamed plate or a ready-looking but raw filling cannot qualify.
    internal static string? Recipe(PortionContents contents,IReadOnlyList<CookedIngredientState> pieces)=>
        BaseRecipe(contents,pieces,1m);

    private static string? BaseRecipe(PortionContents contents,IReadOnlyList<CookedIngredientState> pieces,decimal fraction)
    {
        var amounts = contents.Material.IngredientAmountsById;
        if (contents.Material.ForeignTrace || contents.Material.DustUnits > 0 ||
            contents.Tags.Keys.Any(t => Soup.IsRiskTag(t) || Pan.IsResidue(t) ||
                t is "肉" or "肉类" or "鱼" or "蛋" or "肉源不明") || contents.Effects.GetValueOrDefault("有毒") > 0 ||
            pieces.Any(p => p.Charring >= 25 || p.Dough != null || p.Amount <= 0 || p.IdentityTags == null)) return null;

        decimal total = pieces.Sum(p => p.Amount);
        bool Main(string id) => amounts.GetValueOrDefault(id) >= total / 4m;
        bool Part(CookedIngredientState piece, string tag) => piece.IdentityTags!.Contains(tag);
        if (total < 2*fraction) return null;
        if (amounts.Count == 3 && Main("cooking_sugar_pod") && Main("cooking_pectin_jam") &&
            Main("cooking_space_yogurt") && pieces.All(p => Part(p,"荚果") || Part(p,"果制品") || Part(p,"乳制品")))
            return Pudding;
        if (fraction==1 && amounts.Count == 2 && Main(Grass) && Main("cooking_starch_root") &&
            pieces.Any(p => Part(p,"淀粉根")) && pieces.All(p => Part(p,"淀粉根")
                ? p.Cut == CutLevel.RoughChopped && p.Maturity >= 95 : Part(p,"草本")))
            return Root;
        return null;
    }

    internal static string? Recipe(FinishedPortion portion) =>
        portion.ColdLayout is {Length:6} && !portion.IsEmpty && !portion.IsConsumed &&
        !portion.IsCharcoal && !portion.IsDrink && portion.LooseItems.Count == 0 &&
        portion.WaterMicroliters == 0 && portion.OilMicroliters == 0
            ? DecoratedBase(portion)??BaseRecipe(portion.Contents,portion.Preparation,
                (portion.DessertCut?.Count??4)/4m) : null;

    // Only a completed, verified dessert can retain its setting after the
    // surface is dressed. Pressed fruit is not a fourth base ingredient.
    private static string? DecoratedBase(FinishedPortion portion)
    {
        if(!portion.DressedPudding||portion.ColdDressing!="drizzle"||
           !portion.ProcessingHistory.Contains("淋果酱")||portion.Contents.Material.ForeignTrace||
           portion.Contents.Material.DustUnits>0||portion.Effects.GetValueOrDefault("有毒")>0||
           portion.Tags.Keys.Any(t=>Soup.IsRiskTag(t)||Pan.IsResidue(t)||t is "肉" or "肉类" or "蛋" or "鱼"))return null;
        var ids=portion.Contents.Material.IngredientAmountsById;
        return ids.GetValueOrDefault("cooking_sugar_pod")>0 && ids.GetValueOrDefault("cooking_pectin_jam")>0 &&
            ids.GetValueOrDefault("cooking_space_yogurt")>0 ? Pudding:null;
    }

    // Only apply the outstanding fraction when an already-rested portion is
    // cut up and assembled again. Preserve the original score and price.
    internal static void AddAcidity(FinishedPortionState state)
    {
        if (state.Material is not { } material) return;
        decimal target = 1.5m * material.IngredientAmountsById.GetValueOrDefault(Grass);
        decimal extra = target - material.RestedAcidity;
        if (extra <= 0) return;
        state.Tastes["酸味"] = state.Tastes.GetValueOrDefault("酸味") + extra;
        material.RestedAcidity = target;
    }
}

public sealed partial class Pan
{
    // Use a disposable serving workspace. A cold cut never simulates a heat tick.
    public FinishedPortion? FinishCold(string[] layout,double plateCelsius=20,string[]? artwork=null) =>
        FinishCold(layout,plateCelsius,artwork,out _);

    internal FinishedPortion? FinishCold(string[] layout,double plateCelsius,string[]? artwork,out bool chilled)
    {
        chilled=false;
        if(layout.Length!=6 || layout.Count(x=>!string.IsNullOrEmpty(x))!=IngredientCount ||
           IngredientCount==0 || SolidAmount<=0 || LooseItems.Count!=0 ||
           !layout.Where(x=>!string.IsNullOrEmpty(x)).SequenceEqual(Ingredients.Reverse().Select(i=>i.Name)))
            return null;
        Check.Temperature(plateCelsius,nameof(plateCelsius));
        bool Produce(IngredientPortion part)=>part.Tags.Any(t=>t is "水果" or "蔬菜" or "叶菜" or "茄果" or "营养果" or "苹果") &&
            !part.Tags.Any(t=>t is "肉" or "肉类" or "鱼" or "蛋" or "工业" or "异物" or "有毒");
        var content=CurrentContents();
        var pieces=Ingredients.SelectMany(i=>i.CurrentPreparation()).ToArray();
        string? baseRecipe=LiquidMicroliters==0 ? ColdRecipe.Recipe(content,pieces) : null;
        bool ready=baseRecipe!=null || (LiquidMicroliters==0 && ColdRecipe.CurdPlate(content,pieces)) ||
            Ingredients.All(x=>Produce(x) || x.Thermal.Maturity>=95);
        string title=baseRecipe==ColdRecipe.Pudding?"夜班布丁底":baseRecipe==ColdRecipe.Root?"酸根拌盘":
            Ingredients.All(i=>i.Tags.Contains("水果"))?"水果拼盘":Ingredients.All(Produce)?"蔬果冷盘":"什锦冷盘";
        if(ready && title=="什锦冷盘" && Ingredients.All(i=>i.TagAmounts.ContainsKey("面条") &&
            (i.IsPrepared ? i.PreviousPreparation.Count==1 && i.PreviousPreparation[0].Dough?.Form=="面条" :
                !i.HasMincedSources && !i.TagAmounts.ContainsKey("绞馅"))))
            title=seasonings.Count>0 || LiquidMicroliters>0?"凉拌面":
                Ingredients.All(i=>i.ProcessingHistory.Contains("过水"))?"过水面":"凉面";
        bool prechilled=ready && plateCelsius is >=0 and <=10 &&
            Ingredients.All(x=>x.Thermal.TemperatureCelsius<=25);
        process.Add("冷拼");
        var serving=FinishBatch(title,1,p=>
        {
            var notes=CookingScore.Evaluate(p).Matches.Where(x=>x.Rule!="全生" || !ready).ToList();
            if(!ready && !notes.Any(x=>x.Rule=="全生"))notes.Add(new CookingScoreMatch("生熟混放",-30));
            if(ready && p.Ingredients.Select(x=>x.Name).Distinct().Count()>=2)
                notes.Add(new CookingScoreMatch("冷拼搭配",6));
            if(prechilled)
                notes.Add(new CookingScoreMatch("预冷餐盘",3));
            var score=new CookingScoreDetails(notes);
            return (score.Score,score.Multiplier,CookingScore.SummarizeMatches(score.Matches));
        },false,true).Single();
        serving.ColdLayout=layout.ToArray();
        serving.ColdArtwork=ColdPlateArt.Copy(layout,artwork);
        serving.PlateCelsius=plateCelsius;
        chilled=prechilled;
        return serving;
    }
}
