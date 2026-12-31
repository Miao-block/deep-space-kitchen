namespace ProbablyStolenCooking.Core;

public enum RetirementStage { Contact, Booked, Delivered, Heard }

// The first appointment is permanent. The last activity day only keeps
// arrivals and replies on different business days from their triggers.
public sealed class RetirementOrder
{
    public const string Role="retiring_guest";
    public const string Request="原封高度粮食酒 1 瓶 · 纯麦 500 mL · 45%";
#if COOKING_DISABLE_GRAIN_EXCHANGE
    public const string BrokenSeal="这瓶封签不对，我只收原封的高度粮食酒。";
#else
    public const string BrokenSeal="封签不对。后柜台只放一瓶纯麦原酒，拨维修站电话找退休厨师寄换。";
#endif
    public const string Later="今天先不拿了。下回还托接头人找你。";

    public string Run {get;set;}="";
    public int FirstDay {get;set;}
    public int LastDay {get;set;}
    public RetirementStage Stage {get;set;}

    public bool Valid(string run)=>Run==run&&run.Length>0&&LastDay>0&&FirstDay>=0&&FirstDay<=LastDay&&
        Stage is >=RetirementStage.Contact and <=RetirementStage.Heard&&(Stage==RetirementStage.Contact||FirstDay>0);
    public bool Due(int day)=>Stage==RetirementStage.Booked&&day>LastDay;
    public bool Book(int day)
    {
        if(day<LastDay||Stage!=RetirementStage.Contact)return false;
        if(FirstDay==0)FirstDay=day;
        LastDay=day;Stage=RetirementStage.Booked;
        return true;
    }
    public bool Cancel(int day)
    {
        if(Stage!=RetirementStage.Booked||day<LastDay)return false;
        LastDay=day;Stage=RetirementStage.Contact;
        return true;
    }
    public bool Delivered(int day)
    {
        if(!Due(day))return false;
        LastDay=day;Stage=RetirementStage.Delivered;
        return true;
    }
    public bool Heard(int day)
    {
        if(Stage!=RetirementStage.Delivered||day<=LastDay)return false;
        LastDay=day;Stage=RetirementStage.Heard;
        return true;
    }
    public bool SavedForMe(int? brewed)=>brewed is >0&&brewed<FirstDay;

    public const string Introduce="有个老朋友要金盆洗手，想请几个人喝最后一杯。";
    public const string Ask="他托我来问问，能留一瓶原封的高度粮食酒吗？";
    public const string Hello="酒给我留着呢？我今晚请两桌人。";
    public const string Friends="一桌是救过我命的朋友，一桌是差点要了我命的仇人。";
    public const string Finish="喝完这一杯，我就洗手不干了。";
    public const string Inspect="纯麦的，四十五度，原封的半升装。新酒也行。";
    public static (string First,string Second) Reply(bool old)=>old
        ? ("酿好这瓶酒的时候，我还没托人来问呢。","原来我也有个朋友，早早就替我留了一瓶。")
        : ("这瓶开得正是时候。","回头我把两张桌子拼一块儿，省得挨个敬。");
    public const string Return="上回那顿酒，朋友都到了，仇人也一个没少。";
    public const string Result="第一瓶还没喝完，他们就吵起下回该谁请了。";
}
