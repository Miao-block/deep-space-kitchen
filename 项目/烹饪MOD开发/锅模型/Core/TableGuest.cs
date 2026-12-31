namespace ProbablyStolenCooking.Core;

public enum MealPurpose
{
    Hungry, Thirsty, Regular, Payday, Curious, Gourmet, Nostalgia,
    Treat, Business, Procurement, Destination, Story
}

public enum BuyerClass
{
    Poor, Resident, Worker, Technician, Professional, Manager, Upstairs, Wealthy, Visitor
}

public enum OrderKind { Free, Conditional, Specific, Reservation }

/// <summary>Frozen at seating. Names and art stay with the existing Meal in the game.</summary>
public sealed class TableGuest
{
    public string Id {get;set;}="";
    public BuyerClass Class {get;set;}
    public MealPurpose Purpose {get;set;}
    public OrderKind Kind {get;set;}
    public int Wallet {get;set;}
    public int Budget {get;set;}
    public int Capacity {get;set;}=100;
    public int MinimumScore {get;set;}=50;
    // A contract can set separate targets for starter and drink. A zero
    // target keeps the ordinary diner's single minimum for every course.
    public int ColdMinimum {get;set;}
    public int DrinkMinimum {get;set;}
    public int TargetCalories {get;set;}=700;
    public int PartySize {get;set;}=1;
    public int Familiarity {get;set;}
    public string Request {get;set;}="";
    public string PreferredTaste {get;set;}="";
    public string RequiredMain {get;set;}="";
    public string RequiredIngredient {get;set;}="";
    public string HotOrder {get;set;}="";
    public string Avoid {get;set;}="";
    public string AvoidLiquid {get;set;}="";
    public bool AllowAlcohol {get;set;}=true;
    public bool DrinkOnly {get;set;}
    public bool Upper {get;set;}
    public int MaxDrinks {get;set;}=2;
    public int MaxTakeaway {get;set;}=1;
    // Guests with a personal taste for unusual preparations can make an
    // exception on score. Their actual health and ingredient checks remain.
    public string UnusualWish {get;set;}="";
    public int MaxAlcoholMl {get;set;}=65;
    public int MainCalories {get;set;}=100;
    public decimal MainSolids {get;set;}=.7m;
    public MenuSelection? Menu {get;set;}
    public RecipeTaste? Favorite {get;set;}
    public TableTerms Terms {get;set;}=new();

    private static readonly (int CashLow,int CashHigh,int MinSpend,int MaxSpend,int LowScore,int HighScore)[] Rates=
    {
        (30,150,20,100,20,50),(120,350,100,250,40,70),(200,500,150,380,50,90),
        (350,750,250,600,80,120),(500,1000,350,800,100,150),(700,1200,500,1000,110,170),
        (800,1600,600,1300,130,200),(1200,2500,800,2000,160,230),(2500,5000,2000,5000,250,300)
    };

    // This is not the appointment gate. Only the game's verified charter or
    // story path may supply charter=true. Ordinary reputation never enables it.
    private static BuyerClass ClassOf(string id,bool upper,bool charter,int reputation,int draw)
    {
        if(charter)return BuyerClass.Visitor;
        if(upper)return reputation>=120&&draw<30?BuyerClass.Wealthy:BuyerClass.Upstairs;
        return id switch
        {
            "shift" when draw<30=>BuyerClass.Poor,
            "t1_resident" or "t1_cleaner" or "shift" or "release" or "juice_school"=>BuyerClass.Resident,
            "t1_worker" or "t1_porter" or "t1_driver" or "joint" or "porter" or "mine" or "beam" or "cargo"=>BuyerClass.Worker,
            "hydro" or "lift" or "refinery" or "filter" or "nurse" or "inspection"=>BuyerClass.Technician,
            "engineer" or "doctor" or "fish_medic" or "critic"=>BuyerClass.Professional,
            "manager" or "juice_cabin" or "hotdrink_captain"=>BuyerClass.Manager,
            _ when reputation>=120&&draw<30=>BuyerClass.Manager,
            _ when reputation>=80&&draw<50=>BuyerClass.Professional,
            _ when reputation>=40&&draw<70=>BuyerClass.Technician,
            _=>draw<35?BuyerClass.Resident:BuyerClass.Worker
        };
    }

