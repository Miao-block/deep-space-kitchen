namespace ProbablyStolenCooking.Core;

[Flags]
public enum Course
{
    None=0, FirstDrink=1, Starter=2, Soup=4, Main=8, Side=16, Dessert=32, LastDrink=64
}

// No save record and no second receipt ledger. The caller admits each paid
// object once. An extra sale can add to the meal without filling another slot.
public sealed class MealCourses
{
    private static readonly Course[] Sequence={Course.FirstDrink,Course.Starter,Course.Soup,
        Course.Main,Course.Side,Course.Dessert,Course.LastDrink};
    private const Course Solids=Course.Starter|Course.Main|Course.Side|Course.Dessert;
    public Course Plan {get;}
    public Course Served {get;private set;}
    private Course lastStage;
    // A guest who starts with the main should see the side next. If the
    // last drink came first, they may still go back for the cold starter.
    public Course Next
    {
        get
        {
            var remaining=Plan&~Served;
            var later=Sequence.FirstOrDefault(c=>c>lastStage&&(remaining&c)!=0);
            return later!=Course.None?later:Sequence.FirstOrDefault(c=>(remaining&c)!=0);
        }
    }
    public int Count {get;private set;}
    public long Calories {get;private set;}
    public decimal SolidUnits {get;private set;}
    public long LiquidUl {get;private set;}
    public double? LastPlate {get;private set;}
    public double LastTemperature {get;private set;}
    public string LastFlavor {get;private set;}="";
    public double Seconds {get;private set;}
    public bool Closed {get;private set;}
    private int? frame;
    private double atLastSale,longestWait;
    private bool coldPlate,poorTemperature,repeated,lastStrong;
    private MealCourses(Course plan)=>Plan=plan;

    // The same scheduled day reopens with the same menu. Leave ordinary
    // visits, regulars and the guest's selected listing untouched.
    public static MealCourses? ForVisit(string id,int day)=>day<=0||day%2!=0?null:id switch
    {
        "t1_worker"=>new(Course.Main),
        "meal_relay"=>new(Course.Starter|Course.Main|Course.LastDrink),
        "tour"=>new(Solids|Course.Soup|Course.FirstDrink|Course.LastDrink),
        _=>null
    };

    public static string Label(Course c)=>c switch
    {
        Course.FirstDrink=>"餐前饮",Course.Starter=>"前菜",Course.Soup=>"汤",
        Course.Main=>"主菜",Course.Side=>"配菜",Course.Dessert=>"甜点",Course.LastDrink=>"餐后饮",_=>"加单"
    };
    public string Suggestion=>Next switch
    {
        Course.None=>"已用餐完毕",Course.FirstDrink=>"餐前饮 · 封装",
        Course.Starter=>"前菜 · 冷拼",Course.Soup=>"汤 · 无颗粒",
        Course.Main when Plan==Course.Main=>"主菜 · 热饭",
        Course.Main when (Plan&Course.Soup)==0=>"主菜 · 咸口主食装袋",
        Course.Main=>"主菜 · 清淡豆类或招牌菜",
        Course.Side=>"配菜 · 蔬菜",Course.Dessert=>"甜点 · 甜味",
        _=>(Plan&Course.Soup)==0?"餐后饮 · 咖啡":"餐后饮 · 封装"
    };
    public string Subtitle(int wallet)=>(Next==Course.None?"已用餐完毕":"建议下一道　"+Suggestion)+
        $"\n余 {wallet}₵ · 按铃可结";
    public string Ask=>Plan==Course.Main?"我赶着接班，热饭先给我吧。":
        (Plan&Course.Soup)==0?"先上凉菜吧，主食打包，最后来杯咖啡。":"我有空，想从餐前饮慢慢尝到甜点。";
    public string Prompt=>Next switch
    {
        Course.FirstDrink=>"先喝点什么开开胃吧。",
        Course.Starter=>"先给我来盘凉菜吧。",
        Course.Soup=>"接着来碗清汤吧。",
        Course.Main when Plan==Course.Main=>"给我来份热饭吧。",
        Course.Main when (Plan&Course.Soup)==0=>"咸口的主食帮我装袋吧。",
        Course.Main=>"主菜有清淡的豆子吗？拿手菜也行。",
        Course.Side=>"再添盘蔬菜吧。",
        Course.Dessert=>"想尝点甜的。",
        Course.LastDrink when (Plan&Course.Soup)==0=>"再来杯咖啡，我好去接班。",
        Course.LastDrink=>"最后来杯饮料吧。",
        _=>"吃好了，按铃就行。"
    };
    public string Substitute=>Plan==Course.Main?"这份也成，给我吧。":
        (Plan&Course.Soup)==0?"哪道先好就先给我哪道。":"换个顺序也很好，我正想尝尝。";

