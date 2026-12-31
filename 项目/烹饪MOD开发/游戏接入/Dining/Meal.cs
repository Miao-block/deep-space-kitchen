#if COOKING_WALL && COOKING_DINER
using ProbablyStolenCooking.Core;
namespace ProbablyStolenCooking.Dining;

// Null package means either vessel. The tablet and eligibility use the same order.
internal sealed class Meal
{
    internal readonly string Id, Name, Greeting, Main, Taste, Avoid, Request, Done, AvoidLiquid;
    internal readonly bool Upper, Legal, Today, AnyEdible;
    internal readonly bool? Package;
    internal readonly DrinkOrder? Drink;
    // The remaining named orders stay addressable for old saves and manual trials.
    internal bool Soup => Id is "iron_smelter" or "iron_guest";
    internal bool Overnight => Id is "jelly_fisher" or "pudding_commuter";
    internal bool Retirement=>Id==RetirementOrder.Role;
    internal bool Supper=>Id==LastSupper.Role;
    internal bool Father=>Id=="thawed_father";
    internal bool Bulk=>BulkOrder.CountFor(Id)>0;
    internal bool Tasting=>Id is "banquet_taster" or "voice_actor";
    internal string SampleResponse(FinishedPortion dish) => HasRawMeat(dish) ?
        "我只试原料，肉没熟透也收。" : SampleReply;
    internal string SampleReply=>Upper?"正是这个香气。下回宴会就用它。":"没错，就是广告里那一口。";
    internal string Substitute=>Upper?"果香能调出来，我得尝到真苹果。":"替我念广告都行，配料可别替我换。";
    internal bool WantsBowl => Soup || Father || Id == "jelly_fisher";
    internal string Formed => WantsBowl ? "晃一下，鱼丝还悬在里头。就这碗！" : "托盘一歪，布丁还站得稳。给我吧！";
    internal string WrongDish => WantsBowl ? "端来的是热汤吧？我要搁了一夜的鱼冻。" : "这甜酱还没定型，赶电梯一跑就洒了。";
    internal string OvernightRefusal(bool vessel, bool formed, long volumeUl = 0)
    {
        if (!Overnight) return "请按原单上菜";
        if (!vessel) return WantsBowl ? "鱼冻请用原碗端来" : "布丁要装在盘里";
        if (!formed) return WrongDish;
        return WantsBowl && volumeUl < 150000 ? "鱼冻至少要 150 mL" : "";
    }
    internal string SoupRefusal(long volume, decimal ore, decimal dust, decimal salt, bool risky)
    {
        if (!Soup) return "只买原订单上的菜品";
        if (risky) return "混有危险成分或杂物";
        if (volume <= 0 || ore <= 0) return "汤里没有煮出的铁味";
        if (Id == "iron_smelter") return dust > 0 ? "碗里还有颗粒" : "";
        if (salt > 0) return "汤里已经加过盐了";
        return dust > 0 ? "" : "没放金属粉";
    }
    // Disable only the new draws. Saved seat numbers still resolve in All.
    private const bool RegionalOrders=true;
    internal static bool BulkEnabled=>true;
    internal bool InRotation=>(RegionalOrders||LocalWish==null)&&(!Bulk||BulkEnabled);
    internal string? LocalWish=>Id switch
    {
        "fish_filter"=>"咸煎鱼肉≥25%",
        "fish_medic"=>"鱼肉≥25%配淀粉根",
        "fish_alumnus"=>"鱼卵≥25%配淀粉根，清淡",
        _=>null
    };
    internal bool Regular => LocalWish!=null || Drink!=null&&!Retirement || AnyEdible || Id is "shift" or "lift" or "critic" or "inspection" or "release" or "nurse"
        or "filter" or "bank" or "bar" or "mine" or "lamp" or "tailor" or "wire" or "porter"
        or "tank" or "hydro" or "laundry" or "beam" or "refinery" or "ferry"
        or "tour" or "cook" or "editor" or "wedding" or "joint" or "shuttle" or "archivist";

