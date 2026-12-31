namespace ProbablyStolenCooking.Core;

// Only these dates cross visits. A forecast, an unserved queue entry and
// looking at the same ticket again never consume the next invitation.
public sealed class PlainBanquet
{
    public string Run { get; set; }="";
    public int OrdinaryDay { get; set; }
    public int ThemeDay { get; set; }
    public int ServantDay { get; set; }
    public bool Valid(string run)=>Run==run&&run.Length!=0&&OrdinaryDay>=0&&ThemeDay>=0&&ServantDay>=0&&
        (ThemeDay==0||OrdinaryDay>0&&ThemeDay!=OrdinaryDay);
    public bool Due(int today)=>OrdinaryDay>ThemeDay&&today>OrdinaryDay&&ServantDay!=today;
    public void Visited(int day,bool theme)
    {
        if(day<=Math.Max(OrdinaryDay,ThemeDay))return;
        if(theme){if(Due(day))ThemeDay=day;}
        else if(OrdinaryDay<=ThemeDay)OrdinaryDay=day;
    }

    public const string Food="家常菜或点心",Drink="普通饮品",Luxury="宴会拒绝奢侈品";
    public const string Request=Food+"、"+Drink+"各一份 · 不收奢侈品";
    public const string Fancy="老板，挑套最漂亮的进口餐。今晚主人要请一桌贵客。";
    public const string Change="等等，主人捎话来了……今晚办拾荒宴，照下层区的吃法来。";
    public const string Order="一道家常熟菜，换成点心也行。再来一份普通饮品。";
    public const string Limit="铁盘我们自己带。菜里、杯里，都别放奢侈品。";
    public const string Bargain="就这个价？账单我得收好，免得他们不信。";
    public const string Decline="这可不成。主人连鱼子酱的罐子都认得。";
    public const string Full="吃的喝的齐了。今晚总算能趁热开席了。";
    public const string Part="这份我先带走。余下的，我去隔壁街问问。";
}
