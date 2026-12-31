namespace ProbablyStolenCooking.Core;

// A preference is a comparison of observed facts. Never infer a cooking
// method from the dish's display name or the order of a deduplicated history.
public sealed class RecipeTaste
{
    internal static string HeatName(string method)=>method switch
    {
        "浸水煮"=>"水煮","贴底煎"=>"煎制","热油炒"=>"翻炒","加盖炖"=>"炖煮",
        "蒸制" or "烘烤" or "水煮" or "煎制" or "烧烤" or "炸制" or "炖煮" or "翻炒" =>method,_=>""
    };

    public string Main { get; set; } = "";
    public string Method { get; set; } = "";
    public string Flavor { get; set; } = "";
    public decimal SolidAmount { get; set; }

    public bool Complete() => !string.IsNullOrWhiteSpace(Main) && !string.IsNullOrWhiteSpace(Method) &&
        !string.IsNullOrWhiteSpace(Flavor);

    public bool Matches(RecipeTaste? other) => Complete() && other != null &&
        Main==other.Main && Method==other.Method && Flavor==other.Flavor;

    // A listed recipe may be served in different sizes. A returning diner
    // also remembers the portion actually paid for on the previous visit.
    public string Difference(RecipeTaste actual)
    {
        if(Main!=actual.Main)return "主料换了";
        if(Method!=actual.Method)return actual.Method==""?"做法变了":$"这回是{actual.ShortMethod()}";
        if(Flavor!=actual.Flavor)return actual.Flavor==""?$"少了{Flavor}":$"上回{Flavor}，这回{actual.Flavor}";
        if(SolidAmount>0 && actual.SolidAmount>0 && Math.Round(SolidAmount,3)!=Math.Round(actual.SolidAmount,3))
            return actual.SolidAmount<SolidAmount?"份量小了":"份量多了";
        return "";
    }

    private const int SummaryLimit=4;
    private string[] MethodSteps() => string.IsNullOrEmpty(Method)
        ? Array.Empty<string>() : Method.Split(new[]{" → "},StringSplitOptions.None);

    private string ShortMethod()
    {
        var steps=MethodSteps();
        if(steps.Length==0)return "";
        if(steps.Length<3)return Method;
        static string Short(string step)=>step switch
        {
            "水煮"=>"煮","煎制"=>"煎","翻炒"=>"炒","炖煮"=>"炖","蒸制"=>"蒸",
            "炸制"=>"炸","冷拼"=>"拼",_=>step
        };
        var names=steps.Select(Short).ToArray();
        return names.Length<=SummaryLimit?string.Join("→",names):names[0]+"→"+names[1]+"…→"+names[names.Length-1];
    }

    // The notebook has one line per page. Keep all steps in order when the
    // summary omits the middle, including repeated visits to the same heat.
    internal IEnumerable<string> MethodDetails()
    {
        var steps=MethodSteps();
        if(steps.Length<=SummaryLimit)yield break;
        const int pageSize=5;
        for(int start=0;start<steps.Length;start+=pageSize)
            yield return (start==0?"工序　":"工序（续）　")+
                string.Join("→",steps,start,Math.Min(pageSize,steps.Length-start));
    }

    public string Describe() => string.Join(" · ", new[] {Main, ShortMethod(), Flavor}
        .Select(x=>string.IsNullOrWhiteSpace(x) ? "未知" : x));

