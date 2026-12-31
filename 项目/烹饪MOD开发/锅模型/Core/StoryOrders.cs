namespace ProbablyStolenCooking.Core;

public enum StoryStep { Mine, Sister, Queue, Payday, Partners, Father }

// An order describes this visit alone. No dish, receipt or remaining wallet
// is stored here. The day selector never mutates the customer's progress.
public sealed class StoryOrder
{
    public string Role {get;}
    public StoryStep Step {get;}
    public int Stage {get;}
    public int Day {get;}
    public int Seat {get;}
    public int Plates=>Step==StoryStep.Partners?2:1;
    public int Drinks=>0;
    public string Recipient=>Step switch{StoryStep.Sister=>"姐姐",StoryStep.Partners=>"搭班人",_=>""};
    public bool Bowl=>Step==StoryStep.Father;
    private StoryOrder(string role,StoryStep step,int stage,int day,int seat)
    {Role=role;Step=step;Stage=stage;Day=day;Seat=seat;}

    public static int Length(string role)=>role switch{"mine"=>2,"shift"=>3,"thawed_father"=>1,_=>0};

    public static StoryOrder? Select(string role,uint seed,int day,int seat,int count,int stage,int lastDay,bool returning=false)
    {
        if(day<=0||seat<0||seat>=count||seat==0&&count>1||stage<0||stage>=Length(role)||
            lastDay<0||lastDay>=day)return null;
        if(returning ? stage==0||lastDay<=0||day-lastDay<3 :
            role!="thawed_father"&&((seed^(uint)day^(uint)seat)&1)!=0)return null;
        var step=role switch
        {
            "mine"=>stage==0?StoryStep.Mine:StoryStep.Sister,
            "shift"=>stage switch{0=>StoryStep.Queue,1=>StoryStep.Payday,_=>StoryStep.Partners},
            _=>StoryStep.Father
        };
        return new(role,step,stage,day,seat);
    }

    public const string SoupRequest="热鱼汤 ≥50°C · 不辣，不带颗粒";
    public string Request=>Step switch
    {
        StoryStep.Mine=>"鱼卵配粗切淀粉根，咸口少油，不放肉",
        StoryStep.Sister=>"替姐姐买 · 鱼卵配粗切根，咸口少油，无肉无焦边",
        StoryStep.Queue=>"少油的淀粉根",
        StoryStep.Payday=>"淀粉根加鱼卵，少油",
        StoryStep.Partners=>"替搭班人带一份 · 淀粉根共两份",
        _=>SoupRequest
    };
    public string Greeting=>Step switch
    {
        StoryStep.Mine=>"今天不吃辣的了。鱼卵配淀粉根，锅边那几块焦香的留给我。",
        StoryStep.Sister=>"今天是替姐姐买。她跟我吃一样的，就是见不得焦边。",
        StoryStep.Queue=>"还没叫到我的号，来份少油的淀粉根吧，吃完接着等。",
        StoryStep.Payday=>"上趟工钱结清了。还是少油的淀粉根，今天舍得添鱼卵了。",
        StoryStep.Partners=>"搭班的小伙子替我排着队呢。两份淀粉根，一人一份，先好一份就先结。",
        _=>"刚从冷冻舱出来，手还抖。给我盛碗热鱼汤吧，一点辣的都别放。"
    };

    public string Reply(bool preferred)=>(Step,preferred) switch
    {
        (StoryStep.Mine,true)=>"就爱根上这圈焦边。小时候可抢不过我姐。",
        (StoryStep.Mine,false)=>"咸味正好。下回锅边那块也给我留着。",
        (StoryStep.Sister,true)=>"我姐小时候总抢走焦边，原来是怕我吃了胃疼。她自己从来不爱吃。",
        (StoryStep.Sister,false)=>"姐姐以前抢焦边，是想把最软的留给我。这回换我挑给她。",
        (StoryStep.Queue,true)=>"一点不腻，吃完这盘，还能撑到下午叫号。",
        (StoryStep.Queue,false)=>"有这份垫着，等得住了。",
        (StoryStep.Payday,true)=>"鱼卵这么足！总算尝出发薪日的滋味了。",
        (StoryStep.Payday,false)=>"还是这口淀粉根，添点鱼卵就香多了。",
        (StoryStep.Partners,true)=>"两份都合口味。今天我也能请人吃顿饭了。",
        (StoryStep.Partners,false)=>"齐了。这一份给他，那一份我趁热吃。",
        (_,true)=>"鱼肉切得这么细。女儿小时候不肯吃整块鱼，我也这样熬给她喝。",
        _=>"这口热汤下去，手暖了。以前我女儿也爱捧着碗暖手。"
    };

    // Safety and the physical container are checked by the caller. These
    // requirements replace the usual personal order, including its flavours.
    public string Check(FinishedPortion food,out bool preferred)
    {
        preferred=false;
        if(food.IsConsumed||food.IsCharcoal||food.IsEmpty||food.IsDrink)return "这份不能吃";
        if(Bowl)
        {
            if(food.WaterMicroliters<=0||food.FishWaterUl<=0)return "请用鱼肉熬汤";
            if(food.Tastes.GetValueOrDefault("辣味")>0)return "汤里别放辣";
            if(food.TemperatureCelsius<50)return "汤凉了，请回锅热到 50°C";
            preferred=food.FineFishWaterUl>0;
            return "";
        }
        var pieces=food.Preparation.Where(p=>p.Amount>0).ToArray();
        var roots=pieces.Where(p=>p.IdentityTags?.Contains("淀粉根")==true).ToArray();
        if(roots.Length==0)return "缺淀粉根";
        decimal eggs=pieces.Where(p=>p.IdentityTags?.Contains("鱼卵")==true).Sum(p=>p.Amount);
        if(Step is StoryStep.Mine or StoryStep.Sister or StoryStep.Payday && eggs<=0)return "缺鱼卵";
        if(Step!=StoryStep.Partners&&food.OilMicroliters>5000m*food.SolidAmount)return "少放油，每份主料最多 5 mL";
        if(Step is StoryStep.Mine or StoryStep.Sister)
        {
            if(roots.Any(r=>r.Cut!=CutLevel.RoughChopped))return "淀粉根要粗切";
            if(food.Tags.GetValueOrDefault("肉")>0||pieces.Any(p=>p.IdentityTags?.Contains("肉")==true))return "这份别放肉";
            if(!MealFlavor.Likes(food,"咸味"))return "咸味还不够";
            if(Step==StoryStep.Sister&&pieces.Any(p=>p.Charring>=10))return "姐姐那份不能有焦边";
        }
        preferred=Step switch
        {
            StoryStep.Mine=>roots.Any(p=>p.Charring>=10)&&pieces.All(p=>p.Charring<50),
            StoryStep.Sister=>pieces.All(p=>p.Charring==0),
            StoryStep.Payday=>eggs>=food.SolidAmount/4,
            _=>MealFlavor.Likes(food,"咸味")
        };
        return "";
    }
}
