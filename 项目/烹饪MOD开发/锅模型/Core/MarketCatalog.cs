namespace ProbablyStolenCooking.Core;

// A market offer describes what changes hands. Its invoice never edits a
// DirectoryMaster factory, GameItem.unitBaseValue or the value of a recipe.
public enum MarketPlace { Lower, Guild, Upper, Back }
public enum MarketDelivery { Carry, Shelve, Tomorrow }
public enum MarketRoute { Off, Daily, TopUp }
public enum MarketService { Register, Join, Expand, Direct, Stop, Daily, TopUp }
public readonly struct MarketBuyer
{
    public readonly int Day, Cash, Tier, Chef, Lower, Upper, Underground;
    public readonly bool Invite, Contact;
    public readonly string Run;
    public int Week => (Day-1)/7;
    public MarketBuyer(string run, int day, int cash, int tier, int chef, int lower, int upper, int underground,
        bool invite, bool contact)
    {
        Run=run; Day=day; Cash=cash; Tier=tier; Chef=chef; Lower=lower; Upper=upper;
        Underground=underground; Invite=invite; Contact=contact;
    }
}

public sealed class MarketGood
{
    public readonly string Code, Item, Name;
    public readonly MarketPlace Place;
    public readonly int Price, Limit, Units, Minimum;
    internal MarketGood(string code, MarketPlace place, string item, string name, int price,
        int limit, int units=1, int minimum=0)
    {
        Code=code; Place=place; Item=item; Name=name; Price=price;
        Limit=limit; Units=units; Minimum=minimum;
    }
}

public readonly struct MarketTerms
{
    public readonly string Title;
    public readonly int Percent, Allowance;
    public MarketTerms(string title,int percent,int allowance)
    { Title=title; Percent=percent; Allowance=allowance; }
}

public static class MarketCatalog
{
    const MarketPlace L=MarketPlace.Lower, G=MarketPlace.Guild, U=MarketPlace.Upper, B=MarketPlace.Back;
    public const string Meat="cooking_meat_brick", Root="cooking_starch_root";
    public const int RegistrationFee=500, Deposit=300, DirectUnits=28, DirectPrice=20;
    public const int MaxUnits=256, MaxLines=32;
    // Reference prices are per lot. Limits count individual pieces, not cases.
    // A reserved id has no substitute. Integration filters unavailable factories.
    public static readonly IReadOnlyList<MarketGood> Goods=Array.AsReadOnly(new MarketGood[] {
        new("meat",L,Meat,"合成肉砖",46,24),
        new("root",L,Root,"淀粉根",19,40),
        new("veg",L,"cooking_leaf_cabbage","水培卷心菜",16,30),
        new("egg",L,"cooking_vat_egg","合成蛋液",24,20),
        new("flour",L,"cooking_synthetic_flour","合成面粉",8,30),
        new("water",L,"large_bottled_water","基础饮用水 2 L",105,6),
        new("fish",L,"cooking_vat_fillet","合成鱼排",38,14),
        new("fungus",L,"cooking_meat_fungus","真肉菌",32,14),
        new("noodle",L,"cooking_dry_noodle","脱水面",16,14),
        new("apple",L,"cooking_hydro_apple","水培苹果",25,14),
        new("pear",L,"cooking_sour_pear","温室酸梨 · 冷运",26,10),
        new("milk",L,"cooking_milk_powder","植脂乳粉",12,14),
        new("sugar",L,"cooking_white_sugar","白糖",10,12),
        new("salt",L,"cooking_test_salt","食盐",6,12),
        new("oil",L,"cooking_test_oil","合成植物油 250 mL",16,12),
        new("soy",L,"cooking_soy","合成酱油",12,8),
        new("pepper",L,"cooking_pepper_mix","胡椒粉",10,8),
        new("chili",L,"cooking_sour_spice","酸辣粉",12,8),
        new("fresh",L,"nutrifruit","营养果",12,10),
        new("tea",L,"cooking_black_tea","红茶",16,10),
        new("gm",G,Meat,"合成肉砖",80,240,4,80),
        new("gr",G,Root,"淀粉根",110,240,10,80),
        new("gc",G,"cooking_leaf_cabbage","水培卷心菜",72,240,8,80),
        new("ge",G,"cooking_vat_egg","合成蛋液",84,240,6,80),
        new("gf",G,"cooking_synthetic_flour","合成面粉",35,240,10,80),
        new("gp",G,"cooking_milk_powder","植脂乳粉",60,240,10,80),
        new("gs",G,"cooking_white_sugar","白糖",55,240,10,80),
        new("gf1",G,"cooking_vat_fillet","合成鱼排",38,14),
        new("gf2",G,"cooking_meat_fungus","真肉菌",32,14),
        new("gf3",G,"cooking_dry_noodle","脱水面",16,14),
        new("gf4",G,"cooking_hydro_apple","水培苹果",25,14),
        new("gf5",G,"cooking_sour_pear","温室酸梨 · 冷运",26,14),
        new("tomato",U,"cooking_red_tomato","精选水培红茄",36,12),
        new("wheat",U,"cooking_dough_wheat_flour","水培小麦粉",65,8),
        new("mars",U,"cooking_mars_potato","火星种植土豆",85,6),
        new("butter",U,"cooking_animal_butter","天然动物黄油",125,5),
        new("earth",U,"cooking_earth_apple","Earth™ 苹果",240,3),
        new("earthEgg",U,"cooking_earth_egg","地球鸡蛋",180,4),
        new("steak",U,"cooking_earth_steak","地球牛排",460,2),
        new("wine",U,"cooking_earth_wine","地球葡萄酒",680,1),
        new("unknown",B,"raw_meat","来路不明的肉",24,8),
        new("smuggled",B,"fat_meat","走私肥肉",75,6),
        new("cargo",B,"small_raw_meat","人类来源的碎肉",45,4),
        new("dream",B,"cooking_dream_fruit","梦果",88,5,1,1),
        new("moss",B,"cooking_dream_moss","苦梦苔藓",94,6,1,1),
        new("dust",B,"dream_dust","梦尘",140,4,1,1),
        new("stolen",B,"cooking_earth_apple","截获的 Earth™ 苹果",145,3,1,1),
        new("rare",B,"cooking_alien_cargo","未登记异星原料",180,3,1,2),
        new("spice",B,"cooking_radioactive_salt","放射性调味盐",95,4,1,2),
        new("cache",B,"cooking_earth_steak","截获的地球牛排",300,2,1,3)
    });
    static readonly Dictionary<string,MarketGood> Index=Goods.ToDictionary(x=>x.Code,StringComparer.Ordinal);
    public static MarketGood? Find(string code)=>code!=null && Index.TryGetValue(code,out var good)?good:null;

