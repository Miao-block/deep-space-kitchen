namespace ProbablyStolenCooking.Core;

/// <summary>Pure counter preview. No money, food, menu quota or history is changed here.</summary>
internal static class TablePricing
{
    internal static TableQuote Quote(TableGuest guest,IEnumerable<TableItem> items)
    {
        var result=new TableQuote{GuestId=guest.Id};
        TableQuote Reject(string reason)
        {
            result.Reason=reason;
            return result;
        }
        if(guest.Wallet<=0||guest.Budget<=0)return Reject("今天我没带够饭钱。");
        var terms=guest.Terms;
        if(terms.ContractPrice<0||terms.ContractPrice>guest.Wallet||terms.ContractPrice>guest.Budget)
            return Reject("约好的整席价超过我带的饭钱了。");

        var ids=new HashSet<string>(StringComparer.Ordinal);
        var seen=new HashSet<FinishedPortion>();
        var lines=new List<TableItem>();
        decimal space=0,alcohol=0;
        int cups=0,boxes=0;
        var appetite=new AppetiteMeter(guest);
        foreach(var item in items)
        {
            if(item==null||string.IsNullOrWhiteSpace(item.Id)||item.Portion==null)return Reject("请把要卖的实物放好。");
            if(!ids.Add(item.Id)||!seen.Add(item.Portion))return Reject("同一份已经算过了。");
            if(item.Price<1||item.Price>int.MaxValue-result.Subtotal)return Reject("这份的价格对不上。");
            var refusal=item.Refusal(guest);
            if(refusal.Length>0)return Reject(refusal);
            var p=item.Portion;
            if(item.SkipsMeal&&++boxes>guest.MaxTakeaway)return Reject("带走的已经够了，别再装了。");
            if(appetite.Left==0&&!appetite.CanFinish(item))
                return Reject("吃饱了，这道先留给别人吧。");
            if(!item.SkipsMeal||guest.Purpose==MealPurpose.Procurement)
            {
                space+=item.CapacityCost;
                alcohol+=item.AlcoholMl;
                result.Calories=(int)Math.Min(int.MaxValue,(long)result.Calories+Math.Max(0,p.Calories));
            }
            // A banquet is pre-ordered for several people; six copies of a
            // starter go to six people, not six courses to the same appetite.
            if(!item.SkipsMeal&&terms.Booking==null)appetite.Serve(item,result.Calories);
            if(p.IsDrink)cups++;
            result.Subtotal+=item.Price;
            lines.Add(item);
        }
        if(lines.Count==0)return Reject("还没有上菜。");
        result.UsedCapacity=(int)Math.Min(int.MaxValue,decimal.Ceiling(space));
        if(alcohol>guest.MaxAlcoholMl)return Reject("我就这点酒量，再喝要误事。");
        if(result.UsedCapacity>guest.Capacity)return Reject("吃不下这么多，换小份试试。");
        if(cups>guest.MaxDrinks)return Reject("喝的已经够了。");

        // Role selection is based on food and real portions, not screen order.
        // Sequence only changes the appetite for further courses.
        var ordered=lines.OrderByDescending(i=>i.Price).ThenBy(i=>i.Id,StringComparer.Ordinal).ToArray();
        var dining=ordered.Where(i=>!i.SkipsMeal).ToArray();
        var mains=ordered.Where(i=>i.EnoughMain(guest)).ToArray();
        var dishes=ordered.Where(i=>!i.Portion.IsDrink&&!i.Dessert&&!i.Cold&&!i.Soup).ToArray();
        var matching=dishes.Where(i=>(guest.RequiredMain.Length==0||i.Portion.IsMainIngredient(guest.RequiredMain))&&
            (guest.RequiredIngredient.Length==0||IngredientOrigin.Amount(i.Portion,guest.RequiredIngredient)>=guest.MainSolids)).ToArray();
        if(dishes.Length>0&&matching.Length==0)
            return Reject(guest.RequiredIngredient.Length>0?"主菜的指定原料不够。":"主菜里少了我要的"+guest.RequiredMain+"。");

        bool listed=guest.Menu is {Choice:MenuChoice.Listed,Settled:false};
        bool orderedRecipe=listed&&ordered.Any(i=>i.Matches(guest.Menu));
        bool missingOrder=listed&&guest.Menu!.FixedIngredients&&!orderedRecipe;
        if(missingOrder&&(guest.Menu!.IsDrink?cups>0:guest.Menu.Recipe?.Method=="冷拼"?
            ordered.Any(i=>i.Cold):dishes.Any(i=>!i.Side)))
            return Reject("指定的原料或产地没对上。");
        bool missingMain=(guest.RequiredMain.Length!=0||guest.RequiredIngredient.Length!=0)&&
            !matching.Any(i=>i.EnoughMain(guest));
        bool missingHot=guest.HotOrder.Length>0&&dishes.Length==0;
        var main=matching.FirstOrDefault(i=>!i.SkipsMeal&&i.EnoughMain(guest));
        result.MainCount=mains.Length;
        var drinks=dining.Where(i=>i.EnoughDrink).ToArray();
        result.DrinkCount=drinks.Length;
        var drink=drinks.FirstOrDefault(i=>!terms.RequiresAlcohol||i.IsAlcohol);
        var side=dining.FirstOrDefault(i=>i!=main&&i.EnoughSide&&i.Cold);
        var other=dining.FirstOrDefault(i=>i!=main&&i!=side&&i.EnoughSide);
        var soup=dining.FirstOrDefault(i=>i.Soup);
        var dessert=dining.FirstOrDefault(i=>i.Dessert&&i.Portion.SolidAmount>=.2m);
        if(main!=null)result.Served|=Course.Main;
        if(drink!=null)result.Served|=Course.FirstDrink;
        if(drinks.Length>=2)result.Served|=Course.LastDrink;
        if(side!=null)result.Served|=Course.Starter;
        if(other!=null)result.Served|=Course.Side;
        if(soup!=null)result.Served|=Course.Soup;
        if(dessert!=null)result.Served|=Course.Dessert;
        bool procurement=guest.Purpose==MealPurpose.Procurement;
        bool full=procurement?mains.Length>=guest.PartySize:
            main!=null&&drink!=null&&(side!=null||!terms.RequiresCold&&(other!=null||soup!=null||dessert!=null));
        bool pair=main!=null&&drink!=null;
        bool contracted=terms.ContractPrice>0;
        if(terms.Booking!=null)
        {
            result.BookedPeople=guest.PartySize;
            if(!procurement)
            {
                int plates=dining.Count(i=>i.EnoughMain(guest));
                int cold=dining.Count(i=>i.Cold&&i.EnoughSide);
                if(plates+cold+drinks.Length!=ordered.Length)
                    return Reject("这桌每人要一份主菜、一份冷盘和一杯饮料。");
                if(plates>guest.PartySize||cold>guest.PartySize||drinks.Length>guest.PartySize)
                    return Reject("这一道已经够每人一份了。");
                full=plates==guest.PartySize&&cold==plates&&drinks.Length==plates;
            }
        }
        bool allCourses=full&&(!listed||orderedRecipe);
        result.Complete=contracted?allCourses:guest.DrinkOnly?drinks.Length>0||dining.Any(i=>TableItem.IsServingWater(i.Portion)):
            procurement?full:guest.Kind==OrderKind.Specific&&listed?orderedRecipe:
            guest.Kind==OrderKind.Reservation?full:mains.Length>0;
        result.Appetite=appetite.Left;
        int willingness=Willingness(guest,lines,orderedRecipe);
        result.Willingness=willingness;
        long delta=0;
        if(terms.Booking!=null&&contracted)
        {
            int required=guest.PartySize*(procurement?1:3);
            if(ordered.Length>required)return Reject("订单已经够了。");
            // The counter may display progress for a partial contract; the
            // whole amount remains unpayable until every person has food.
            delta=(long)terms.ContractPrice*ordered.Length/required-result.Subtotal;
        }
        else if(contracted&&allCourses)
        {
            // An agreed banquet covers only the mandatory items. A second
            // glass remains a separate purchase, never a second set bonus.
            long covered=procurement?mains.Take(guest.PartySize).Sum(i=>(long)i.Price):
                (long)main!.Price+drink!.Price+(side??other??soup??dessert)!.Price;
            delta=terms.ContractPrice-covered;
        }
        else if(!procurement&&(terms.AllowPartial||!contracted))
        {
            if(pair)
            {
                long pairValue=(long)main!.Price+drink!.Price;
                var third=side??other??soup??dessert;
                int quality=Math.Min(main.Portion.Score,drink.Portion.Score);
                int pairRate=guest.Purpose switch
                {
                    MealPurpose.Hungry=>10,MealPurpose.Regular=>15,MealPurpose.Payday=>20,_=>18
                };
                delta=terms.PairBonus>0?terms.PairBonus:pairValue*pairRate/100;
                if(full&&terms.CompleteBonus>0)delta=terms.CompleteBonus;
                else if(third!=null&&guest.Purpose!=MealPurpose.Hungry)
                {
                    quality=Math.Min(quality,third.Portion.Score);
                    int rate=quality>=250?65:quality>=180?52:quality>=140?38:28;
                    if(guest.Purpose is MealPurpose.Gourmet or MealPurpose.Business or MealPurpose.Destination)rate+=10;
                    if(side==null&&other!=null)rate=Math.Min(rate,35);
                    delta=Math.Max(delta,(pairValue+third.Price)*rate/100);
                }
            }
            else if(main!=null)
            {
                // A costlier staple does not invalidate the meat and vegetable
                // that go with it. One physical dish cannot take two roles.
                foreach(var meat in dining.Where(i=>i.EnoughMain(guest)&&i.Portion.IsMainIngredient("肉")))
                    foreach(var vegetable in dining.Where(i=>i!=meat&&i.Portion.SolidAmount>=.4m&&i.Portion.IsMainIngredient("蔬菜")))
                    {
                        var starch=dining.FirstOrDefault(i=>i!=meat&&i!=vegetable&&i.EnoughMain(guest)&&i.Portion.IsMainIngredient("主食"));
                        if(starch!=null)delta=Math.Max(delta,((long)meat.Price+vegetable.Price+starch.Price)*15/100);
                    }
            }
        }
        bool fixedPrice=contracted&&(allCourses||terms.Booking!=null);
        if(!fixedPrice&&delta>0)delta=Math.Max(0,Math.Min(delta,(long)willingness-result.Subtotal));
        long due=result.Subtotal+delta;
        if(due>guest.Wallet)return Reject(guest.Class<=BuyerClass.Worker?
            "老板……是不是端错桌了？我可付不起。":"钱没带够，少来一道吧。");
        if(due>willingness)return Reject("这顿我不打算花这么多，少来一点吧。");
        if(due<lines.Count)return Reject("约好的价钱不够逐份结算。");
        result.Bonus=(int)delta;
        result.Total=(int)due;
        result.Prices=Allocate(ordered,result.Subtotal,result.Total);
        result.Accepted=true;
        // A drink or side may be served first, but cannot fulfill a locked
        // recipe. Ordinary preferences and unlocked listings stay optional.
        result.CanCheckout=!missingOrder&&!missingMain&&!missingHot&&(!contracted||allCourses||terms.AllowPartial);
        if(missingOrder)result.Reason="还缺指定的"+guest.Menu!.Dish;
        else if(missingMain)result.Reason=guest.RequiredMain.Length==0?"还缺用指定原料做的足量主菜":"还缺足量的"+guest.RequiredMain+"主菜";
        else if(missingHot)result.Reason="还缺"+guest.HotOrder;
        else if(!result.CanCheckout)result.Reason="这桌约好一起结，菜还没齐。";
        bool room=due<willingness&&space<guest.Capacity;
        result.DessertOnly=room&&result.Appetite==0&&appetite.HasDessertRoom&&
            !guest.DrinkOnly&&guest.Capacity-space>=4m;
        result.CanTakeMore=result.DessertOnly||room&&result.Appetite>0&&
            (!guest.DrinkOnly||cups<guest.MaxDrinks);
        result.Reaction=guest.Upper&&lines.Any(i=>i.Portion.Score>=250&&i.Has("合成"))?"你说这是合成的？真吃不出来。":
            result.DessertOnly?"实在吃不下正餐了。要是有份好甜点，倒还想尝尝。":
            result.Appetite==0?"已经很饱了，先结这些吧。":
            result.Bonus>0?"这几样一起吃正合适。":main!=null&&cups==0&&result.CanTakeMore?"有合适的喝的吗？":"就这么上吧。";
        return result;
    }