    internal int Minimum => Upper ? 95 : Regular||Tasting||Bulk||Supper ? 50 : int.MinValue;
    internal bool AcceptsContainer(bool packaged) => Flexible || UpperWalkIn || !Package.HasValue || Package.Value == packaged;
    internal bool Preference => Regular && !Upper && !AnyEdible;
    internal bool Flexible => Preference && Drink?.Only!=true && Id is not ("inspection" or "tank" or "joint" or "shuttle" or "laundry" or "meal_relay");
    internal bool UpperWalkIn=>Upper && !Tasting && !Bulk && Drink==null && Id is not ("cook" or "wedding" or "agent" or "valet");
    // Ordinary requests allow a sufficiently good substitute. Original
    // restrictions on vessel, taste, freshness and contents still apply.
    private bool CanSwapMain=>!Upper && !AnyEdible && Drink==null;
    private const int SwapScore=125;
    internal string DumplingRequest(int score)=>
        $"盘装饺子≥{Math.Max(Minimum,score)}分，换热主菜须盘装且≥{Math.Max(SwapScore,score)}分";
    internal bool Substituted(FinishedPortion dish) =>
        !dish.IsDrink && !AnyEdible && !Tasting && !WantsBowl && !Bulk && !Overnight && !Supper &&
        (LocalWish!=null ? new RegionalFishCake(dish).For(Id)==FishCakeMatch.Other :
            Main.Length>0 && !MatchesMain(dish,Main));
    internal static bool Upstairs(int certTier,int count,int seat,int draw)=>
        certTier>=3 && (count<2 || seat>0) && draw<3000;
    // An overnight dish is an alternative order, never a stored change in score or value.
    internal static bool Rested(FinishedPortion dish,int age)=>age==1 && !dish.IsDrink &&
        !dish.IsSeasoningOnly && dish.SolidAmount>0 && !dish.Tags.ContainsKey("高汤") &&
        !dish.Tags.ContainsKey("汤底") && !dish.ProcessingHistory.Contains("过夜熬汤");
    // These are wishes, not quotas. Any extra matching dish or drink can
    // replace a missing course while the native wallet can still afford it.
    internal int Plates => Bulk ? BulkOrder.CountFor(Id) : Drink?.Only==true ? 0 : Id=="meal_deck" ? 2 : 1;
    internal int Drinks => Drink==null ? 0 : Id is "meal_deck" or "coffee_tug" ? 2 : 1;
    internal bool Multiple => Plates+Drinks>1;
    internal int PlateCount(StoryOrder? order)=>order?.Plates??Plates;
    internal int DrinkCount(StoryOrder? order)=>order?.Drinks??Drinks;
    internal string LineFor(StoryOrder? order)=>order?.Request??OrderLine;
    internal string Progress(int plates,int drinks,StoryOrder? order=null)
    {
        int food=PlateCount(order),liquid=DrinkCount(order);
        if(Bulk)return BulkOrder.ProgressFor(food,plates);
        string served=(food>0 ? (order?.Bowl==true?"汤 ":"菜 ")+$"{plates}/{food}" : "")+
            (liquid>0 ? (food>0 ? "  " : "")+$"饮 {drinks}/{liquid}" : "");
        if(order!=null)return served+(plates>=food&&drinks>=liquid?" · 已齐":"");
        if (plates+drinks<food+liquid) return served;
        string total=(plates>0 ? $"菜 {plates}份 " : "")+(drinks>0 ? $"饮 {drinks}瓶" : "");
        return total.TrimEnd()+" · 可加单";
    }
    internal string OrderLine => Id switch
    {
        "fish_filter"=>"鱼肉占四分之一，撒点盐贴锅底煎。来不及就给我份家常菜。",
        "fish_medic"=>"鱼肉占四分之一，拌点淀粉根，做得软些。没有的话，家常菜也行。",
        "fish_alumnus"=>"想吃鱼卵配淀粉根，卵占四分之一，口味清淡些。你家的拿手菜我也想试。",
        _ when Bulk=>new BulkOrder(Id).Ask,
        _=>OrdinaryOrder
    };
    private string OrdinaryOrder => Supper || Tasting || WantsBowl || Overnight ? Request : Multiple ?
        (Plates>0 ? (Plates==2 ? "两份菜，" : "一份菜，")+FoodLine : "")+
        (Drinks>0&&Drink!=null?(Drinks==2 ? "两瓶" : "一瓶")+Drink.Request:"")+
        (Plates>0 ? "。分开结，缺哪样就多拿另一样。" : "。分开结，够钱我还能再带几瓶。") : Drink?.Only==true ? Drink.Request+"。连瓶带走，有几瓶我就看几瓶。" :
        FoodLine + (Drink==null ? "" : " 再带点饮料，"+Drink.Request+"。分开卖也行。");
    private string FoodLine => AnyEdible
        ? "不挑主料也不挑口味，盘装或打包都行，只要是能吃的熟菜我就收！"
        : (UpperWalkIn ? "要是有拿手菜，我也可以换换口味。盘装、打包都行。" : Flexible ? "没有的话，合口味的家常菜也行，盘装袋装都收。" : Package==true ? "请帮我真空打包。" : Package==false ? "直接用盘子装就行。" : "盘装或打包都可以。") +
          (Avoid!="" ? "注意别放"+Avoid+"。" : "") + (Today ? "我要今天现做的。" : "") +
          (Upper && Drink==null ? $"这份菜至少要{Minimum}分。" : "") + (Legal ? "带违禁成分的我不要。" : "") + (AvoidLiquid!="" ? "另外不能含"+AvoidLiquid+"。" : "");