    public static MarketTerms Terms(MarketPlace place,MarketBuyer who,MarketLedger book)
    {
        switch(place)
        {
            case L:
                if (!book.Registered || who.Tier<1 || who.Chef<0) return new("散客",110,15);
                return who.Lower switch { >=100=>new("指定商户",80,120), >=80=>new("优先商户",85,80),
                    >=50=>new("长期商户",90,50), _=>new("登记商户",100,30) };
            case U:
                if (!book.UpperMember) return who.Invite ? new("推荐访客",100,3) : new("需上城区推荐函",100,0);
                return who.Upper switch { >=100=>new("特别会员",65,40), >=80=>new("金卡",70,25),
                    >=50=>new("银卡",80,15), _=>new("普通会员",90,8) };
            case G:
                if (who.Tier<1 || !book.Registered || who.Chef<0) return new("持证并登记",100,0);
                return who.Chef switch { >=200=>new("顶级会员",100,240), >=160=>new("优先精品",100,160),
                    >=120=>new("长期合同",100,110), >=80=>new("标准批发",100,70),
                    >=40=>new("预约拿货",100,40), _=>new("基础会员",100,20) };
            case B:
                if (!who.Contact) return new("需要接头人引荐",100,0);
                return UndergroundRank(who,book) switch { 3=>new("特殊客户",100,25),
                    2=>new("内部客户",100,18), 1=>new("可靠买家",100,10), _=>new("熟面孔",100,5) };
            default: throw new ArgumentOutOfRangeException(nameof(place));
        }
    }

    // Count distinct paid shopping days. Splitting one payment never advances trust.
    public static int UndergroundRank(MarketBuyer who,MarketLedger book) =>
        !who.Contact?-1:book.BackDays<3?0:who.Underground<50?1:who.Underground>=80 && book.BackDays>=7?3:2;
    public static int UnitPrice(MarketGood good,MarketBuyer who,MarketLedger book)=>
        (good.Price*Terms(good.Place,who,book).Percent+50)/100;
    public static int Remaining(MarketGood good,MarketBuyer who,MarketLedger book,int week)
    {
        if ((good.Place==G && who.Chef<good.Minimum) ||
            (good.Place==B && UndergroundRank(who,book)<good.Minimum)) return 0;
        var room=Terms(good.Place,who,book).Allowance-book.Used(week,good.Place);
        var own=good.Limit-book.Used(week,good);
        return Math.Max(0,Math.Min(room,own))/good.Units;
    }
    public static bool CanReserve(MarketBuyer who,MarketLedger state)=>
        who.Tier>=1 && state.Registered && who.Chef>=40;
    public static bool CanContract(MarketBuyer who,MarketLedger state)=>
        who.Tier>=1 && state.Registered && who.Chef>=120;
}

// Append-only shelves. An upgrade never relocates or resizes an existing grid.
public static class MarketStorage
{
    public const int Pages=14;
    public static int ShelfCount(int stage)=>stage switch {1=>1,2=>2,3=>5,4=>9,5=>14,_=>0};
    public static int Capacity(int stage)=>stage switch {1=>150,2=>300,3=>600,4=>1000,5=>1500,_=>0};
    public static int Price(int stage)=>stage switch {1=>120,2=>320,3=>750,4=>1450,5=>2200,_=>0};
    public static int Minimum(int stage)=>stage switch {1=>-20,2=>0,3=>40,4=>120,5=>160,_=>int.MaxValue};
    public static string Label(int stage)=>stage switch {1=>"食品储藏柜",2=>"中型食品仓",3=>"大型食品仓",
        4=>"协会合作仓",5=>"商业冷链仓",_=>"储藏区"};
    public static int Rows(int index)=>index is 0 or 1?15:10;
}
