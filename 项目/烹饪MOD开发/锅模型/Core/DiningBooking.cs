namespace ProbablyStolenCooking.Core;

public enum GroupDining { Dock, Repairs, Hospital, Security, Freight, Business, Banquet }
public enum BookingState { Offered, Accepted, Declined, Cancelled, Paid }

/// <summary>The day on a booking is the day of service. The shop, day and organisation identify a single offer.</summary>
public sealed class DiningBooking
{
    public GroupDining Kind {get;set;}
    public int Day {get;set;}
    public int People {get;set;}
    public int Total {get;set;}
    public string Shop {get;set;}="";
    public BookingState State {get;set;}
    public string PersonalId {get;set;}="";
    public bool Personal=>!string.IsNullOrEmpty(PersonalId);
    public bool Banquet=>!Personal&&Kind is GroupDining.Business or GroupDining.Banquet;
    public string Key=>Shop+"/"+Day+"/"+(Personal?"guest-"+PersonalId:((int)Kind).ToString());
    public string Title=>PersonalId switch
    {
        "museum"=>"上层区馆长（专程）",
        "fund"=>"上层区基金理事（专程）",
        _=>Range(Kind).Name
    };

    private (int Main,int Cold,int Drink) Minimum=>Personal? (250,140,140):Kind switch
    {
        GroupDining.Banquet=>(250,140,140),
        GroupDining.Business=>(145,110,110),
        _=>(50,0,0)
    };

    public string Requirements=>Personal
        ?$"主菜 {Minimum.Main} 分起，冷盘和饮品 {Minimum.Drink} 分起。按实付，吃多少算多少。":
        Banquet?$"每人 · 主菜{Minimum.Main}分/1份/180千卡 · 冷盘{Minimum.Cold}分/0.4份 · 饮品{Minimum.Drink}分":
        $"每人一盒 · 真空封装 · 至少{Minimum.Main}分/1.5份主料/250千卡"+(Kind==GroupDining.Hospital?" · 细切":"");
    public string Request=>Personal
        ?$"{Title}，主菜 {Minimum.Main} 分起，冷盘和饮品 {Minimum.Drink} 分起。带了 {Total}₵，吃多少付多少。":
        Banquet?$"{Title}，{People} 位。每人主菜 {Minimum.Main} 分起，冷盘 {Minimum.Cold} 分起，饮品 {Minimum.Drink} 分起，整席 {Total}₵。":
        $"{Title}，真空餐 {People} 盒。每盒主料至少 1.5 份、250 千卡，共 {Total}₵。"+
        (Kind==GroupDining.Hospital?"值班餐要细切。":"");

    public static (string Name,int MinPeople,int MaxPeople,int MinTotal,int MaxTotal) Range(GroupDining kind)=>kind switch
    {
        GroupDining.Dock=>("码头装卸组",3,6,450,1200),
        GroupDining.Repairs=>("维修班组",4,8,800,1800),
        GroupDining.Hospital=>("医院值班人员",4,10,1000,2500),
        GroupDining.Security=>("安保部门",6,12,1200,3000),
        GroupDining.Freight=>("货运飞船",8,20,1500,4000),
        GroupDining.Business=>("商务接待",2,6,2000,5000),
        GroupDining.Banquet=>("私人宴席",1,4,3000,8000),
        _=>("",0,0,0,0)
    };

    public bool Valid()
    {
        if(Personal)return (PersonalId is "museum" or "fund")&&Day>0&&People==1&&Total is >=2500 and <=5000&&
            State is >=BookingState.Offered and <=BookingState.Paid;
        var bounds=Range(Kind);
        return Day>0&&bounds.MinPeople>0&&People>=bounds.MinPeople&&People<=bounds.MaxPeople&&
            Total>=bounds.MinTotal&&Total<=bounds.MaxTotal&&State is >=BookingState.Offered and <=BookingState.Paid;
    }

    public static DiningBooking? Create(GroupDining kind,int day,int people,int total)
    {
        var b=new DiningBooking {Kind=kind,Day=day,People=people,Total=total};
        return b.Valid()?b:null;
    }

    public static DiningBooking? CreatePersonal(string guestId,int day,int wallet)
    {
        var order=new DiningBooking {PersonalId=guestId,Day=day,Total=wallet,People=1};
        return order.Valid()?order:null;
    }