    private sealed class AppetiteMeter
    {
        private readonly TableGuest guest;
        private bool heavy,acid,finish;
        private int desire=100;
        private string? previous;
        internal int Left {get;private set;}=100;
        internal AppetiteMeter(TableGuest guest)=>this.guest=guest;
        internal bool HasDessertRoom=>!finish;
        internal bool CanFinish(TableItem item)=>!finish&&!item.SkipsMeal&&item.Dessert&&
            item.Portion.Score>=150&&item.Portion.SolidAmount>=.2m;

        internal void Serve(TableItem i,int calories)
        {
            bool finalTaste=Left==0;
            if(!acid&&i.Cold&&i.Flavor("酸味")>0){desire+=12;acid=true;}
            if(heavy&&i.PlainDrink){desire+=10;heavy=false;}
            if(i.Greasy&&!heavy){desire-=10;heavy=true;}
            if(i.Flavor("甜味")>2)desire-=10;
            if(!finish&&i.Dessert&&i.Portion.Score>=150){desire+=8;finish=true;}
            string signature=i.Portion.IsDrink?"饮品":RecipeTaste.Read(i.Portion).Describe();
            if(signature==previous)desire-=12;
            previous=signature;
            int satiation=guest.TargetCalories>0?(int)Math.Min(100,(long)calories*75/guest.TargetCalories):0;
            Left=finalTaste?0:Math.Clamp(desire-satiation,0,100);
        }
    }