    private static MealPurpose PurposeOf(string id,BuyerClass tier,int reputation,bool drinkOnly,bool bulk,int familiarity,int roll)
    {
        if(tier==BuyerClass.Visitor)return MealPurpose.Destination;
        if(bulk)return MealPurpose.Procurement;
        if(id is "lottery" or "last_supper" or "retirement" or "thawed_father")return MealPurpose.Story;
        if(drinkOnly)return MealPurpose.Thirsty;
        if(familiarity>=2&&roll<18)return MealPurpose.Nostalgia;
        if(tier>=BuyerClass.Manager&&roll>=84)return MealPurpose.Business;
        if(tier>=BuyerClass.Professional&&roll>=62)return MealPurpose.Gourmet;
        if(reputation>=40&&roll>=86)return MealPurpose.Treat;
        if(reputation>=0&&roll>=70)return MealPurpose.Curious;
        if(roll>=54)return MealPurpose.Payday;
        if(roll<25&&tier<=BuyerClass.Worker)return MealPurpose.Hungry;
        return MealPurpose.Regular;
    }

    internal static bool AllowsAlcohol(string id)=>id is not ("beam" or "lift" or "t1_driver" or "shuttle");

    public static TableGuest Create(string id,int day,int seat,uint seed,int reputation,int wallet=-1,
        bool upper=false,bool charter=false,bool drinkOnly=false,bool bulk=false,int familiarity=0,
        MenuSelection? menu=null,int partySize=1)
    {
        // One independent repeatable draw per attribute. Opening a panel,
        // moving an item or adding a new attribute cannot reroll the others.
        uint key=seed;
        unchecked
        {
            foreach(char c in id)key=(key^c)*16777619u;
            key^=(uint)seat*0x85ebca6bu^(uint)day*0x9e3779b9u;
        }
        int Roll(uint stream,int min,int max)
        {
            unchecked
            {
                uint x=key^stream*0xc2b2ae35u;
                x=(x^(x>>16))*0x7feb352du;
                x=(x^(x>>15))*0x846ca68bu;
                x^=x>>16;
                return min+(int)(((ulong)x*(uint)(max-min+1))>>32);
            }
        }
        var tier=ClassOf(id,upper,charter,reputation,Roll(1,0,99));
        var range=Rates[(int)tier];
        var motive=PurposeOf(id,tier,reputation,drinkOnly,bulk,familiarity,Roll(2,0,99));
        int count=Math.Clamp(partySize,1,20);
        bool opening=id.StartsWith("t1_",StringComparison.Ordinal)&&!upper&&!charter&&!bulk;
        int cash=wallet==-1?Roll(3,opening?Math.Max(range.CashLow,175):range.CashLow,range.CashHigh):Math.Max(0,wallet);
        int planned=Roll(4,range.MinSpend,range.MaxSpend);
        int minimum=Roll(5,range.LowScore,range.HighScore);
        int size=tier==BuyerClass.Worker?Roll(6,110,135):Roll(6,90,110);
        int target=tier==BuyerClass.Worker?850:650;
        if(motive==MealPurpose.Hungry){size=Math.Max(125,size);target=1000;}
        if(motive is MealPurpose.Thirsty){size=65;target=0;}
        if(motive is MealPurpose.Gourmet or MealPurpose.Destination)minimum=(minimum+range.HighScore)/2;
        if(motive is MealPurpose.Payday or MealPurpose.Treat or MealPurpose.Business or MealPurpose.Destination)
            planned=(planned+range.MaxSpend)/2;
        if(motive is MealPurpose.Destination or MealPurpose.Business)size=Math.Max(125,size);
        if(motive is MealPurpose.Procurement or MealPurpose.Treat)
        {
            count=Math.Max(2,count);
            // A treat is a shared tab within the ordinary market. Generating
            // extra diners must not accidentally unlock a visitor's purse.
            int ceiling=bulk?8000:Rates[(int)BuyerClass.Wealthy].CashHigh;
            if(wallet==-1)cash=Math.Min(ceiling,cash*count);
            planned=Math.Min(ceiling,planned*count);
        }
        if(opening)
        {
            planned=Math.Max(planned,160);
            minimum=50;
        }
        var guest=new TableGuest
        {
            Id=id,Class=tier,Purpose=motive,Wallet=cash,Budget=Math.Min(cash,planned),Upper=upper,
            Capacity=size*count,TargetCalories=target*count,PartySize=count,MinimumScore=minimum,
            Familiarity=Math.Clamp(familiarity,0,5),DrinkOnly=drinkOnly,Menu=menu,
            MaxDrinks=(motive==MealPurpose.Hungry?1:2)*count,MaxAlcoholMl=65*count,
            MaxTakeaway=count,UnusualWish=id is "iron_guest" or "iron_smelter"?"金属味":"",
            AllowAlcohol=AllowsAlcohol(id)&&!bulk,
            MainCalories=motive==MealPurpose.Hungry?180:100,
            MainSolids=motive==MealPurpose.Hungry?1.25m:.7m,
            Kind=motive is MealPurpose.Business or MealPurpose.Destination or MealPurpose.Procurement?OrderKind.Reservation:
                menu is {Choice:MenuChoice.Listed,Settled:false}?OrderKind.Specific:
                motive is MealPurpose.Thirsty or MealPurpose.Hungry or MealPurpose.Gourmet?OrderKind.Conditional:OrderKind.Free,
            PreferredTaste=motive switch
            {
                MealPurpose.Hungry=>"咸味",MealPurpose.Thirsty=>"果香",MealPurpose.Payday=>"油香",
                MealPurpose.Curious=>"辣味",MealPurpose.Gourmet=>"鲜味",MealPurpose.Treat=>"甜味",_=>""
            }
        };
        guest.Request=guest.DescribeOrder();
        return guest;
    }