    public bool Accept(int today)
    {
        if(!Valid()||string.IsNullOrWhiteSpace(Shop)||State!=BookingState.Offered||today<=0||today>=Day)return false;
        State=BookingState.Accepted;
        return true;
    }

    public bool Decline()
    {
        if(State!=BookingState.Offered)return false;
        State=BookingState.Declined;
        return true;
    }

    public bool Cancel()
    {
        if(State!=BookingState.Accepted)return false;
        State=BookingState.Cancelled;
        return true;
    }

    public TableGuest? Guest()
    {
        if(!Valid()||State!=BookingState.Accepted||string.IsNullOrWhiteSpace(Shop))return null;
        var (main,cold,drink)=Minimum;
        if(Personal)
        {
            var visitor=TableGuest.Create(PersonalId,Day,0,0,160,Total,upper:true,charter:true);
            visitor.Id=Key;
            visitor.MinimumScore=main;
            visitor.ColdMinimum=cold;
            visitor.DrinkMinimum=drink;
            visitor.MaxTakeaway=0;
            visitor.Request=Request;
            return visitor;
        }
        var purpose=Banquet?MealPurpose.Business:MealPurpose.Procurement;
        return new TableGuest
        {
            Id=Key,Purpose=purpose,Kind=OrderKind.Reservation,
            Class=Banquet?BuyerClass.Wealthy:BuyerClass.Manager,
            PartySize=People,Wallet=Total,Budget=Total,
            Capacity=(Banquet?135:100)*People,TargetCalories=850*People,
            MinimumScore=main,ColdMinimum=cold,DrinkMinimum=drink,
            MainCalories=Banquet?180:250,MainSolids=Banquet?1m:1.5m,
            MaxTakeaway=Banquet?0:People,MaxDrinks=Banquet?People:0,
            AllowAlcohol=Banquet,MaxAlcoholMl=65*People,
            Terms=new TableTerms {ContractPrice=Total,AllowPartial=false,Booking=Kind},
            Request=Request
        };
    }

    // Payment is the verified receipt, not a preview of the wallet.
    public bool Settle(int day,TableQuote quote,int payment)
    {
        if(State!=BookingState.Accepted||Day!=day||!Valid()||payment<=0||payment>Total||
            quote is not {Accepted:true,CanCheckout:true}||quote.Total!=payment||
            quote.GuestId!=Key||quote.Prices.Count==0||quote.Prices.Values.Sum(x=>(long)x)!=payment)return false;
        if(!Personal&&(!quote.Complete||payment!=Total||quote.BookedPeople!=People))return false;
        if(Personal&&quote.BookedPeople!=0)return false;
        State=BookingState.Paid;
        return true;
    }
}

public sealed class DiningSchedule
{
    public string Shop {get;set;}="";
    public Dictionary<string,DiningBooking> Orders {get;set;}=new();

    public DiningBooking? Offer(string shop,int today,GroupDining kind,int day,int people,int total)
        =>Offer(shop,today,DiningBooking.Create(kind,day,people,total));

    public DiningBooking? OfferPersonal(string shop,int today,string guestId,int day,int wallet)
        =>Offer(shop,today,DiningBooking.CreatePersonal(guestId,day,wallet));

    private DiningBooking? Offer(string shop,int today,DiningBooking? order)
    {
        if(order==null||string.IsNullOrWhiteSpace(shop)||today<=0||order.Day<=today||Shop.Length>0&&Shop!=shop)return null;
        order.Shop=shop;
        if(Orders.ContainsKey(order.Key))return null;
        Shop=shop;
        Orders.Add(order.Key,order);
        return order;
    }

    public IEnumerable<DiningBooking> Due(string shop,int day)=>
        Orders.Where(pair=>pair.Value is {State:BookingState.Accepted} b&&b.Valid()&&
            shop==Shop&&b.Shop==shop&&b.Day==day&&b.Key==pair.Key)
            .Select(pair=>pair.Value).OrderBy(b=>b.Kind);

    public void Open(int today)
    {
        if(today<=0)return;
        // Today's declined or paid offer stays locked even after a reload.
        foreach(var key in Orders.Where(p=>p.Value.Day<today).Select(p=>p.Key).ToArray())Orders.Remove(key);
    }
}