    internal string Reaction(FinishedPortion dish, int budget)
    {
        if (dish.IsDrink) return dish.Value>budget ? "连瓶子算，能给我抹个零吗？" : "";
        if (dish.Score<Minimum)
            return Upper ? "这菜品相和火候太差了，我实在买不下手。" : "这份做得不太行啊，我还是去别处找吃的吧。";
        if(LocalWish!=null&&new RegionalFishCake(dish).For(Id)!=FishCakeMatch.Other)return "";
        if (!Upper && (dish.Value>budget || dish.Score>=175))
            return Id switch {
                "shift" => "哇，这菜看着也太好了，可惜我兜里预算就这么多，能便宜点卖我吗？",
                "porter" => "这菜真香，不过我身上只带了这些信用点，能通融一下吗？",
                "nurse" => "疗养院报销额度有限，这份太贵了，能稍微打个折吗？",
                "bank" => "这份菜品相太好了，超我预算了，能少算点吗？",
                "lamp" => "这菜看着真不错，就是我预算有点紧，老板能给个优惠价吗？",
                "tailor" => "做得真好，可惜我钱不太够，能便宜点吗？",
                "wire" => "今天卖废线就挣了这么多，老板看在熟客份上少收点？",
                "critic" => "手艺真不错，就是我现在手头有点紧，能按我的预算算吗？",
                _ => "这份看着太贵了，我身上只带了这么多钱，能便宜点卖我吗？"
            };
        if (Upper && dish.Score>=155) return "真不错，没想到下层区还能吃到这种水准的菜。";
        if (Substituted(dish)) return Likes(dish) ?
            "闻着对味。原来你们拿这个也能做，给我吧。" : "那就吃今天的拿手菜吧，给我算算多少钱。";
        if (Preference && dish.Tastes.TryGetValue("咸味",out var salt) && salt>dish.TotalTasteWeight*2)
            return "稍微有点咸，不过还能接受，正好多喝点水。";
        if (Preference && !Likes(dish)) return "味道跟我想的不太一样，不过算了，趁热给我吧。";
        return "";
    }
    private Meal(string id,string name,string greeting,string main,string taste,bool? package,string done,
        string avoid="",bool upper=false,bool legal=false,bool today=false,string avoidLiquid="",bool anyEdible=false,DrinkOrder? drink=null)
    {
        Drink=drink;
        Id=id; Name=name; Greeting=greeting; Main=main; Taste=taste; Package=package;
        AvoidLiquid=avoidLiquid; Avoid=avoid; Upper=upper; Legal=legal; Today=today; Done=done; AnyEdible=anyEdible;
        if(Supper)Request=LastSupper.Order;
        else if(Bulk)Request=new BulkOrder(Id).Request+$" · ≥{Minimum}分";
        else if(Tasting)Request=(Upper?"Earth™苹果 1 份":"营养果 1 份 · 合成植物油 ≥5 mL")+$" · ≥{Minimum}分 · 盘袋均可 · 试吃可带生肉";
        else if(Father)Request=StoryOrder.SoupRequest;
        else if (Soup) Request=Id == "iron_smelter" ? "来碗矿石煮出的铁汤，捞净矿石，别放颗粒。" : "来碗矿石煮出的铁汤，添金属粉，不加盐或盐渍料。";
        else if (Overnight) Request=WantsBowl ? "原碗隔夜鱼冻 · 至少 150 mL" : "盘装夜班布丁 · 冷藏定型";
        else if (anyEdible)
        {
            Request="【I级家常】不限主料与口味 · 只要能吃就行（≥50分）";
        }
        else
        {
            string tierPrefix = upper ? "【III级上层】" : "【II级进阶】";
            Request=tierPrefix+(today?"当日":"")+(package==true?"真空装":package==false?"盘装":"容器不限")+
                " · "+main+"≥25%"+(CanSwapMain?$" 或 ≥{SwapScore}分换主料":"")+" · "+(Preference?"偏好":"")+taste+(avoid==""?"":" · 忌"+avoid)+(legal?" · 限合法":"")+(avoidLiquid==""?"":" · 忌"+avoidLiquid);
        }
        if(Flexible)Request="【II级家常】"+"盘袋均可 · 首选"+main+"≥25% · 或"+taste+"≥70分 / 家常≥100分（隔夜85）"+
            (avoid==""?"":" · 忌"+avoid)+(avoidLiquid==""?"":" · 忌"+avoidLiquid);
        if(UpperWalkIn)Request=$"【III级上层】盘袋均可 · 菜分≥{Minimum}需{main}≥25%且{taste} · ≥100只需{taste} · ≥115可换招牌";
        if(LocalWish is { } wish)Request=Upper?$"【III级】{wish} ≥95分 · 可换招牌菜":$"【II级】{wish} · 可换家常菜";
        if (Upper && !Bulk && !Tasting && !UpperWalkIn && drink==null) Request+=$" · 熟菜≥{Minimum}分";
        if (drink!=null) Request=drink.Only ? (drink.Charter ? "【IV级预约】" : "只买饮品 · ")+drink.Request : Request+" / "+drink.Request;
    }

