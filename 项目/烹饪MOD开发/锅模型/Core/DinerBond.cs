namespace ProbablyStolenCooking.Core;

/// <summary>Only fixed identities get one bounded personal history. Never stores a GameItem or a plate.</summary>
public sealed class DinerBond
{
    public string Guest {get;set;}="";
    public int Day {get;set;}
    public int Visits {get;set;}
    public int Affinity {get;set;}
    public bool Helped {get;set;}
    public string Story {get;set;}="";
    public RecipeTaste? Favorite {get;set;}
    public RecipeTaste? Last {get;set;}
    public RecipeTaste? Worst {get;set;}
    public int BestScore {get;set;}=int.MinValue;
    public int WorstScore {get;set;}=int.MaxValue;
    public int Level=>Affinity switch { <1=>0,<3=>1,<6=>2,<10=>3,<16=>4,_=>5 };
    public bool CanIntroduce=>Level>=4;
    public bool CanOrderForCrew=>Level>=3&&Guest is "joint" or "shift" or "lift" or "beam" or "engineer";

    private static RecipeTaste Snapshot(RecipeTaste recipe)=>new()
    {
        Main=recipe.Main,Method=recipe.Method,Flavor=recipe.Flavor,SolidAmount=recipe.SolidAmount
    };

    // A return visit counts once. Only run after the table has a real receipt.
    // The caller already knows whether the guest is a permanent character.
    public bool Record(string id,int day,RecipeTaste taste,int score,int payment,bool helped=false,string story="")
    {
        if(day<=0||day<=Day||payment<=0||string.IsNullOrWhiteSpace(id)||
            (Guest.Length>0&&Guest!=id)||taste==null)return false;
        Guest=id;
        Day=day;
        Visits=(int)Math.Min(int.MaxValue,(long)Math.Max(0,Visits)+1);
        // A substantial paid meal counts even if it has no dominant ingredient
        // or a reliable method. Never turn this into a fabricated preference.
        if(!taste.Complete())
        {
            int simple=score<75?-1:1;
            Affinity=Math.Clamp(Math.Clamp(Affinity,0,20)+simple,0,20);
            return true;
        }
        bool recognized=Favorite?.Matches(taste)==true;
        Last=Snapshot(taste);
        if(score>BestScore&&score>=100){BestScore=score;Favorite=Snapshot(taste);}
        if(score<WorstScore&&score<85){WorstScore=score;Worst=Snapshot(taste);}
        int change=score<75?-1:score>=150||recognized?2:1;
        if(helped&&!Helped)change+=2;
        Helped|=helped;
        if(!string.IsNullOrWhiteSpace(story))Story=story;
        Affinity=Math.Clamp(Math.Clamp(Affinity,0,20)+change,0,20);
        return true;
    }

    public string Greeting=>Level switch
    {
        >=4 when CanOrderForCrew=>"我们那组还有好几个人没吃上饭。你接大单吗？",
        >=4=>"我跟几个朋友提过这家店，没准他们也来。",
        >=3 when Favorite!=null=>"还记得我喜欢的那份吗？就照上次的做。",
        >=2 when Last!=null=>"上回你做的"+Last.Flavor+"我还记得。",
        >=1=>"路过这儿，又想起你这家店了。",
        _=>""
    };
}
