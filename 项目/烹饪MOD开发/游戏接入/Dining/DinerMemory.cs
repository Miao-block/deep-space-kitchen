#if COOKING_DINER && COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string RegularPrefix=ModEntry.Id+".regular.v1.";

    private sealed class Remembrance
    {
        public string Guest { get; set; } = "";
        public int Day { get; set; }
        public RecipeTaste Taste { get; set; } = new();
        public DinerBond? Bond {get;set;}
    }

    // Keep personal history only for the first scheduled seat of a named regular.
    // A trial visit or a second buyer with the same display name is anonymous.
    private static void BeginDinerVisit(StoreClient client,Meal meal,PlayerStore store,int day,int seat,bool first)
    {
        var visit=VisitFor(client);
        if (visit.Owner!=null || seat<0) return;
        visit.Owner=new(store);
        visit.Day=day;
        visit.Seat=seat;
        if (first && meal.Id is "shift" or "joint" or "porter" or "lift" or "beam" or "hydro" or "critic" or "nurse")
        {
            visit.Person=meal.Id;
            var data=store.ModData();
            if (data.TryGetValue(RegularPrefix+meal.Id,out string? encoded))
            {
                try
                {
                    var saved=JsonConvert.DeserializeObject<Remembrance>(encoded);
                    if (saved!=null && saved.Guest==meal.Id && saved.Day>0 && saved.Day<=day)
                    {
                        visit.RememberedToday=saved.Day==day;
                        if (!visit.RememberedToday && saved.Taste?.Complete()==true)
                            visit.Previous=saved.Bond is {Level:>=3,Favorite:{ } favorite}&&favorite.Complete()?favorite:saved.Taste;
                    }
                }
                catch (JsonException) { log?.Log("[Cooking] 熟客口味无法读取 "+meal.Id); }
            }
        }
        SelectMenuOrder(client,meal,store,visit);
    }

    static partial void SelectMenuOrder(StoreClient client,Meal meal,PlayerStore store,CounterVisit visit);
    static partial void MenuPaid(StoreClient client,Meal meal,PlayerStore store,CounterVisit visit,RecipeTaste taste);

    private static string? ReturnRequest(CounterVisit visit)
    {
        if (visit.Previous is not { } old) return null;
        return (visit.Person switch {
            "shift"=>"开工前还想吃上回那份。",
            "joint"=>"上回那盘，今天再来一份。",
            "porter"=>"又要进冷库了，给我做老样子吧。",
            _=>"今天还想吃你上次做的那道。"
        })+" "+old.Describe()+(old.SolidAmount>0?$" · {old.SolidAmount:0.###}份":"")+
           (visit.Person=="porter"?" · 忌辣味":visit.Person=="joint"?" · 盘装":"");
    }

    private static string ReactionToChange(string id,bool same) => (id,same) switch {
        ("shift",true)=>"就是这口！吃完能扛到收工。",
        ("shift",false)=>"今天换了个做法？我尝尝。",
        ("joint",true)=>"对，就是这味儿。工友还托我打听呢。",
        ("joint",false)=>"跟上回不太一样。行，换换口味。",
        ("porter",true)=>"还记得我的口味啊，谢啦！",
        (_,true)=>"有心了，还记得我喜欢的味道。",
        _=>"今天这份倒是新鲜，带回去尝尝。"
    };

    private static void RememberMeal(StoreClient client,Meal meal,PlayerStore store,CounterVisit visit,RecipeTaste taste,
        int? score=null,int? itemNumber=null)
    {
        // Dinner pays one receipt for several physical rows. Wait for the
        // full set, or the first cold side could consume a main reservation.
        if(visit.Table!=null)return;
        int paid=0;
        if(itemNumber.HasValue&&store.soldItemsTracker!=null)
            for(int i=store.soldItemsTracker.Count-1;i>=0;i--)
            {
                var row=store.soldItemsTracker[i];
                if(row.itemUniqueId!=itemNumber.Value||row.clientId!=client.identifier)continue;
                paid=(int)Math.Clamp((long)row.soldPrice,0,int.MaxValue);
                break;
            }
        if (!CurrentMeal(visit,store))return;
        MenuPaid(client,meal,store,visit,taste);
        SaveVisitTaste(client,meal,store,visit,taste,score??0,paid,false);
    }

    private static void SaveVisitTaste(StoreClient client,Meal meal,PlayerStore store,CounterVisit visit,
        RecipeTaste taste,int score,int payment,bool helped)
    {
        if (visit.Person==meal.Id && !visit.RememberedToday)
        {
            visit.RememberedToday=true;
            var data=store.ModData();
            var key=RegularPrefix+meal.Id;
            // A second queue assembled today cannot overwrite the first paid meal.
            DinerBond? bond=null;
            RecipeTaste? previous=null;
            if (data.TryGetValue(key,out string? prior))
            {
                try
                {
                    var old=JsonConvert.DeserializeObject<Remembrance>(prior);
                    if (old==null || old.Guest!=meal.Id || old.Day>=visit.Day) return;
                    bond=old.Bond;
                    previous=old.Taste;
                }
                catch (JsonException) { return; }
            }
            bond??=new DinerBond();
            if(payment>0)bond.Record(meal.Id,visit.Day,taste,score,payment,helped);
            var useful=taste.Complete();
            data[key]=JsonConvert.SerializeObject(new Remembrance {Guest=meal.Id,Day=visit.Day,Taste=useful?taste:previous??new(),Bond=bond});
            if (visit.Previous!=null&&useful)
            {
                string change=visit.Previous.Difference(taste);
                visit.Recognized=visit.Previous.Matches(taste)&&change=="";
                string line=change==""?ReactionToChange(meal.Id,visit.Recognized):change+"，换换口味也好。";
                client.acceptDealDialogue?.SetText(meal.Name,line);
                client.repeatDialogue?.SetText(meal.Name,line);
            }
        }
    }

    // Read-only snapshots. SaveVisitTaste reads its own writable copy.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Dictionary<string,string>,
        Dictionary<string,(string Text,DinerBond? Bond)>> bondViews=new();
    private static DinerBond? ReadBond(Dictionary<string,string> data,string id)
    {
        if(!data.TryGetValue(RegularPrefix+id,out var encoded))return null;
        var cache=bondViews.GetValue(data,_=>new());
        if(cache.TryGetValue(id,out var prior)&&prior.Text==encoded)return prior.Bond;
        DinerBond? bond=null;
        try
        {
            var memory=JsonConvert.DeserializeObject<Remembrance>(encoded);
            if(memory?.Guest==id&&memory.Bond?.Guest==id&&memory.Bond.Day<=memory.Day)bond=memory.Bond;
        }
        catch(JsonException) { }
        cache[id]=(encoded,bond);
        return bond;
    }

    private static void SetTableMemory(CounterVisit visit,TableGuest guest)
    {
        if(visit.Person==guest.Id&&visit.Owner!=null&&visit.Owner.TryGetTarget(out var shop))
        {
            var bond=ReadBond(shop.ModData(),guest.Id);
            guest.Familiarity=bond?.Level??0;
            guest.Favorite=bond?.Favorite??visit.Previous;
            if(guest.Familiarity>=3&&guest.Favorite!=null)
            {
                guest.Purpose=MealPurpose.Nostalgia;
                guest.Request=ReturnRequest(visit)??bond!.Greeting;
            }
            else if(visit.Previous!=null)guest.Request=ReturnRequest(visit)??guest.Request;
        }
        if(visit.Menu is not {Settled:false} order)return;
        guest.Menu=order;
        guest.Request=MenuGreeting(order);
        if(order.Choice==MenuChoice.Listed)guest.Kind=OrderKind.Specific;
    }

    private static void RememberTable(StoreClient client,CounterVisit visit,PlayerStore store,List<PlaceSetting> rows)
    {
        if(!CurrentMeal(visit,store)||visit.Table is not {Paid:true,Bill:{ } bill} table||
            !ReferenceEquals(client,table.Buyer)||bill.Total<=0||rows.Count==0||
            rows.Any(r=>!visit.Paid.Contains(r.Number)))return;
        var requested=rows.FirstOrDefault(r=>r.Food.Matches(visit.Menu));
        var row=requested??rows.FirstOrDefault(r=>r.Food.EnoughMain(table.Guest))??
            rows.FirstOrDefault(r=>!r.Food.Portion.IsDrink)??rows[0];
        var dish=row.Food.Portion;
        if(visit.Menu is {Settled:false} order)
            RecordMenuPayment(client,table.Meal,store,visit,order,requested!=null);
        // Do not award friendship for an empty vessel, tasting sip, small cut
        // or water alone. Check the meal, not just its first product.
        if(!rows.Any(r=>r.Food.EnoughMain(table.Guest)||r.Food.EnoughDrink||
            r.Food.Cold&&r.Food.EnoughSide||r.Food.Soup&&r.Food.VolumeUl>=400000||
            r.Food.Dessert&&r.Food.Portion.SolidAmount>=.5m))return;
        if(!bill.Prices.TryGetValue(row.Food.Id,out var paid)||paid<=0)return;
        var taste=row.Recipe??RecipeTaste.Read(dish);
        bool helped=table.Guest.Class<=BuyerClass.Worker&&dish.Score>=125&&dish.Value>0&&paid<=dish.Value/2;
        SaveVisitTaste(client,table.Meal,store,visit,taste,dish.Score,paid,helped);
    }

    private static string TableParting(CounterVisit visit,TableQuote quote)
    {
        if(visit.Recognized)return "没错，还是我喜欢的老味道。";
        if(visit.Menu is {Choice:MenuChoice.Listed,Settled:true}&&quote.Complete)return "这就是菜单上那份，没让我白跑。";
        if(visit.Person!=null&&visit.Owner!=null&&visit.Owner.TryGetTarget(out var store)&&
            ReadBond(store.ModData(),visit.Person) is {CanOrderForCrew:true} bond)return bond.Greeting;
        return quote.Reaction.Length>0?quote.Reaction:"吃好了，谢谢。";
    }

    // Read-only event facts for the apprentice camera. A returned plate or a
    // successful preview must never look like a paid recreation.
    internal static bool AskedForUsual(StoreClient client) =>
        visits.TryGetValue(client,out var visit) && visit.Previous!=null;
    internal static bool PaidForUsual(StoreClient client) =>
        visits.TryGetValue(client,out var visit) && visit.Recognized;
}
#endif
