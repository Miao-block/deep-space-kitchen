#if COOKING_WALL && COOKING_DINER
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string LineKey=ModEntry.Id+".menu.line.v1.";
    private const string OrderKey=ModEntry.Id+".menu.order.v1.";
    internal static bool MenuEnabled => NotebookEnabled;
    internal static int MenuChanges { get; private set; }

    private static bool OrdinaryDiner(Meal meal)=>UsesTableService(meal)&&meal.Regular&&meal.Drink==null&&
        meal.Id!="joint"&& // the welder always needs a hot plate, even after a drink
        (meal.AnyEdible || meal.Flexible || meal.UpperWalkIn);

    private static bool MenuGuest(string id)=>Meals.TryGetValue(GuestPrefix+id,out var meal)&&
        meal.Id==id&&OrdinaryDiner(meal);

    // A notebook entry may predate the split between table and specialist
    // sales. Filter its detached copy, never rewrite a page just by reading it.
    private static void FilterMenuAudience(RecipeMemory card)
    {
        if(Array.Exists(card.Eligible,id=>!MenuGuest(id)))
            card.Eligible=Array.FindAll(card.Eligible,MenuGuest);
    }

    private static bool ServingFits(RecipeMemory card,TableGuest guest)
    {
        if(card.Score<guest.MinimumScore)return false;
        if(card.Packaged&&!card.IsDrink)return true;
        decimal space=card.ServingCapacity??(card.IsDrink?card.DrinkVolume*.000056m:card.Taste.SolidAmount*20m);
        return space<=guest.Capacity&&card.AlcoholMl<=guest.MaxAlcoholMl;
    }

    // Record eligibility against the actual plated food, without retaining a
    // dish or estimating its tags from a name. The delivered food is checked
    // again against the current customer's full refusal rule before payment.
    static partial void MatchRecipe(RecipeMemory card,FinishedPortion dish)
    {
        card.Eligible=Array.Empty<string>();
        if(!card.Taste.Complete()||card.IsDrink!=dish.IsDrink||
            (card.IsDrink?TableDrinkIssue(null,dish)!="":card.Pieces.Length==0))return;
        var item=new TableItem("recipe",dish,1,card.Packaged);
        card.ServingCapacity=item.CapacityCost;
        card.AlcoholMl=item.AlcoholMl;
        card.Eligible=Meal.All.Where(m=>OrdinaryDiner(m)&&
            (card.IsDrink||m.Refusal(dish,card.Packaged,true)=="")&&
            item.Refusal(new TableGuest {MinimumScore=m.Minimum,Avoid=m.Avoid,AvoidLiquid=m.AvoidLiquid,
                Upper=m.Upper,AllowAlcohol=TableGuest.AllowsAlcohol(m.Id)&&m.AvoidLiquid!="酒类"})=="")
            .Select(m=>m.Id).ToArray();
    }

    internal static MenuListing? ReadListing(Dictionary<string,string> data,int row)
    {
        if (row<0 || row>=RecipeMemory.Limit) return null;
        if (!data.TryGetValue(LineKey+row,out var raw)) return new MenuListing {Row=row,Limit=1};
        try
        {
            var line=JsonConvert.DeserializeObject<MenuListing>(raw);
            if (line?.Valid(row)==true) return line;
        }
        catch (JsonException) { }
        return null;
    }

    private static void WriteListing(Dictionary<string,string> data,MenuListing line)
    {
        data[LineKey+line.Row]=JsonConvert.SerializeObject(line);
        MenuChanges++;
    }

    internal static bool EditListing(Dictionary<string,string> data,int row,long revision,int price,int limit,bool listed)
    {
        if (!MenuEnabled || (listed&&row>=AvailableRecipes(data)) ||
            ReadRecipe(data,row,out _) is not { } card || card.Revision!=revision ||
            listed && (!card.Taste.Complete() || card.Eligible.Length==0) ||
            ReadListing(data,row) is not { } line) return false;
        if(line.Revision!=revision)line.FixedIngredients=false;
        if(!line.Edit(revision,price,limit,listed))return false;
        if(PlayerStore.HasInstance)
        {
            int day=Math.Max(1,StoreStation.GetDayCounter());
            if(HeldForMenu(data,row,day)>line.Remaining(day))return false;
        }
        WriteListing(data,line);
        return true;
    }

    internal static bool SetFixedIngredients(Dictionary<string,string> data,int row,long revision,bool fixedIngredients)
    {
        if(!MenuEnabled||row<0||row>=AvailableRecipes(data)||ReadRecipe(data,row,out _) is not { } card||
            card.Revision!=revision||ReadListing(data,row) is not { } line||
            fixedIngredients&&card.Ingredients.Length+card.Origins.Length==0)return false;
        if(line.Revision!=revision)
        {
            line.Listed=false;
            line.Revision=revision;
        }
        line.FixedIngredients=fixedIngredients;
        WriteListing(data,line);
        return true;
    }

    private static MenuSelection? RestoreOrder(Dictionary<string,string> data,uint seed,int day,int seat,string? guest)
    {
        if (!data.TryGetValue(OrderKey+seat,out var raw)) return null;
        try
        {
            var order=JsonConvert.DeserializeObject<MenuSelection>(raw);
            if (order!=null && !string.IsNullOrWhiteSpace(order.Guest) &&
                order.BelongsTo(seed,day,seat,guest??order.Guest)&&
                (order.Settled||MenuGuest(order.Guest))) return order;
        }
        catch (JsonException) { }
        return null;
    }

    // The saved orders are the reservation ledger. Recreating the queue must
    // not reserve again, nor should a rewritten recipe free its physical slot.
    private static int[] HeldByRow(Dictionary<string,string> data,uint seed,int day,int exceptSeat=-1)
    {
        var held=new int[RecipeMemory.Limit];
        foreach(string key in data.Keys)
        {
            if(!key.StartsWith(OrderKey,StringComparison.Ordinal) ||
                !int.TryParse(key.Substring(OrderKey.Length),out int seat) || seat<0 || seat==exceptSeat ||
                key!=OrderKey+seat)continue;
            if(RestoreOrder(data,seed,day,seat,null) is {Choice:MenuChoice.Listed,Settled:false} order)
                held[order.Row]++;
        }
        return held;
    }

    internal static int HeldForMenu(Dictionary<string,string> data,int row,int day) =>
        PlayerStore.HasInstance && ReferenceEquals(PlayerStore.Instance.ModData(),data) &&
        row>=0 && row<RecipeMemory.Limit ? HeldByRow(data,VisitSeed(PlayerStore.Instance),day)[row] : 0;

    // The menu influences who takes an existing ordinary seat. It never
    // changes seat count, floor, random state or a specialist's invitation.
    private static int PreferMenuVisitor(uint seed,int day,int reputation,int seat,int[] pool,int start,int[] assigned)
    {
        if(!MenuEnabled||reputation<0||pool.Length<2||start<0||start>=pool.Length||
            !PlayerStore.HasInstance||PlayerStore.Instance is not { } store||VisitSeed(store)!=seed||
            StoreStation.GetDayCounter()!=day)return start;
        bool Candidate(Meal m)=>OrdinaryDiner(m)&&m.Id is not ("mine" or "shift" or "porter");
        var original=Meal.All[pool[start]-1];
        if(!Candidate(original))return start;
        var data=store.ModData();
        var held=HeldByRow(data,seed,day,seat);
        var recipes=new List<(MenuListing,RecipeMemory?)>();
        for(int i=0;i<ChefStanding.MenuSlots(reputation);i++)
            if(ReadListing(data,i) is {Listed:true} line&&line.Remaining(day)>held[i]&&
                ReadRecipe(data,i,out _) is { } card&&card.Revision==line.Revision)
                recipes.Add((line,card));
        if(recipes.Count==0)return start;
        // Choose uses the same immutable seat draw as the actual request.
        // Off-menu or chef's choice visitors preserve their normal order.
        for(int offset=0;offset<pool.Length;offset++)
        {
            int index=(start+offset)%pool.Length;
            int slot=pool[index];
            var m=Meal.All[slot-1];
            if(!Candidate(m)||m.Upper!=original.Upper||assigned.Contains(slot)||ReadBond(data,m.Id)!=null)continue;
            var guest=TableGuest.Create(m.Id,day,seat,seed,reputation,upper:m.Upper);
            var order=MenuSelection.Choose(seed,day,seat,m.Id,guest.Wallet,recipes.Where(r=>ServingFits(r.Item2!,guest)));
            if(order==null)continue;
            if(order.Choice!=MenuChoice.Listed)return start;
            if(order.Recipe!.Main==m.Main||order.Recipe.Flavor==m.Taste||order.MainFamily==m.Main)return index;
        }
        return start;
    }

    static partial void SelectMenuOrder(StoreClient client,Meal meal,PlayerStore store,CounterVisit visit)
    {
        if (!OrdinaryDiner(meal) || visit.Seat<0 || visit.Previous!=null) return;
        var data=store.ModData();
        uint seed=VisitSeed(store);
        var saved=RestoreOrder(data,seed,visit.Day,visit.Seat,meal.Id);
        if (saved!=null)
        {
            if (!saved.Settled) visit.Menu=saved;
            return;
        }
        if (!MenuEnabled) return;
        var held=HeldByRow(data,seed,visit.Day,visit.Seat);
        var choices=new List<(MenuListing,RecipeMemory?)>();
        int slots=AvailableRecipes(data);
        var model=TableGuest.Create(meal.Id,visit.Day,visit.Seat,seed,WallPreview.OpeningReputation(store,visit.Day),upper:meal.Upper);
        for (int i=0;i<slots;i++)
        {
            var line=ReadListing(data,i);
            if (line?.Listed==true && line.Remaining(visit.Day)>held[i]&&
                ReadRecipe(data,i,out _) is { } card&&ServingFits(card,model))
                choices.Add((line,card));
        }
        // PreferMenuVisitor and BeginTable use the same roll. Keep the lower
        // counter cap only for direct visitors without a queued dining seat.
        int budget=visit.Queued?model.Wallet:Math.Min(model.Wallet,client.GetBudget());
        var order=MenuSelection.Choose(seed,visit.Day,visit.Seat,meal.Id,budget,choices);
        if (order==null) return;
        string avoid=(meal.Avoid==""?"":" · 忌"+meal.Avoid)+(meal.AvoidLiquid==""?"":" · 忌"+meal.AvoidLiquid);
        string conditions=$"至少{model.MinimumScore}分"+avoid+(order.FixedIngredients?" · 指定原料":"");
        order.Request=order.Choice switch
        {
            MenuChoice.Listed=>$"{order.Dish} · 标价 {order.Price}₵ · {order.Recipe!.Describe()} · "+conditions,
            MenuChoice.OffMenu=>"菜单外 · "+meal.Request,
            _=>$"你来做主 · 打算花 {Math.Min(model.Budget,budget)}₵ 左右 · "+conditions
        };
        data[OrderKey+visit.Seat]=JsonConvert.SerializeObject(order);
        visit.Menu=order;
        if(order.Choice==MenuChoice.Listed)MenuChanges++;
    }

    private static string MenuGreeting(MenuSelection order)=>order.Choice switch
    {
        MenuChoice.Listed=>$"菜单上这份{order.Dish}，给我来一份吧。",
        MenuChoice.OffMenu=>"菜单我看过了，能单给我做一道吗？",
        _=>"今天吃什么听你的，别超预算就行。"
    };

    private static string MenuResponse(MenuChoice choice,bool accepted)=> (choice,accepted) switch
    {
        (MenuChoice.Listed,true)=>"没有那道了？换这个也成。",
        (MenuChoice.Listed,false)=>"这份我吃不了。能换一道吗？",
        (MenuChoice.OffMenu,true)=>"行，就按你这份来。",
        (MenuChoice.OffMenu,false)=>"差了点意思，能再换样吗？",
        (MenuChoice.Chef,true)=>"听你的，就吃这个。",
        _=>"这个我吃不来。你再挑一道吧。"
    };

    private static string? OrderPreview(StoreClient guest,FinishedPortion dish,string refusal)
    {
        if (!visits.TryGetValue(guest,out var visit) || visit.Menu is not { Settled:false } order) return null;
        if (refusal!="") return order.Request+" · "+refusal;
        bool requested=order.MatchesDish(dish);
        return order.Request+(requested?" · 照单":order.FixedIngredients?" · 原料未对上":" · 可换菜");
    }

    private static bool CurrentOrder(PlayerStore store,CounterVisit visit,MenuSelection order) =>
        CurrentMeal(visit,store) &&
        RestoreOrder(store.ModData(),VisitSeed(store),visit.Day,visit.Seat,order.Guest) is {Settled:false} current &&
        current.Row==order.Row && current.Revision==order.Revision && current.Choice==order.Choice;

    private static void ReleaseMenuOrder(PlayerStore store,CounterVisit visit,bool queued=true)
    {
        if(visit.Menu is not {Settled:false} order || !CurrentOrder(store,visit,order))return;
        order.Settled=true;
        var data=store.ModData();
        if(queued)data[OrderKey+visit.Seat]=JsonConvert.SerializeObject(order);
        else data.Remove(OrderKey+visit.Seat); // failed admission can be retried
        if(order.Choice==MenuChoice.Listed)MenuChanges++;
    }

    static partial void MenuPaid(StoreClient client,Meal meal,PlayerStore store,CounterVisit visit,RecipeTaste taste)
    {
        if (visit.Menu is not {Settled:false} order || order.Guest!=meal.Id || !CurrentOrder(store,visit,order)) return;
        RecordMenuPayment(client,meal,store,visit,order,!order.FixedIngredients&&order.Matches(taste));
    }

    private static void RecordMenuPayment(StoreClient client,Meal meal,PlayerStore store,CounterVisit visit,
        MenuSelection order,bool requested)
    {
        if(order.Settled||order.Guest!=meal.Id||!CurrentOrder(store,visit,order))return;
        var data=store.ModData();
        if (requested && ReadListing(data,order.Row) is { } line && line.Remaining(visit.Day)>0)
        {
            line.Record(visit.Day);
            WriteListing(data,line);
        }
        ReleaseMenuOrder(store,visit);
        string response=requested ? meal.Done : MenuResponse(order.Choice,true);
        client.acceptDealDialogue?.SetText(meal.Name,response);
        client.repeatDialogue?.SetText(meal.Name,response);
    }
}
#endif