    public void Tick(int currentFrame,double elapsed,bool running)
    {
        if(Closed||frame==currentFrame)return;
        frame=currentFrame;
        if(running&&elapsed>0&&!double.IsInfinity(elapsed))Seconds+=elapsed;
    }

    public Course Match(Course eligible)
    {
        var choices=Plan&~Served&eligible;
        if((choices&Next)!=0)return Next;
        // A vegetable or a sweet dish has a more specific use than a generic
        // main. Never fill multiple stages with a single plate.
        if((choices&(Course.Side|Course.Dessert|Course.Starter))!=0)choices&=~Course.Main;
        return Sequence.FirstOrDefault(c=>(choices&c)!=0);
    }

    public Course Add(Course eligible,FinishedPortion dish)
    {
        if(Closed)return Course.None;
        Course stage=Match(eligible);
        if(stage!=Course.None)lastStage=stage;
        Served|=stage;Count++;
        longestWait=Math.Max(longestWait,Seconds-atLastSale);atLastSale=Seconds;
        Calories+=dish.Calories;SolidUnits+=dish.SolidAmount;
        LiquidUl+=dish.WaterMicroliters+dish.OilMicroliters;
        LastPlate=dish.PlateCelsius;LastTemperature=dish.TemperatureCelsius;
        if(stage is Course.Main or Course.Soup)
        {
            coldPlate|=dish.PlateCelsius<=10;
            poorTemperature|=LastTemperature<45;
        }
        if(stage==Course.Starter&&dish.ColdLayout!=null)poorTemperature|=LastTemperature>30;
        var flavor=dish.Tastes.Where(t=>t.Value>0).OrderByDescending(t=>t.Value).ThenBy(t=>t.Key,StringComparer.Ordinal).FirstOrDefault();
        bool strong=flavor.Value>dish.TotalTasteWeight;
        if(lastStrong&&strong&&flavor.Key!=null&&flavor.Key==LastFlavor)repeated=true;
        lastStrong=strong;
        LastFlavor=flavor.Key??"";
        return stage;
    }

    // These preferences affect the parting sentence only. In particular a
    // small meal or a long wait never changes the guest's wallet or reputation.
    public string? Finish()
    {
        if(Closed)return null;
        Closed=true;
        if(Count==0)return null;
        if(Math.Max(longestWait,Seconds-atLastSale)>120)return "等得有点久，下回我早点来。";
        if(coldPlate)return "这只盘子，盘沿还挺凉。";
        if(poorTemperature)return "这道菜的温度有点可惜。";
        if(repeated)return "连着两道味都重了点。";
        if(Served!=Plan)return (Plan&Course.Soup)==0?"站里叫我回去，先吃这些吧。":"回程的船到了，余下几道下次再尝。";
        if(SolidUnits<.5m||Calories<60)return Plan==Course.Main?"先垫垫肚子，我得去接班了。":"味道不错，分量还能再添点。";
        return Plan==Course.Main?"热饭下肚，赶班有劲了。":
            (Plan&Course.Soup)==0?"吃得舒坦，这杯咖啡也正好。":"从头吃到尾，每道都合心意。";
    }
}