    private static int Willingness(TableGuest guest,List<TableItem> lines,bool listed)
    {
        int quality=lines.Max(i=>i.Portion.Score);
        int recommend=quality>=230?18:quality>=160?10:0;
        if(listed)recommend+=5;
        if(guest.PreferredTaste.Length>0&&lines.Any(i=>i.Flavor(guest.PreferredTaste)>.2m))recommend+=8;
        if(guest.Purpose==MealPurpose.Curious&&lines.Any(i=>i.Has("奢侈品")||i.Has("进口")))recommend+=12;
        if(guest.Favorite is { } favorite&&lines.Any(i=>favorite.Matches(RecipeTaste.Read(i.Portion,favorite.Main,favorite.Flavor))))
            recommend+=guest.Purpose==MealPurpose.Nostalgia?20:10;
        recommend+=Math.Clamp(guest.Familiarity,0,5)*2;
        if(guest.Purpose==MealPurpose.Hungry)recommend=Math.Min(recommend,5);
        // The extra spend was offered for the dish this customer ordered.
        // Recompute on each quote, so removing that dish removes the offer.
        int budget=listed&&guest.Menu is { } order?Math.Max(guest.Budget,order.Price):guest.Budget;
        return (int)Math.Min(guest.Wallet,(long)budget*(100+recommend)/100);
    }

    // Allocate the one receipt using largest remainders. Only reserve 1 per
    // item on a discount. Sort ties by physical ID, never by UI enumeration.
    private static IReadOnlyDictionary<string,int> Allocate(TableItem[] lines,int subtotal,int total)
    {
        int reserve=total<subtotal?1:0;
        int amount=total-reserve*lines.Length;
        var prices=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var i in lines)prices.Add(i.Id,reserve+(int)((long)amount*i.Price/subtotal));
        int remainder=total-prices.Values.Sum();
        foreach(var i in lines.OrderByDescending(i=>(long)amount*i.Price%subtotal).ThenBy(i=>i.Id,StringComparer.Ordinal).Take(remainder))
            prices[i.Id]++;
        return prices;
    }
}
