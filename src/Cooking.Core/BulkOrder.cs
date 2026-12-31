namespace ProbablyStolenCooking.Core;

// A visit owns one order. The counter owns the paid item IDs and receipts.
// A preview copies scalar values and strings only. It cannot reserve food.
public sealed class BulkOrder
{
    public const string Shift="shift_lead", Ward="ward_aide", Charity="charity_host";
    public const int MinimumCalories=100;
    public static int CountFor(string role)=>role switch {Shift=>3,Ward=>2,Charity=>4,_=>0};

    public BulkOrder(string role,int? boxes=null)
    {
        Role=role;
        Target=boxes??CountFor(role);
        if(CountFor(role)==0||Target<1)throw new ArgumentOutOfRangeException(nameof(role));
    }
    public string Role { get; }
    public int Target { get; }
    public int Filled { get; private set; }
    public int Extra { get; private set; }
    public bool Full=>Filled>=Target;
    public string Main { get; private set; }="";
    public string Method { get; private set; }="";
    public int Calories { get; private set; }
    private (int Total,long Count)? split;
    public bool HasRemainder=>split.HasValue;
    private static (int Total,long Count)? SplitOf(FinishedPortion dish)=>
        dish.ReheatCount==0&&dish.Contents.Material.Division is {BatchCalories:int total} division&&
        division.MatchesCalories(dish.Calories)?(total,division.Count):null;

    public BulkOrder Preview()=>(BulkOrder)MemberwiseClone();

    public string Request=>Role switch
    {
        Shift=>$"真空装 {Target} 盒 · 主料、做法、热量相同 · 每盒≥{MinimumCalories} kcal",
        Ward=>$"真空软食 {Target} 盒 · 每块至少细切",
        _=>$"真空家常饭 {Target} 盒 · 不要奢侈食材"
    };
    public string Ask=>Role switch
    {
        Shift=>$"给我装{Target}盒一样的饭。主料、做法都得一样，每盒热量也要相同，至少{MinimumCalories}千卡。均分时多出来的一千卡不碍事。记得抽真空。",
        Ward=>$"请装{Target}盒软食，每块都得细切，抽好真空。大的他们咽不下。",
        _=>$"要{Target}盒家常饭，抽真空。别放奢侈食材，省下的钱还能多摆一桌。"
    };
    public static string ProgressFor(int target,int paid)=>$"已付 {Math.Min(target,paid)}/{target} 盒"+
        (paid>target?$" · 加购 {paid-target} 盒":paid==target?" · 可加单":$" · 还差 {target-paid} 盒");
    public string Progress=>ProgressFor(Target,Filled+Extra);
    public static string Complete(string role)=>role switch
    {
        Shift=>"齐了。总算能准点交班了。",
        Ward=>"两把勺我带着呢。谢谢你切得这么细。",
        _=>"都齐了。我这就去摆桌。"
    };
    public string Reply=>Full?Complete(Role):Role switch
    {
        Shift=>$"还差{Target-Filled}盒，照第一盒做就行。",
        Ward=>$"还有{Target-Filled}盒，别留大块啊。",
        _=>$"还差{Target-Filled}盒。家常菜就好。"
    };
    public string Leave=>Filled==0?"":Full?Reply:Role switch
    {
        Shift=>$"交班铃响了。这{Filled}盒我先带走。",
        Ward=>"我先把这份送回病房，趁热吃。",
        _=>$"客人到了。我先端这{Filled}盒上桌。"
    };

    internal static bool HasLuxury(FinishedPortion dish,Func<string,bool>? luxurySource)
    {
        const string luxury="奢侈品";
        return dish.Tags.GetValueOrDefault(luxury)>0||dish.SolidTags.GetValueOrDefault(luxury)>0||
            dish.Preparation.Any(p=>p.Amount>0&&p.IdentityTags?.Contains(luxury)==true)||
            luxurySource!=null&&dish.IngredientAmountsById.Any(p=>p.Value>0&&luxurySource(p.Key));
    }

    // The meal applies shared food safety and score checks. Here we only
    // inspect the actual serving, never the pot total or its displayed name.
    public string Check(FinishedPortion dish,Func<string,bool>? luxurySource=null)
    {
        if(dish.IsConsumed||dish.IsEmpty||dish.IsDrink||dish.SolidAmount<=0)return "没有主料";
        if(dish.LooseItems.Count>0)return "混有异物";
        if(Role==Ward)
        {
            if(!dish.Preparation.Any(p=>p.Amount>0))return "看不清刀工";
            return dish.Preparation.Any(p=>p.Amount>0 && p.Cut<CutLevel.FinelyChopped)?"还有大块，请细切":"";
        }
        if(Role==Charity)return HasLuxury(dish,luxurySource)?"不收奢侈食材":"";
        if(dish.Calories<MinimumCalories)return $"热量不足，还差 {MinimumCalories-dish.Calories} kcal";
        var taste=RecipeTaste.Read(dish);
        if(taste.Main=="")return "主料不明，没法核对";
        if(taste.Method=="")
        {
            var kinds=dish.ProcessShares.Select(s=>s.Steps.Select(RecipeTaste.HeatName).LastOrDefault(x=>x.Length>0))
                .Where(x=>x!=null).Distinct().Take(2).ToArray();
            if(kinds.Length==2)return $"混了{kinds[0]}和{kinds[1]}，请按同一做法分盒";
            return "做法不明，没法核对";
        }
        if(Filled==0)return "";
        if(Main!=taste.Main)return $"主料不同，第一盒是{Main}";
        if(Method!=taste.Method)return $"做法不同，第一盒是{Method}";
        if(Calories==dish.Calories)return "";
        if(Math.Abs((long)Calories-dish.Calories)==1&&split.HasValue&&split==SplitOf(dish))return "";
        return $"热量不同，第一盒是 {Calories} kcal";
    }

    // Only after Check and a successful sale (or on a detached preview).
    public void Add(FinishedPortion dish)
    {
        if(Filled==0&&Role==Shift)
        {
            var taste=RecipeTaste.Read(dish);
            Main=taste.Main;Method=taste.Method;Calories=dish.Calories;split=SplitOf(dish);
        }
        if(Full)Extra++;else Filled++;
    }
}
