namespace ProbablyStolenCooking.Core;

public enum SupperVisit { None, Ordinary, Farewell, Again, Messenger }

// The clock starts at the first goodbye, even if the customer never buys food.
// Only a finished introduction or message marks those conversations as heard.
public sealed class LastSupper
{
    public const string Role="last_supper", Messenger="taster", Hometown="fish_medic";
    public const string Order="鱼肉≥25%配淀粉根，也收别的熟菜 · 菜分≥50";
    public string Run {get;set;}="";
    public string Cake {get;set;}="";
    public int Met {get;set;}
    public int Farewell {get;set;}
    public int Revisit {get;set;}
    public int Heard {get;set;}
    public bool Retrial {get;set;}

    public bool Valid(string run)=>Run==run&&run.Length>0&&Cake==Hometown&&Met>0&&
        (Farewell==0?Revisit==0&&Heard==0&&!Retrial:
         Farewell>Met&&(Revisit==0||Revisit>Farewell&&Revisit-Farewell<3)&&
         (Heard==0||Heard>Farewell&&Heard-Farewell>=3));

    public SupperVisit Due(int day,bool firstDraw)
    {
        if(day<=0||Heard>0)return SupperVisit.None;
        if(Met==0)return firstDraw?SupperVisit.Ordinary:SupperVisit.None;
        if(Farewell==0)return day-Met>=3?SupperVisit.Farewell:SupperVisit.None;
        if(day-Farewell>=3)return SupperVisit.Messenger;
        return day>Farewell&&Revisit==0?SupperVisit.Again:SupperVisit.None;
    }

    public bool Record(SupperVisit visit,int day,bool retrial=false)
    {
        if(visit==SupperVisit.None||visit!=Due(day,true))return false;
        switch(visit)
        {
            case SupperVisit.Ordinary: Met=day;Cake=Hometown;break;
            case SupperVisit.Farewell: Farewell=day;Retrial=retrial;break;
            case SupperVisit.Again: Revisit=day;break;
            case SupperVisit.Messenger: Heard=day;break;
        }
        return true;
    }

    public static string Wallet(int money)=>$"手里还剩 {money}₵";
    public const string Seat="老板，门边那张凳子有人坐吗？我得看着点儿船。";
    public const string Home="我老家拿鱼肉拌淀粉根烙饼。船一靠岸，半条街都是香的。";
    public const string Usual="今天随便来份热饭。下回还坐这儿。";

    public const string Goodbye="明早他们来提人。这顿饭，兴许就是我的断头饭了。";
    public const string Recipe="想再吃回鱼饼。鱼肉占四分之一，剁成极细末，淀粉根切末拌进去。别煎焦了。";
    public static string Reply(FishCakeMatch match)=>match switch
    {
        FishCakeMatch.Favorite=>"鱼肉打得这么细……我换牙那阵，娘就专给我做这样的。",
        FishCakeMatch.Local=>"就是这个味。我娘一翻面，我就伸手偷，烫得直甩手。",
        _=>"有口好饭吃，心里就踏实了。明儿还给我留个位子吧。"
    };

    public (string First,string Second) Message()=>Retrial
        ? ("门边坐的那位托我捎句话。他的案子发回去重审了。","他说，那张凳子先借别人坐，等他回来再还。")
        : ("昨天押人的船靠港，我见着你那位老客了。","他说这趟船路过老家。隔着舷窗，也能看一眼海。");
}
