namespace ProbablyStolenCooking.Core;

public enum FishCakeMatch { Other, Local, Favorite }

// Keep the original counter taste thresholds in one place. A named recipe
// and a substitution must agree on what "咸味" and "清淡" mean.
public static class MealFlavor
{
    public static bool Likes(FinishedPortion dish,string taste)
    {
        decimal weight=dish.TotalTasteWeight;
        if(weight<=0)return false;
        decimal Flavor(string k)=>dish.Tastes.TryGetValue(k,out var n)?n/weight:0;
        return taste switch
        {
            "清淡"=>dish.Tastes.Values.All(n=>n/weight<=1m)&&Flavor("辣味")==0,
            "淡咸"=>Flavor("咸味")>=0.25m&&Flavor("咸味")<=1m,
            _=>Flavor(taste)>=0.25m
        };
    }
}

// Read per-plate preparation. A fish bone and a piece of unrelated meat
// must never add up to a fillet. A dish name carries no evidence of origin.
public readonly struct RegionalFishCake
{
    public decimal Fillet {get;}
    public decimal Seared {get;}
    public decimal Root {get;}
    public decimal Roe {get;}
    public FishCakeMatch Filter {get;}
    public FishCakeMatch Medic {get;}
    public FishCakeMatch Alumnus {get;}

    public RegionalFishCake(FinishedPortion dish)
    {
        this=default;
        if(dish.IsConsumed||dish.IsEmpty||dish.IsDrink||dish.IsCharcoal||dish.SolidAmount<=0)return;
        bool large=true,fine=true;
        foreach(var piece in dish.Preparation)
        {
            if(piece.Amount<=0)continue;
            fine&=piece.Charring==0;
            if(piece.IdentityTags is not { } tags)continue;
            if(tags.Contains("鱼卵"))Roe+=piece.Amount;
            else if(tags.Contains("鱼")&&tags.Contains("肉"))
            {
                Fillet+=piece.Amount;
                bool fried=piece.Methods?.Order.Contains("贴底煎")==true;
                if(fried)Seared+=piece.Amount;
                large&=fried&&piece.Cut<=CutLevel.RoughChopped&&piece.Charring is >=25 and <50;
                fine&=piece.Cut==CutLevel.VeryFinelyMinced;
            }
            if(tags.Contains("淀粉根"))
            {
                Root+=piece.Amount;
                fine&=piece.Cut==CutLevel.Minced;
            }
        }
        decimal main=dish.SolidAmount/4;
        if(Seared>=main&&MealFlavor.Likes(dish,"咸味"))
            Filter=large?FishCakeMatch.Favorite:FishCakeMatch.Local;
        if(Fillet>=main&&Root>0)
            Medic=fine?FishCakeMatch.Favorite:FishCakeMatch.Local;
        if(Roe>=main&&Root>0&&MealFlavor.Likes(dish,"清淡"))
            Alumnus=Roe>=3?FishCakeMatch.Favorite:FishCakeMatch.Local;
    }

    public FishCakeMatch For(string id)=>id switch
    {
        "fish_filter"=>Filter,"fish_medic"=>Medic,"fish_alumnus"=>Alumnus,_=>FishCakeMatch.Other
    };
}
