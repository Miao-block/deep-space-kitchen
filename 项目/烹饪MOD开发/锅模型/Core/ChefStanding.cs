namespace ProbablyStolenCooking.Core;

/// <summary>One record per cook. All internal values are twentieths; opening points never change during a service.</summary>
public sealed class ChefStanding
{
    public const int Scale=20, Initial=-20, Maximum=200;
    public int Day {get;set;}
    public int Units {get;set;}=Initial*Scale;
    public int OpeningUnits {get;set;}=Initial*Scale;
    public int CreditUnits {get;set;}
    public string[] Receipts {get;set;}=Array.Empty<string>();
    // Truncation towards zero would let a chef into the market at -0.95.
    public int Points=>Whole(Units);
    public int OpeningPoints=>Whole(OpeningUnits);
    private static int Whole(int value)=>(int)Math.Floor(Math.Clamp(value,Initial*Scale,Maximum*Scale)/(decimal)Scale);

    public void Open(int day)
    {
        if(day<=0||day<=Day)return;
        // A late career change does not give a free week of previous turnover.
        long elapsed=Day<=0?1:(long)day-Day;
        CreditUnits=(int)Math.Min(287,Math.Clamp(CreditUnits,0,287)+41*elapsed);
        Units=Math.Clamp(Units,Initial*Scale,Maximum*Scale);
        OpeningUnits=Units;
        Receipts=Array.Empty<string>();
        Day=day;
    }

    // Only actual receipts reach here. False means a completed meal reviewed
    // negatively, never a failed sale. A rejected preview has no receipt.
    public int Settle(int day,string receiptId,bool positive)
    {
        if(day<=0||day<Day||string.IsNullOrWhiteSpace(receiptId))return 0;
        Open(day);
        var old=Receipts??Array.Empty<string>();
        if(Array.IndexOf(old,receiptId)>=0)return 0;
        Receipts=old.Append(receiptId).ToArray();
        int before=Math.Clamp(Units,Initial*Scale,Maximum*Scale);
        int used=positive?Math.Min(49,Math.Clamp(CreditUnits,0,287)):0;
        CreditUnits=Math.Clamp(CreditUnits,0,287)-used;
        Units=Math.Clamp(before+(positive?1+used:-10),Initial*Scale,Maximum*Scale);
        return Units-before;
    }

    // The same percentile progresses monotonically across the six bands.
    // Rolling one seat at a time would make an opening preview unstable.
    private static (int Low,int High,int Start,int Width) Band(int rep)=>rep switch
    {
        <0=>(1,2,-20,20), <40=>(1,3,0,40), <80=>(2,3,40,40),
        <120=>(2,4,80,40), <160=>(3,5,120,40), _=>(3,6,160,40)
    };

    // Chance per ten thousand of having AT LEAST n regular seats.
    private static int Threshold(int rep,int n)
    {
        rep=Math.Clamp(rep,Initial,Maximum);
        var (low,high,start,width)=Band(rep);
        if(n<=low)return 10000;
        if(n>high)return 0;
        int pct=(rep-start)*10000/width;
        return (low,high,n) switch
        {
            (1,2,2)=>1250+pct/4,
            (1,3,2)=>3750+pct*5/8,
            (1,3,3)=>500+pct/5,
            (2,3,3)=>2500+pct/4,
            (2,4,3)=>5000+pct/2,
            (2,4,4)=>500+pct/4,
            (3,5,4)=>3000+pct*2/5,
            (3,5,5)=>500+pct/4,
            (3,6,4)=>7000+pct/5,
            (3,6,5)=>3000+pct*3/10,
            _=>500+pct/4
        };
    }

    public static int ExpectedSeats(int reputation)
    {
        int mean=0;
        for(int i=1;i<=6;i++)mean+=Threshold(reputation,i);
        return mean;
    }

    public static int Seats(int reputation,int draw)
    {
        int n=1;
        draw=Math.Clamp(draw,0,9999);
        while(n<6&&draw<Threshold(reputation,n+1))n++;
        return n;
    }

    public static int MenuSlots(int reputation)=>reputation switch
    {
        <40=>3,<80=>4,<120=>5,<160=>6,<200=>7,_=>8
    };
}
