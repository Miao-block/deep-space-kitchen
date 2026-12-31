#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static readonly string[] idleComments =
    {
        "老板，协会给我装了个学做菜的脑子，没装网线。你是我唯一的教材。",
        "镜头有点蒙油烟了，不过还能看清锅里。",
        "有空去把台面和排风修一下，做菜顺手得多。",
        "把厨师证摆进展示柜吧，老板。光我一个看你炒菜，你又收不着钱。",
        "菜炒好记得趁热盛盘，留在锅里余热还会继续加热。"
    };

    // Player-initiated remarks. Never change fire, food, orders or prices.
    private static string Comment()
    {
        for (int i=0;i<2;i++)
        {
            int n=(watchNext+i)%2;
            if (!wall.CanHeat(n) || Wok(n) is not { } wok || !CookingGameplay.TryGetPan(wok,out var p)) continue;
            watchNext=1-n;
            return (n==0 ? "一号灶　" : "二号灶　")+Remark(p);
        }
        nextClickRow=smallTalk+1;
        string comment=idleComments[smallTalk];
        smallTalk=(smallTalk+1)%idleComments.Length;
        return comment;
    }

    // Manual rows start with the five no-pot lines, then the fifteen context lines.
    private static string ClickLine(int row,string line)
    {
        nextClickRow=row;
        return line;
    }

    private static string Remark(Pan p)
    {
        if (p.Seasonings.Any(s=>s.Name is "放射性调味盐" or "放射性调味盐（食盐）"))
            return ClickLine(6,"等等，画面全是雪花噪点，你往锅里撒了放射性盐吗？");
        if (p.Ingredients.Any(f=>f.CharcoalReady))
            return ClickLine(7,"里面有食材已经烧透成炭了，再不盛出来可就全糊了。");
        if (p.Ingredients.Count==0 && p.LooseItems.Count>0 && p.LiquidMicroliters==0)
            return ClickLine(8,"锅里放的这些不是正经食材吧，可没法当菜卖。");
        if (p.Ingredients.Count==0 && p.Seasonings.Count>0 && p.LiquidMicroliters==0)
            return ClickLine(9,"锅里只有调料没有主料，干炒调料可交不了单。");
        if (p.Tastes.TryGetValue("咸味",out var salt) && salt>0 && salt>=5m*p.TotalTasteWeight)
            return ClickLine(10,"这锅盐放得太重了，客人吃了怕是得猛灌水。");
        if (p.Ingredients.Any(f=>f.Thermal.Charring>=20) && p.Heat!=HeatLevel.Off)
            return ClickLine(11,"锅底已经开始冒焦烟了，赶紧用锅铲翻一翻！");
        if (p.HasBroth && p.LiquidMicroliters>0 && p.LiquidMicroliters<1000)
            return ClickLine(12,"锅里的汤快收干了，留意别烧糊。");
        if (p.HasBroth)
            return ClickLine(13,"高汤香气出来了，火候控制好就行。");
        if (p.Heat==HeatLevel.Off && p.BodyTemperatureCelsius>95)
            return ClickLine(14,"火虽然关了，锅体余热还很高，小心继续焖糊。");
        if (p.Ingredients.Count==0 && p.LiquidMicroliters==0 && p.Seasonings.Count==0)
            return p.Heat==HeatLevel.Off ? ClickLine(15,"空锅架好了，直接拖食材和调料进来就能开炒。") : ClickLine(16,"锅里还空着呢，别一直干烧。");
        if (p.Ingredients.Count==6)
            return ClickLine(17,"锅里已经放满六样食材了，再放可就装不下了。");
        if (p.Ingredients.Count>1)
            return ClickLine(18,"锅里食材挺多，勤翻炒受热更均匀。");
        return p.IsCovered ? ClickLine(19,"盖着盖子焖得快，别忘了算好时间开盖。") : ClickLine(20,"目前火候正常，继续留意熟度就行。");
    }
}
#endif
