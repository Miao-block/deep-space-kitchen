namespace ProbablyStolenCooking.Core;

/// <summary>A real plate, cup or box on the counter. Price is the agreed final unit price, including its vessel.</summary>
public sealed class TableItem
{
    public TableItem(string id,FinishedPortion portion,int price,bool packaged=false,bool bowl=false)
    {
        Id=id;
        Portion=portion;
        Price=price;
        Packaged=packaged;
        Bowl=bowl;
    }

    public string Id {get;}
    public FinishedPortion Portion {get;}
    public int Price {get;}
    public bool Packaged {get;}
    public bool Bowl {get;}

    public long VolumeUl=>Portion.WaterMicroliters+Portion.OilMicroliters;
    public decimal AlcoholMl=>Math.Max(0,Portion.NativeSolutes.GetValueOrDefault("alcohol"))/1000m;
    public bool IsAlcohol=>AlcoholMl>0||Portion.NativeSolutes.GetValueOrDefault("wine_extract")>0||Has("酒类")||Has("酒精");
    public bool IsStrong=>VolumeUl>0&&AlcoholMl*1000m>=VolumeUl*.25m;
    public bool Cold=>Portion.ColdLayout is {Length:6};
    public bool Dessert=>!Portion.IsDrink&&(Portion.DessertCut!=null||Has("甜点")||Has("布丁")||
        !Cold&&Portion.SolidAmount>0&&Portion.SolidAmount<=1&&Flavor("甜味")>=1m);
    public bool Soup=>Bowl&&!Cold&&!Portion.IsDrink&&VolumeUl>=150000;
    public bool Side=>Cold||(!Portion.IsDrink&&!Bowl&&!Dessert&&Portion.SolidAmount<1.5m&&Portion.IsMainIngredient("蔬菜"));

    // Only finished, sealed drinking water is a table beverage. Liquid in a
    // native tank never reaches the counter adapter. Water fills the stomach
    // but cannot turn a plate into a premium two-course menu.
    public static bool IsServingWater(FinishedPortion dish)
    {
        if(dish is not {IsDrink:true,IsConsumed:false,IsEmpty:false,WaterMicroliters:>=150000,
            OilMicroliters:0,DrinkMainAmount:0,SolidAmount:0}||dish.LooseItems.Count!=0||
            dish.Effects.Any(x=>x.Value>0)||dish.Contents.Material.ForeignTrace)return false;
        decimal impurities=0;
        foreach(var part in dish.NativeSolutes)
        {
            if(part.Value==0)continue;
            if(part.Value<0||!NativeLiquidProfiles.All.TryGetValue(part.Key,out var profile)||profile.Category!="杂质")
                return false;
            impurities+=part.Value;
        }
        return impurities<=dish.WaterMicroliters*.04m;
    }

    internal bool Has(string tag)=>Portion.Tags.GetValueOrDefault(tag)>0||
        Portion.SolidTags.GetValueOrDefault(tag)>0||Portion.IsDrink&&Portion.DrinkTags.GetValueOrDefault(tag)>0;
    internal decimal Flavor(string flavor)=>Portion.TotalTasteWeight<=0?0:
        Portion.Tastes.GetValueOrDefault(flavor)/Portion.TotalTasteWeight;
    internal bool PlainDrink=>Portion.IsDrink&&Flavor("甜味")<1m&&Flavor("油腻")<.3m&&!IsAlcohol;
    internal bool Greasy=>Flavor("油腻")>=.5m||Portion.OilMicroliters>20000;
    internal bool SkipsMeal=>Packaged&&!Portion.IsDrink;

    // Add fractions first and round only the table total. Water fills the
    // stomach even when it does not meet a main's calorie or solid requirement.
    public decimal CapacityCost=>
        (Portion.IsDrink?0:Portion.SolidAmount*20m)+VolumeUl*.000056m;

    internal bool EnoughMain(TableGuest guest)=>!Portion.IsDrink&&!Cold&&!Dessert&&!Soup&&
        Portion.SolidAmount>=guest.MainSolids&&Portion.Calories>=guest.MainCalories;
    internal bool EnoughDrink=>Portion.IsDrink&&VolumeUl>=(IsStrong?60000:150000)&&
        Portion.DrinkMainAmount>0;
    internal bool EnoughSide=>!Portion.IsDrink&&Portion.SolidAmount>=.4m&&Side;
    internal bool Matches(MenuSelection? menu)
    {
        if(menu is not {Choice:MenuChoice.Listed,Settled:false,Recipe:not null})return false;
        return menu.MatchesDish(Portion);
    }

