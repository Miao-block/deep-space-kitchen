namespace ProbablyStolenCooking.Core;

// The same lottery guest has two one-off orders. Neither changes the ordinary
// meal, or its wallet. This model has no access to inventory or player cash.
public enum LotteryChapter { None,First,Return }

public record struct LotteryShare(decimal Steak,decimal Chicken,decimal Egg,decimal Potato,long Oil,bool Cola)
{
    public static LotteryShare Bottle=>new(0,0,0,0,0,true);
    public static LotteryShare Read(FinishedPortion food)=>new(
        IngredientOrigin.Amount(food,"cooking_earth_steak"),IngredientOrigin.Amount(food,"cooking_earth_chicken"),
        IngredientOrigin.Amount(food,"cooking_earth_egg"),IngredientOrigin.Amount(food,"cooking_earth_potato"),
        IngredientOrigin.OilMicroliters(food,IngredientOrigin.NativeOil),false);
    public bool Valid()=>Steak>=0&&Chicken>=0&&Egg>=0&&Potato>=0&&Oil>=0&&(!Cola||this==Bottle);

    // Decimal arithmetic may leave a few low-order digits after repeatedly
    // splitting and combining natural juices. Do not round to displayed units.
    private static decimal Add(decimal a,decimal b)
    {
        decimal sum=a+Math.Min(1,b);
        return sum>=0.999999999999999999999999m?1:sum;
    }
    internal LotteryShare Plus(LotteryShare other)=>new(
        Add(Steak,other.Steak),Add(Chicken,other.Chicken),Add(Egg,other.Egg),Add(Potato,other.Potato),
        Math.Min(LotteryBanquet.OilUl,Oil+Math.Min(LotteryBanquet.OilUl,other.Oil)),Cola||other.Cola);

    public bool Full()=>Steak>=1&&Chicken>=1&&Egg>=1&&Potato>=1&&Oil>=LotteryBanquet.OilUl&&Cola;
    public string Missing()
    {
        var needs=new List<string>(6);
        if(Steak<1)needs.Add("牛排");
        if(Chicken<1)needs.Add("鸡肉");
        if(Egg<1)needs.Add("鸡蛋");
        if(Potato<1)needs.Add("土豆");
        if(Oil<LotteryBanquet.OilUl)needs.Add("原生油"+(LotteryBanquet.OilUl-Oil)/1000m+" mL");
        if(!Cola)needs.Add("原封可乐");
        return needs.Count==0?"地球宴齐了":"还差"+string.Join("、",needs);
    }
}

public record struct LotteryBanquet(LotteryShare Food,int Qualified,int Ordinary)
{
    public const int FirstScore=100,Savings=3000,Floor=3000,Wallet=3500,OilUl=5000;
    public const string FirstOrder="一盘熟菜，满100分就行";
    public const string ReturnOrder="地球牛排、鸡肉、鸡蛋、土豆各一份，原生植物油5 mL，原封地球可乐500 mL。整席至少付3000₵";
    public bool Complete=>Food.Full()&&Qualified>=Floor;
    public int Total=>checked(Qualified+Ordinary);

    // Advance a value copy, never the live receipt. Only the item that
    // contributes the final outstanding share gets the single price increase.
    public LotteryBanquet Add(LotteryShare item,int price,out bool counts,out int extra)
    {
        if(price<=0||!item.Valid())throw new ArgumentOutOfRangeException();
        var next=Food.Plus(item);
        counts=next!=Food;
        extra=counts&&next.Full()?Math.Max(0,Floor-Qualified-price):0;
        return counts?new(next,checked(Qualified+price+extra),Ordinary):
            new(next,Qualified,checked(Ordinary+price));
    }
}