    public string DescribeOrder()
    {
        if(Menu is {Choice:MenuChoice.Listed,Settled:false} listed)
            return "照菜单来一份"+listed.Dish+"。还有合适的也可以端上来。";
        if(DrinkOnly)return "不吃饭，来点喝的。顺口的话再给我带一杯。";
        return Purpose switch
        {
            MealPurpose.Hungry=>"刚干完一班活，给我来份顶饱的。剩点钱还想喝一杯。",
            MealPurpose.Thirsty=>"来点凉的，我这嗓子快冒烟了。",
            MealPurpose.Payday=>"今天发了工资，弄盘好的，再配点喝的。",
            MealPurpose.Curious=>"有别处吃不到的东西吗？让我尝尝鲜。",
            MealPurpose.Gourmet=>"先试试你拿手的。饮料和冷盘要是配得好，也一起算。",
            MealPurpose.Nostalgia=>"还记得我上回吃的吗？我就是想念那个味道。",
            MealPurpose.Treat=>$"今天我请客。我们{PartySize}个人，帮忙配几道。",
            MealPurpose.Business=>"要招待客人，主菜、凉菜和喝的都帮我配好。",
            MealPurpose.Procurement=>$"给同事带{PartySize}份饭。分装好，每份都得够一个人吃。",
            MealPurpose.Destination=>"飞这么远，就是为了吃你这一桌。拿点真本事出来。",
            MealPurpose.Story=>"今天这顿有点特别，麻烦你费心了。",
            _=>"想吃份家常饭，有合适的饮料也能来一杯。"
        };
    }

    public TableQuote Quote(IEnumerable<TableItem> items)=>TablePricing.Quote(this,items);
}

/// <summary>A contract replaces combination bonuses only on the agreed courses.</summary>
public sealed class TableTerms
{
    public int PairBonus {get;set;}
    public int CompleteBonus {get;set;}
    public int ContractPrice {get;set;}
    public bool AllowPartial {get;set;}=true;
    public bool RequiresAlcohol {get;set;}
    public bool RequiresCold {get;set;}=true;
    public GroupDining? Booking {get;set;}
}