    internal string Refusal(TableGuest guest)
    {
        var dish=Portion;
        if(dish==null||dish.IsConsumed||dish.IsEmpty||dish.IsCharcoal)return "这份已经空了。";
        bool water=IsServingWater(dish)&&guest.Terms.Booking==null&&!guest.Upper;
        if(dish.IsDrink)
        {
            if(VolumeUl==0)return "空杯不能算一杯饮料。";
            if(dish.DrinkMainAmount<=0&&!water)return "我要一杯调好的饮料。";
        }
        else if(dish.IsSeasoningOnly||dish.SolidAmount<=0&&!Soup)return "这份没有主料。";
        else if(guest.DrinkOnly)return "我只想买点喝的。";
        if(dish.LooseItems.Count>0||dish.Effects.GetValueOrDefault("有毒")>0||
            dish.Tags.Any(t=>t.Value>0&&t.Key is "有毒" or "异物" or "腐坏" or "腐烂" or "腐败" or "线缆" or "垃圾" or "生产废渣" or "变质"))
            return "这里头掺了不能入口的东西。";
        foreach(var s in dish.NativeSolutes)
        {
            if(s.Value<=0||!NativeLiquidProfiles.All.TryGetValue(s.Key,out var p))continue;
            if(p.Category is "危险" or "杂物" or "工业")return "这里头掺了不能入口的东西。";
            if(p.Category==guest.Avoid||p.Name==guest.Avoid)return "我忌"+guest.Avoid+"。";
            if(p.Category==guest.AvoidLiquid||p.Name==guest.AvoidLiquid)return "我忌"+guest.AvoidLiquid+"。";
        }
        if(!guest.AllowAlcohol&&IsAlcohol)return "我今天不能沾酒。";
        if(guest.Avoid.Length>0&&(Has(guest.Avoid)||Flavor(guest.Avoid)>0))return "我忌"+guest.Avoid+"。";
        bool special=guest.UnusualWish.Length>0&&(Has(guest.UnusualWish)||Flavor(guest.UnusualWish)>0);
        int min=dish.IsDrink&&guest.DrinkMinimum>0?guest.DrinkMinimum:
            Cold&&guest.ColdMinimum>0?guest.ColdMinimum:guest.MinimumScore;
        if(dish.Score<min&&!special&&!water)return $"这份差点火候，还差 {(long)min-dish.Score} 分。";
        if(guest.Upper&&dish.Score<200&&(Has("来源不明")||Has("成分存疑")||Has("边角料")))
            return "这样的原料，得有特别好的手艺才行。";
        if(guest.Purpose==MealPurpose.Procurement&&!dish.IsDrink)
        {
            if(!Packaged)return "给同事的饭，请抽好真空。";
            if(!EnoughMain(guest))return "这盒不够一个人的量。";
            if(guest.Terms.Booking==GroupDining.Hospital&&dish.Preparation.Any(p=>p.Amount>0&&p.Cut<CutLevel.FinelyChopped))
                return "值班餐要切细些。";
        }
        return "";
    }
}

public sealed class TableQuote
{
    public string GuestId {get;internal set;}="";
    public int BookedPeople {get;internal set;}
    public bool Accepted {get;internal set;}
    public bool CanTakeMore {get;internal set;}
    public bool DessertOnly {get;internal set;}
    public bool CanCheckout {get;internal set;}
    public bool Complete {get;internal set;}
    public string Reason {get;internal set;}="";
    public string Reaction {get;internal set;}="";
    public int Subtotal {get;internal set;}
    public int Bonus {get;internal set;}
    public int Total {get;internal set;}
    public int UsedCapacity {get;internal set;}
    public int Calories {get;internal set;}
    public int Willingness {get;internal set;}
    public int Appetite {get;internal set;}
    public int MainCount {get;internal set;}
    public int DrinkCount {get;internal set;}
    public Course Served {get;internal set;}
    public IReadOnlyDictionary<string,int> Prices {get;internal set;}=new Dictionary<string,int>();
}