    internal static readonly Meal[] All={
        // Tier 1 beginner-friendly diners: accept ANY edible cooked dish (>= 50 score, no poison/spoilage/foreign objects)
        new("t1_worker","下班的管道工","忙了一整天快饿晕了，老板，随便给我做份能吃的热菜就行！","","",null,"热乎管饱，太谢了老板！",anyEdible:true),
        new("t1_porter","码头装卸工","刚卸完一船货，肚子直叫。店里有什么现成能吃的料理尽管端上来！","","",null,"吃着真踏实，回头还来！",anyEdible:true),
        new("t1_resident","下层区住户","听说你这儿开火卖饭了？我也不挑口，只要能吃、没糊没坏就行。","","",null,"比干啃配给棒强多了，谢啦！",anyEdible:true),
        new("t1_cleaner","走廊保洁员","刚倒完班，懒得自己啃冷口粮了，随便整一份能垫肚子的菜吧。","","",null,"味道不错，谢了老板！",anyEdible:true),
        new("t1_driver","短途驳船手","待会还要出班，老板你随便炒份能吃的，装盘打包都随你方便。","","",null,"省事又管饱，多谢！",anyEdible:true),
        new("shift","候工的散工","你好，给我做份淀粉根吧，多放点盐，扛饿。","淀粉根","咸味",false,"谢了，看着不错！"),
        new("tour","上层区游客","你好，听说你这儿有下层区风味菜，帮我做一份清淡点的豆类料理吧。","豆类","清淡",false,"味道挺好，谢谢你。",upper:true),
        new("lift","电梯检修工","刚从井道爬出来，闷了一身汗。帮我打包份酸口的草本菜，待会还得下去干活。","草本","酸味",true,"谢了，正好带下去吃。",avoidLiquid:"酒类"),
        new("critic","美食评论家","我预算不多，想尝尝你做的鲜口菌类料理，看看手艺怎么样。","菌类","鲜味",false,"火候和鲜味都很到位，不错。"),
        new("cargo","货运装卸工","老板，给我整份辣的主食！最近味觉改造有点迟钝，不辣吃不出味。","主食","辣味",null,"够劲！这下有感觉了，谢谢！"),
        new("inspection","退休质检员","你好，我要一份今天现做的淡咸豆类菜，不要袋装的。","豆类","淡咸",false,"干干净净的，看着放心，谢谢。",legal:true,today:true),
        new("agent","上层区房产经纪","你好，帮我打包一份甜口的苹果料理，我想带回去给客户尝尝。","苹果","甜味",true,"品相很好，感谢。",upper:true,legal:true),
        new("release","下层区居民","给我做份咸口的块茎吧，千万别给我糊状的，我实在吃腻了。","块茎","咸味",false,"总算吃上口像样的热饭了，谢谢。","糊状"),
        new("taster","卡特尔试菜员","来一份鲜口的鱼肉料理，不要甜的，我老板最讨厌甜口。","鱼","鲜味",false,"可以，就按这个标准来。","甜味"),
        new("nurse","疗养院护工","你好，帮我打包一份甜口的果制品，给院里老人带回去的，不要奶和药剂成分。","果制品","甜味",true,"看着挺软和，老人家肯定喜欢，谢谢。","乳制品",avoidLiquid:"药剂"),
        new("singer","上层区歌手","你好，听说你这儿能做甜口的记忆类料理？帮我来一份吧。","记忆","甜味",false,"很奇妙的味道，谢谢。",upper:true),
        new("filter","滤芯清洗工","天天闻污水味鼻子都堵了，给我来点够酸的乳制品开开胃。","乳制品","酸味",null,"酸得够劲，鼻子通气多了，谢了！"),
        new("bank","食物银行员工","你好，帮我打包一份鲜口的配给品料理，千万别用变质料，我要带回窗口吃。","配给品","鲜味",true,"打包得很严实，谢谢你。","腐败"),
        new("cook","上层区私人厨师","你好，主人点名想吃下层区的鲜口血制品料理，麻烦帮我真空打包一份。","血制品","鲜味",true,"处理得很地道，感谢。",upper:true),
        new("bar","酒吧服务员","刚下班想吃口热乎的，帮我做份酸口的谷物菜，坐这儿吃就行。","谷物","酸味",false,"热乎乎的真舒服，谢谢老板。"),
        new("mine","矿区装卸工","老板，帮我打包份辣口合成蛋白，下班路上吃，别放乳制品。","合成蛋白","辣味",true,"够辣，顶饿，谢了！","乳制品"),
        new("museum","上层区馆长","你好，听说你这里有甜口的昆虫料理，我想买一份研究尝尝。","昆虫","甜味",false,"很有意思的风味，感谢。",upper:true),
        new("lamp","广告牌维修工","帮我打包一份甜口荚果，记得封严实点，我待会还得爬高空架。","荚果","甜味",true,"封得很牢，谢了！"),
        new("clerk","治安部档案员","你好，午休时间赶着吃饭，给我来一盘清淡的淀粉菜，一定要完全合法的。","淀粉","清淡",false,"清淡爽口，谢谢。",legal:true),
        new("pilot","拖船驾驶员","马上要出短途班次了，给我整点微苦的内脏料理提提神，别用鼠肉就行。","内脏","苦味",null,"味道挺正，我这就赶船去了，谢了。","鼠类"),
        new("fund","上层区基金理事","你好，我想尝尝你们下层区做的甜口配给品料理，麻烦装盘吧。","配给品","甜味",false,"比我想象的好吃不少，谢谢。",upper:true),
        new("tailor","裁缝铺老板","忙得抽不开身，帮我打包份辣口豆子，带回铺子里吃。","豆类","辣味",true,"闻着就香，谢谢老板！"),
        new("wire","废线分拣员","刚卖了批废铜线，改善下伙食，来份咸口的菌类菜吧。","菌类","咸味",null,"真香，谢了！"),
        new("porter","冷库搬运工","在冷库里冻半天了，给我来一盘鲜口的肉菜暖暖身子，不要辣。","肉","鲜味",false,"吃着真暖和，谢谢老板！","辣味"),
        new("egg","老移民","你好，好久没吃过蛋了，帮我做一盘淡咸口的蛋料理吧。","蛋","淡咸",false,"味道很怀念，谢谢你。"),
        new("tank","育苗池看守","你好，帮我打包一份咸口的鱼卵料理，带回值班室吃。","鱼卵","咸味",true,"看着不错，谢谢。"),
        new("hydro","水培站技术员","天天在温室里啃干粮，给我来份酸口蔬菜换换口味吧。","蔬菜","酸味",null,"新鲜开胃，谢了！"),
        new("editor","上层区编辑","你好，今晚要加班排版，麻烦帮我打包一份甜口的石头果料理带走。","石头果","甜味",true,"正好带回办公室吃，谢谢。",upper:true),
        new("laundry","洗衣房领班","今晚活多，帮我打包份辣口面条，干完这批活当夜宵。","面条","辣味",true,"好嘞，谢了老板！"),
        new("wedding","上层区礼仪顾问","你好，帮我做一盘清淡的水培菜，待会有重要场合，千万别放葱。","水培","清淡",false,"很清爽，非常感谢。","葱",upper:true),
        new("lottery","上层区暴发户","搬去上层区之后倒怀念起老地方的饭了，来份咸口主食吧！","主食","咸味",false,"还是这口实在，谢啦！",upper:true),
        new("beam","结构维修工","今天得在承重梁上蹲一整天，帮我打包份鲜口谷物饭，干活不能沾酒。","谷物","鲜味",true,"分量够足，谢了。",avoidLiquid:"酒类"),
        new("patrol","治安部巡逻员","马上轮夜班了，帮我打包份苦口豆子提提神，别加咖啡因，我自己带了。","豆类","苦味",true,"谢谢配合，我去巡逻了。",avoidLiquid:"咖啡因"),
        new("valet","上层区随行仆从","你好，我家雇主想尝尝下层区家常主食，要求清淡、不能有任何杂质。","主食","清淡",false,"非常整洁，多谢。",upper:true,avoidLiquid:"杂质"),
        new("night","诊所接线员","刚下夜班，想吃盘甜口水果放松一下，别加任何梦系成分就行。","水果","甜味",false,"甜丝丝的很舒服，谢谢。",avoidLiquid:"梦系"),
        new("ferry","渡船售票员","你好，有鲜口的鱼肉菜吗？随便什么装法都行，赶着下一班船。","鱼","鲜味",null,"味道不错，谢了！"),
        new("refinery","精炼厂化验员","刚下班不想再闻化工味了，给我来份酸口的叶菜，别带工业成分。","叶菜","酸味",null,"清爽多了，谢谢。",avoidLiquid:"工业"),
        new("juice_shift","管路巡检员","这口水里能尝出点果味，我就当今天领了水果。","","",null,
            "谢了，剩下的我带给接班的。",anyEdible:true,drink:new("果汁≥0.1%",DrinkTuning.SevereDilution)),
        new("juice_school","夜校讲师","今天发了课时费，来杯奶茶，加点珍珠。没茶的话，果汁浓点也成。","","",null,
            "这一口能顶两节课。",drink:new("果汁≥1% 或奶茶",DrinkTuning.Dilute,acceptTea:true)),
        new("coffee_tug","拖船领航员","轮班表上说我睡过了。劳驾，给我拿几瓶咖啡。","","",null,
            "封好了？行，我带上船。",drink:new("咖啡原料≥25%",coffee:true)),
        new("meal_deck","货舱看守","今天我替大伙儿捎饭。有什么熟菜就装什么，再捎几瓶果味水或奶茶。","","",null,
            "够我拎一趟了，谢谢。",anyEdible:true,drink:new("果汁≥0.1% 或奶茶",DrinkTuning.SevereDilution,only:false,acceptTea:true)),
        new("meal_relay","中继站值班员","给我打包一份咸口主食，另来点咖啡。先包好哪样我先付哪样。","主食","咸味",true,
            "这下不用再拿口粮棒搅咖啡了。",drink:new("咖啡原料≥25%",coffee:true,only:false)),
        new("juice_cabin","客舱采购员","客人看到配料表才肯喝。请给我水果和乳制品调的饮料。","","",null,
            "封口很漂亮，我拿走了。",upper:true,drink:new("水果、乳制品各≥25% · ≥95分",required:new[]{"水果","乳制品"},minScore:95)),
        new("juice_charter","包船来的果园主","采购员捎来的那杯我喝了。我包了艘船过来，再尝尝你们用营养果调的苹果汁。","","",null,
            "我让船长把你家的坐标存下来了。",upper:true,drink:new($"苹果、营养果各≥25% · 果汁≥50% · ≥{CharterRule.SampleScore}分",0.5m,
                new[]{"苹果","营养果"},charter:true,minScore:CharterRule.SampleScore)),
        // Append only. Existing saves use the earlier seat numbers.
        new("joint","舱缝焊工","师傅，来盘饺子。咸点儿好，我这班出了三件衣服的汗。","饺子","咸味",false,
            "还是你捏的边好。我们那边漏一个就得写报告。"),
        new("shuttle","摆渡车司机","包子还有吗？帮我封一份带走，馅鲜点。车上不许吃，我得趁乘客上来前吃完。","包子","鲜味",true,
            "谢了。要是有人问，我没在你这儿停过。"),
        new("archivist","上层区档案修复师","给我煮一盘面条，淡淡的咸味就好。昨天修了本旧食谱，读到半夜。","面条","淡咸",false,
            "原来那一页是油渍。我还以为是插画。",upper:true),
        new("tea_worker","夜班茶水工","刚熬完夜班，嘴里发干，给我拿瓶泡得够味的茶饮解解乏。","","",null,
            "喝着顺口，回头还找你拿。",drink:new("茶类≥15% · ≥95分",required:new[]{"茶"},minScore:95)),
        new("milktea_clerk","前台文员","午休就想喝口甜润的奶茶，有现成封好的吗？","","",null,
            "哇，茶香和奶味刚刚好，太赞了！",drink:new("茶≥15%+乳制品≥25% · ≥120分",required:new[]{"茶","乳制品"},minScore:120)),
        new("fruittea_courier","冷链骑手","外面热得要命，来瓶冰透的鲜果茶，喝完还得跑下一单！","","",null,
            "冰凉爽口，活过来了！",drink:new($"茶≥15%+水果≥25% · 冷饮{DrinkTuning.ColdMin}–{DrinkTuning.ColdMax}°C · ≥120分",required:new[]{"茶","水果"},minScore:120,coldOnly:true)),
        new("hotdrink_captain","外勤舰长","舱外温差大，靠港就想喝杯滚烫像样的宇宙热饮。做得够火候我照单全收！","","",null,
            "温度正好，喝完浑身暖和。坐标我记下了！",upper:true,drink:new($"热饮{DrinkTuning.HotMin}–{DrinkTuning.HotMax}°C · ≥150分",minScore:150,hotOnly:true)),
        new("iron_smelter","冶炼工","一闻见炉边这股味，我就想家。","","",null,"干完这班又有劲了。谢了！"),
        new("iron_guest","嗜铁旅客","听说这里能给汤加铁粉？","","",null,"口感正好，给你钱。"),
        new("jelly_fisher","收网工","刚收了网，想吃碗鱼冻。就用昨晚盛汤的那只碗，别给我热。","","",null,"收工有这口凉的，值了。"),
        new("pudding_commuter","早班乘客","首班电梯快到了，来份冷藏过夜的布丁，我端着走。","","",false,"赶上了！正好在电梯里吃完。"),
        new("fish_filter","养殖舱换滤工","刚换完一舱滤芯。闻见煎鱼味，还以为回了宿舍。","鱼","咸味",null,
            "换个口味也好，我带着去接班。"),
        new("fish_medic","远航船医","船上吃饭，最怕一口咬下去满舱飞渣。","鱼","鲜味",null,
            "这份我也吃得惯，谢谢。"),
        new("fish_alumnus","上层寄宿学校毕业生","毕业这么久，最想念的还是学校周五的午饭。","鱼卵","清淡",null,
            "换道拿手菜尝尝，也挺好。",upper:true),
        new("thawed_father","刚解冻的父亲","刚从冷冻舱出来，想喝碗热鱼汤。","","",null,"暖和多了，谢谢。"),
        new("banquet_taster","上层区宴会供货商","今天不送货，替宴会试道菜。请用一整个 Earth™ 苹果。","苹果","果香",null,
            "我去把这道菜写进宴会单。",upper:true),
        new("voice_actor","退休广告配音员","营养果，合成植物油……这句广告我念了半辈子。给我来一份，放足五毫升。","营养果","甜味",null,
            "嗓子退了休，舌头还认得这个味儿。"),
        new(BulkOrder.Shift,"装卸队领班","上回为了哪盒肉多，卸货晚了四十分钟。","","",true,BulkOrder.Complete(BulkOrder.Shift)),
        new(BulkOrder.Ward,"轨道医院陪护员","今天有两个人能自己拿勺了。","","",true,BulkOrder.Complete(BulkOrder.Ward)),
        new(BulkOrder.Charity,"慈善宴会承办人","请装得朴素一点。摄影师今天带了很好的灯。","","",true,BulkOrder.Complete(BulkOrder.Charity),upper:true),
        new(LastSupper.Role,"门边的老客",LastSupper.Seat,"鱼","鲜味",null,"谢谢老板。"),
        new(RetirementOrder.Role,"准备收手的老客",RetirementOrder.Hello,"","",null,"就这瓶。",drink:new(RetirementOrder.Request))
    };

