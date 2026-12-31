namespace ProbablyStolenCooking.Core;

public enum MenuChoice { Listed, OffMenu, Chef }

public sealed class MenuListing
{
    public int Version { get; set; } = 1;
    public int Row { get; set; }
    public long Revision { get; set; }
    public int Price { get; set; }
    public int Limit { get; set; }
    public bool Listed { get; set; }
    public bool FixedIngredients {get;set;}
    public int SoldDay { get; set; }
    public int Sold { get; set; }

    public bool Valid(int row) => Version==1 && Row==row && Row>=0 && Row<RecipeMemory.Limit &&
        Revision>=0 && Price>=0 && Limit>=0 && SoldDay>=0 && Sold>=0;
    public int Remaining(int day)=>Math.Max(0,Limit-(day==SoldDay ? Sold : 0));

    public bool CanOrder(RecipeMemory? card,string guest,int day,int budget) =>
        Listed && Price>0 && Price<=budget && Remaining(day)>0 && card!=null && Revision==card.Revision &&
        card.Valid() && (card.Pieces.Length>0||card.IsDrink&&card.DrinkVolume>0) && card.Taste.Complete() &&
        (!FixedIngredients||card.Ingredients.Length>0||card.Origins.Length>0) &&
        card.Eligible.Contains(guest,StringComparer.Ordinal);

    public bool Edit(long revision,int price,int limit,bool listed)
    {
        if (revision<=0 || price<0 || limit<0 || listed && (price==0 || limit==0)) return false;
        Revision=revision;
        Price=price;
        Limit=limit;
        Listed=listed;
        return true;
    }

    // Quota is per physical line for this business day, independent of edits
    // or substitutions. Even a deleted card can have an outstanding sale.
    public void Record(int day)
    {
        if (SoldDay!=day) { SoldDay=day; Sold=0; }
        if (Sold<int.MaxValue) Sold++;
    }
}

public sealed class MenuSelection
{
    public int Version { get; set; } = 1;
    public uint Seed { get; set; }
    public int Day { get; set; }
    public int Seat { get; set; }
    public string Guest { get; set; } = "";
    public MenuChoice Choice { get; set; }
    public int Row { get; set; } = -1;
    public long Revision { get; set; }
    public int Price { get; set; }
    public string Dish { get; set; } = "";
    public string Request { get; set; } = "";
    public RecipeTaste? Recipe { get; set; }
    public bool Settled { get; set; }
    public bool IsDrink {get;set;}
    public bool FixedIngredients {get;set;}
    public string MainFamily {get;set;}="";
    public string[] Ingredients {get;set;}=Array.Empty<string>();
    public string[] Origins {get;set;}=Array.Empty<string>();

    public bool BelongsTo(uint seed,int day,int seat,string guest) =>
        Version==1 && Seed==seed && Day==day && Seat==seat && Guest==guest &&
        !string.IsNullOrWhiteSpace(Request) && MainFamily!=null && Ingredients!=null && Origins!=null &&
        (!FixedIngredients||Ingredients.Length>0||Origins.Length>0) &&
        (Choice==MenuChoice.Listed ? Row>=0 && Row<RecipeMemory.Limit && Revision>0 && Price>0 &&
            !string.IsNullOrWhiteSpace(Dish) && Recipe?.Complete()==true :
            Choice is MenuChoice.OffMenu or MenuChoice.Chef && Row==-1 && Price==0);

    public bool Matches(RecipeTaste served)=>Choice==MenuChoice.Listed && Recipe?.Matches(served)==true;

    public bool MatchesDish(FinishedPortion portion)
    {
        if(Choice!=MenuChoice.Listed||portion.IsConsumed||portion.IsEmpty||
            portion.IsDrink!=IsDrink||Recipe==null||!Recipe.Complete())return false;
        var actual=RecipeTaste.Read(portion,Recipe.Main);
        if(!Recipe.Matches(actual)&&(MainFamily.Length==0||MenuFood.Family(portion)!=MainFamily||
            actual.Method!=Recipe.Method||actual.Flavor!=Recipe.Flavor))return false;
        if(!FixedIngredients)return true;
        var sources=MenuFood.MainSources(portion);
        var origins=MenuFood.Origins(portion);
        return (Ingredients.Length>0||Origins.Length>0)&&Ingredients.All(sources.Contains)&&Origins.All(origins.Contains);
    }

    public static MenuSelection? Choose(uint seed,int day,int seat,string guest,int budget,
        IEnumerable<(MenuListing Line,RecipeMemory? Card)> menu)
    {
        if (seat<0 || day<=0 || budget<=0) return null;
        var choices=menu.Where(p=>p.Line.CanOrder(p.Card,guest,day,budget)).ToArray();
        if (choices.Length==0) return null;
        // A separate draw avoids changing the existing daily visit schedule.
        uint draw;
        unchecked
        {
            draw=seed ^ ((uint)day*0x9e3779b9u) ^ ((uint)(seat+1)*0x85ebca6bu);
            draw=(draw^(draw>>16))*0x7feb352du;
            draw=(draw^(draw>>15))*0x846ca68bu;
            draw^=draw>>16;
        }
        var order=new MenuSelection { Seed=seed, Day=day, Seat=seat, Guest=guest, Choice=(MenuChoice)(draw%3) };
        if (order.Choice==MenuChoice.Listed)
        {
            var (line,card)=choices[draw/3%choices.Length];
            var taste=card!.Taste;
            order.Row=line.Row;
            order.Revision=line.Revision;
            order.Price=line.Price;
            order.Dish=card.Name;
            order.MainFamily=card.MainFamily;
            order.IsDrink=card.IsDrink;
            order.FixedIngredients=line.FixedIngredients;
            if(line.FixedIngredients)
            {
                order.Ingredients=card.Ingredients.ToArray();
                order.Origins=card.Origins.ToArray();
            }
            order.Recipe=new RecipeTaste {Main=taste.Main,Method=taste.Method,Flavor=taste.Flavor};
        }
        return order;
    }
}