    public static RecipeTaste Read(FinishedPortion dish, string preferredMain = "", string preferredFlavor = "")
    {
        if(dish.IsDrink)
        {
            var liquid=dish.DrinkTags;
            string baseTag=preferredMain!=""&&dish.IsMainIngredient(preferredMain)?preferredMain:
                liquid.Where(x=>x.Value>0&&dish.IsMainIngredient(x.Key))
                    .OrderByDescending(x=>x.Value).ThenBy(x=>x.Key,StringComparer.Ordinal)
                    .Select(x=>x.Key).FirstOrDefault()??"";
            string mainFlavor=dish.Tastes.Where(x=>x.Value>0).OrderByDescending(x=>x.Value)
                .ThenBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Key).FirstOrDefault()??"";
            string preparation=dish.ProcessingHistory.Contains("榨汁")?"鲜榨":"调饮";
            return new RecipeTaste {Main=baseTag,Method=preparation,Flavor=mainFlavor};
        }
        var tags=dish.SolidTags;
        string main=preferredMain!="" && dish.IsMainIngredient(preferredMain) ? preferredMain :
            tags.Where(x=>x.Value>0 && dish.IsMainIngredient(x.Key) &&
                x.Key is not ("可取出" or "易碎" or "半固体" or "黏稠" or "下层区" or "成分存疑"
                    or "加工品" or "深加工" or "罐头" or "动物来源" or "边角料" or "已中和" or "来源不明"))
                .OrderByDescending(x=>x.Value).ThenBy(x=>x.Key,StringComparer.Ordinal)
                .Select(x=>x.Key).FirstOrDefault() ?? "";
        string flavor=preferredFlavor is "咸味" or "淡咸" && dish.TotalTasteWeight>0 &&
                dish.Tastes.GetValueOrDefault("咸味") >= .25m*dish.TotalTasteWeight ? "咸味" :
            dish.Tastes.Where(x=>x.Value>0).OrderByDescending(x=>x.Value)
                .ThenBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Key).FirstOrDefault() ?? "";
        // A cold plate can contain cooked food. Reheating clears its layout,
        // but the previous assembly stays in the history for inspection.
        if (dish.ColdLayout is { Length: 6 })
            return new() { Main=main, Flavor=flavor, Method="冷拼",SolidAmount=dish.SolidAmount };
        var methods=dish.ProcessingHistory.Where(x=>x is "蒸制" or "烘烤" or "烧烤" or "翻炒"
            or "水煮" or "煎制" or "炖煮" or "炸制").Distinct().ToList();
        foreach (var piece in dish.Preparation)
        {
            if (piece.Dough is not { } heat) continue;
            if (heat.Steamed>0) methods.Add("蒸制");
            if (heat.Baked>0) methods.Add("烘烤");
            if (heat.Grilled>0) methods.Add("烧烤");
            if (heat.Boiled>0) methods.Add("水煮");
            if (heat.Fried>0) methods.Add("煎制");
        }
        var known=methods.Distinct().ToArray();
        var paths=dish.ProcessShares.Select(s=>s.Steps.Select(HeatName).Where(x=>x.Length>0).ToArray()).ToArray();
        string method=known.Length==1 && known[0]!="翻炒"?known[0]:"";
        if(paths.Any(p=>p.Length>0))
        {
            var first=paths[0];
            method=first.Length>0 && paths.All(p=>p.SequenceEqual(first)) && known.All(x=>first.Contains(x))
                ? string.Join(" → ",first) : "";
        }
        return new() { Main=main, Flavor=flavor, Method=method,SolidAmount=dish.SolidAmount };
    }
}

public sealed class RecipePiece
{
    public string Name { get; set; } = "";
    public decimal Amount { get; set; }
    public CutLevel Cut { get; set; }
    public double Maturity { get; set; }
    public double Charring { get; set; }
    private static readonly string[] Cuts={"原样","四分","粗切","简细切","细切","切末 5/6","极细末 6/6"};
    private string CutName => (uint)Cut<Cuts.Length ? Cuts[(int)Cut] : "刀工未知";
    public string Describe() => $"{Name} {Amount:0.###}份 · {CutName} · 熟{Maturity:0.#}% · 焦{Charring:0.#}%";
}