    internal string Refusal(FinishedPortion? dish,bool packaged,bool today,int age=0,
        BulkOrder? purchase=null,Func<string,bool>? luxurySource=null)
    {
        if(Father)return "请用碗盛热鱼汤";
        if(Soup) return "请用搪瓷碗端矿汤";
        if(Overnight) return WrongDish; // Only a verified original item can fulfil this order.
        if(dish==null || dish.IsConsumed || dish.IsCharcoal || dish.IsEmpty) return "没有主料";
        if(dish.IsDrink && Drink==null) return "只买料理";
        if(Retirement&&dish.IsDrink)return RetirementOrder.BrokenSeal; // Requires the original bottle.
        if(!dish.IsDrink && Drink?.Only==true) return "只买饮品";
        if(!dish.IsDrink && (dish.IsSeasoningOnly || dish.SolidAmount<=0)) return "没有主料";
        bool Tag(string k)=>dish.Tags.TryGetValue(k,out var n)&&n>0;
        decimal Flavor(string k)=>dish.Tastes.TryGetValue(k,out var n)?n/dish.TotalTasteWeight:0;
        if(Tag("有毒") || (dish.Effects.TryGetValue("有毒",out var poison)&&poison>0)) return "有毒";
        foreach (string key in dish.NativeSolutes.Keys)
        {
            if (!NativeLiquidProfiles.All.TryGetValue(key, out var profile)) continue;
            if (profile.Category == "危险") return "危险成分";
            if (profile.Category == "杂物") return "混入杂物";
            if (AvoidLiquid == profile.Category || AvoidLiquid == profile.Name) return "忌"+AvoidLiquid;
        }
        if(Tag("异物")||Tag("线缆")||Tag("腐败")||Tag("变质")||Tag("腐烂")||Tag("生产废渣")||Tag("垃圾")) return "混有异物或变质";
        if(dish.IsDrink)
        {
            if(dish.LooseItems.Count>0) return "混有异物";
            return Drink!.Refusal(dish);
        }
        if((Regular||Supper||Upper&&!Bulk&&!Tasting) && HasRawMeat(dish))return "肉还没熟透";
        if (AnyEdible||Supper)
            return dish.Score < Minimum ? "实在吃不下（<50分）" : "";
        if(Legal && CookedFoodLaw.EvaluatePrototype(dish)!=CookedFoodLegalStatus.Legal) return "不收违禁品";
        if(Avoid!="" && (Tag(Avoid)||Flavor(Avoid)>0)) return "忌"+Avoid;
        if(!AcceptsContainer(packaged)) return packaged?"请装盘":"请真空包装";
        if(Today&&!today) return "只吃当日菜";
        if(Bulk)
        {
            if(dish.Score<Minimum)return $"还差 {Minimum-dish.Score} 分";
            if(dish.Tastes.Values.Any(n=>n/dish.TotalTasteWeight>4m))return "味道过重";
            string issue=(purchase??new BulkOrder(Id)).Check(dish,luxurySource);
            // A raw cold plate repacked without cooking no longer has a heat
            // method. Tell the crew about the raw meat before comparing recipes.
            bool compare=Id==BulkOrder.Shift && dish.LooseItems.Count==0 && dish.Calories>=BulkOrder.MinimumCalories;
            return (issue=="" || compare) && HasRawMeat(dish) ? "肉还没熟透" : issue;
        }
        if(Tasting)
        {
            if(dish.LooseItems.Count>0)return "混有异物";
            if(dish.Score<Minimum)return $"还差 {Minimum-dish.Score} 分";
            if(dish.Tastes.Values.Any(n=>n/dish.TotalTasteWeight>4m))return "味道过重";
            string id=Upper?IngredientOrigin.Apple:IngredientOrigin.Nutrifruit;
            decimal missing=1m-IngredientOrigin.Amount(dish,id);
            if(missing>0)return $"{(Upper?"Earth™苹果":"营养果")}还差 {decimal.Ceiling(missing*1000m)/1000m:0.###} 份";
            if(Upper)return "";
            long oil=IngredientOrigin.OilMicroliters(dish,IngredientOrigin.SyntheticOil);
            return oil<5000?$"合成植物油还差 {(5000-oil)/1000m:0.###} mL":"";
        }
        bool special=UpperWalkIn && dish.Score>=115;
        if(!MatchesMain(dish, Main) && !special && !(CanSwapMain && dish.Score>=SwapScore) && !(UpperWalkIn && dish.Score>=100 && Likes(dish)) &&
            !(Flexible && (dish.Score>=(Rested(dish,age)?85:100) || dish.Score>=70 && Likes(dish)))) return Main+"不足";
        if(dish.Score<Minimum) return Upper ? "火候还差点" : "实在吃不下";
        if(dish.Tastes.Values.Any(n=>n/dish.TotalTasteWeight>(Preference?6.5m:4m))) return "味道过重";
        return special||Preference||Likes(dish) ? "" : "要"+Taste;
    }

    // A cold vegetable must not lower a cooked cut's doneness. Check the
    // pieces themselves and the centre of filled dough, never the dish name.
    private bool HasRawMeat(FinishedPortion dish)=>LeastCookedMeat(dish).Cook<100;
    internal (double Cook,string Part) LeastCookedMeat(FinishedPortion dish)
    {
        (double Cook,string Part) least=(100d,"肉");
        foreach(var part in dish.Preparation)
        {
            if(part.Amount<=0)continue;
            if(part.Dough is {MeatFraction:>0,Cook:<100} filling)
            {
                if(filling.Cook<least.Cook)least=(filling.Cook,filling.FillCook<=filling.SkinCook?"馅心":"面皮");
                continue;
            }
            if(part.Maturity>=100 && part.Dough is not {Cook:<100})continue;
            bool Has(string tag)=>part.IdentityTags?.Contains(tag)??dish.Tags.GetValueOrDefault(tag)>0;
            if(!Has("肉")&&!Has("肉类")&&!Has("鱼肉")&&!Has("内脏"))continue;
            if(Has("罐头") || (Has("加工品")&&Has("配给品")))continue;
            // The three local fish recipes accept the game's nine-tenths
            // stage for fillets. This exception does not apply to a filling.
            if(LocalWish!=null && part.Maturity>=80 && part.Dough==null && Has("鱼")&&!Has("内脏"))continue;
            double cook=Math.Min(part.Dough?.Cook??100,part.Maturity);
            if(cook<least.Cook)least=(cook,part.Name);
        }
        return least;
    }