public sealed class RecipeMemory
{
    public const int Limit=8;
    public bool IsDrink {get;set;}
    public long DrinkVolume {get;set;}
    // A saved page represents this serving, including liquid in plated meals.
    // Older pages only recorded solids and beverage volume.
    public decimal? ServingCapacity {get;set;}
    public decimal AlcoholMl {get;set;}
    public string MainFamily {get;set;}="";
    public string[] Ingredients {get;set;}=Array.Empty<string>();
    // Only stable origin tags belong here, not the shop which happened to
    // sell this ingredient. No instance IDs are kept on a notebook page.
    public string[] Origins {get;set;}=Array.Empty<string>();
    public int Version { get; set; }
    public long Revision { get; set; }
    public string Name { get; set; } = "";
    public int Score { get; set; }
    public int ReferencePrice { get; set; }
    public RecipeTaste Taste { get; set; } = new();
    public RecipePiece[] Pieces { get; set; } = Array.Empty<RecipePiece>();
    public string[] Seasonings { get; set; } = Array.Empty<string>();
    public string[] Residues { get; set; } = Array.Empty<string>();
    public string[] Eligible { get; set; } = Array.Empty<string>();
    public bool Packaged { get; set; }

    public static RecipeMemory From(FinishedPortion dish,IEnumerable<string> seasonings,bool packaged)
    {
        var names=new HashSet<string>(seasonings,StringComparer.Ordinal);
        return new() {
            Version=1, Name=dish.Name, Score=dish.Score, Taste=RecipeTaste.Read(dish), Packaged=packaged,
            IsDrink=dish.IsDrink,DrinkVolume=dish.IsDrink?dish.WaterMicroliters+dish.OilMicroliters:0,
            MainFamily=MenuFood.Family(dish),Ingredients=MenuFood.MainSources(dish),Origins=MenuFood.Origins(dish),
            ReferencePrice=(int)Math.Clamp(dish.Value,0,int.MaxValue),
            Pieces=dish.Preparation.Select(p=>new RecipePiece {Name=p.Name,Amount=p.Amount,Cut=p.Cut,
                Maturity=p.Maturity,Charring=p.Charring}).ToArray(),
            Seasonings=dish.Ingredients.Concat(dish.SourceAmounts.Keys).Where(names.Contains)
                .Distinct().OrderBy(x=>x,StringComparer.Ordinal)
                .Select(x=>dish.SourceAmounts.TryGetValue(x,out var amount) ? $"{x} {amount:0.###}份" : x).ToArray(),
            Residues=dish.Tags.Keys.Where(Pan.IsResidue).OrderBy(x=>x,StringComparer.Ordinal).ToArray()
        };
    }

    public bool Valid() => Version==1 && Revision>0 && !string.IsNullOrWhiteSpace(Name) &&
        Taste is {Main:not null, Method:not null, Flavor:not null} && Pieces!=null &&
        Pieces.All(p=>p!=null && !string.IsNullOrWhiteSpace(p.Name) && p.Amount>=0 &&
            p.Cut is >= CutLevel.Whole and <= CutLevel.VeryFinelyMinced &&
            p.Maturity is >=0 and <=100 && p.Charring is >=0 and <=100) &&
        Seasonings!=null && Residues!=null && Eligible!=null && MainFamily!=null &&
        Ingredients!=null && Origins!=null && (!IsDrink||DrinkVolume>0) &&
        ServingCapacity is not <0 && AlcoholMl>=0 &&
        Seasonings.Concat(Residues).Concat(Eligible).Concat(Ingredients).Concat(Origins).All(s=>!string.IsNullOrWhiteSpace(s));

    public string[] Details()
    {
        var lines=IsDrink?new List<string>{$"封装饮品　{DrinkVolume/1000m:0.###} mL"}:
            Pieces.Select(p=>p.Describe()).DefaultIfEmpty("没有切配记录，火候未知").ToList();
        if(Origins.Length>0)lines.Add("来源　"+string.Join("、",Origins));
        lines.Add("调料　"+(Seasonings.Length==0?"未知":string.Join("、",Seasonings)));
        lines.Add("残味　"+(Residues.Length==0?"未见记录":string.Join("、",Residues)));
        lines.AddRange(Taste.MethodDetails());
        return lines.ToArray();
    }
}