    internal string RefusalHint(FinishedPortion dish,string reason)
    {
        if(reason=="肉还没熟透")
        {
            var check=LeastCookedMeat(dish);
            if(check.Cook<100)return $"{reason} · {check.Part} {Math.Floor(check.Cook)}%";
        }
        if(reason==Main+"不足" && CanSwapMain && !Flexible && dish.Score<SwapScore)
            return $"{reason} · 换主料还差 {SwapScore-dish.Score} 分";
        if(reason is "火候还差点" or "实在吃不下" or "实在吃不下（<50分）" && dish.Score<Minimum)
            return $"还差 {Minimum-dish.Score} 分";
        return reason;
    }

    private static bool MatchesMain(FinishedPortion dish, string main)
    {
        if (dish.IsMainIngredient(main)) return true;
        string[] aliases = main switch
        {
            "主食" => new[] { "淀粉", "淀粉根", "块茎", "面条", "谷物", "饺子" },
            "淀粉根" => new[] { "块茎", "淀粉", "主食" },
            "块茎" => new[] { "淀粉根", "营养果", "淀粉" },
            "淀粉" => new[] { "淀粉根", "块茎", "主食", "面条" },
            "蔬菜" => new[] { "叶菜", "茄果", "块茎", "草本" },
            "叶菜" => new[] { "蔬菜", "草本" },
            "草本" => new[] { "叶菜", "蔬菜" },
            "肉" => new[] { "大块肉", "碎肉", "动物肉", "拟肉", "合成蛋白", "血制品", "内脏" },
            "合成蛋白" => new[] { "肉", "拟肉", "豆类" },
            "鱼" => new[] { "鱼肉", "水产", "鱼卵" },
            "豆类" => new[] { "植物蛋白", "发酵豆腐" },
            "水果" => new[] { "苹果", "营养果", "浆果", "果制品", "荚果", "石头果" },
            "苹果" => new[] { "水果" },
            "果制品" => new[] { "水果", "浆果", "荚果" },
            "荚果" => new[] { "水果", "果制品" },
            "石头果" => new[] { "水果" },
            "菌类" => new[] { "拟肉" },
            "乳制品" => new[] { "代乳", "乳粉" },
            "谷物" => new[] { "主食", "面条", "淀粉" },
            "面条" => new[] { "主食", "淀粉", "谷物" },
            _ => Array.Empty<string>()
        };
        return aliases.Any(dish.IsMainIngredient);
    }

    private bool Likes(FinishedPortion dish)=>MealFlavor.Likes(dish,Taste);
}
#endif

