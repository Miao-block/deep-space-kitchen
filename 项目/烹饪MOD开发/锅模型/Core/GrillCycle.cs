namespace ProbablyStolenCooking.Core;

// Each rack position has independent heat history. Faces remain attached to the
// food, so repeated flips cannot clear a burn. All units on one spit turn together.
public sealed class GrillFace
{
    public double Temperature {get;set;}=20;
    public double Cook {get;set;}
    public double Char {get;set;}
    public double Wet {get;set;}
    public bool Glazed {get;set;}
    internal void Heat(double target, double response, FoodThermalProfile profile)
    {
        var surface=new ThermalState(Temperature,Cook,Char);
        // A wet glaze evaporates only on the side touched by the brush.
        if(Wet>0 && target>100)
        {
            double evaporation=Math.Min(Wet,(target-100)/85);
            target-=evaporation*65;
            Wet-=evaporation;
        }
        surface.Advance(target,response,1,profile);
        Temperature=surface.TemperatureCelsius; Cook=surface.Maturity; Char=surface.Charring;
    }
}
public sealed class GrillPiece
{
    public GrillFace A {get;set;}=new();
    public GrillFace B {get;set;}=new();
    // Ignore object identity when matching reloaded portions. Keep distinct glazes,
    // temperatures and cook states separate, even when two sides look alike.
    internal object MergeKey => (A.Temperature,A.Cook,A.Char,A.Wet,A.Glazed,
                                 B.Temperature,B.Cook,B.Char,B.Wet,B.Glazed);
    // Snapshot with A facing up. Never heat the saved serving in place.
    internal GrillPiece Snapshot(bool flipped)
    {
        GrillFace Copy(GrillFace f)=>new(){Temperature=f.Temperature,Cook=f.Cook,Char=f.Char,Wet=f.Wet,Glazed=f.Glazed};
        return new GrillPiece{A=Copy(flipped?B:A),B=Copy(flipped?A:B)};
    }
    internal static GrillPiece Resume(IngredientPortion item,bool flipped)
    {
        var heat=item.Thermal;
        var parts=item.PreviousPreparation;
        var prior=parts.FirstOrDefault()?.Faces;
        if(prior==null || parts.Any(x=>x.Faces==null)) {
            var fresh=new GrillPiece();
            foreach(var f in new[]{fresh.A,fresh.B})
            {f.Temperature=heat.TemperatureCelsius;f.Cook=heat.Maturity;f.Char=heat.Charring;}
            return fresh;
        }
        // A plated skewer returns as one unit. Retain the least done and most burnt on each face.
        var result=prior.Snapshot(false);
        foreach(var side in new[]{true,false})
        {
            var f=side?result.A:result.B;
            f.Cook=parts.Min(p=>side?p.Faces!.A.Cook:p.Faces!.B.Cook);
            f.Char=parts.Max(p=>side?p.Faces!.A.Char:p.Faces!.B.Char);
            f.Wet=parts.Average(p=>side?p.Faces!.A.Wet:p.Faces!.B.Wet);
            f.Glazed=parts.Any(p=>side?p.Faces!.A.Glazed:p.Faces!.B.Glazed);
            // Preserve the gradient on immediate re-entry, but never reheat a cooled serving.
            double mean=parts.Average(p=>(p.Faces!.A.Temperature+p.Faces.B.Temperature)/2);
            f.Temperature=Math.Abs(mean-heat.TemperatureCelsius)<.001
                ? parts.Average(p=>side?p.Faces!.A.Temperature:p.Faces!.B.Temperature)
                : heat.TemperatureCelsius;
        }
        double more=Math.Max(0,2*heat.Maturity-result.A.Cook-result.B.Cook);
        double charGain=Math.Max(0,heat.Charring-Math.Max(result.A.Char,result.B.Char));
        var high=result.A.Cook>result.B.Cook?result.A:result.B;
        var low=high==result.A?result.B:result.A;
        double share=Math.Min(more/2,100-high.Cook);
        high.Cook+=share;
        low.Cook=Math.Min(100,low.Cook+more-share);
        foreach(var f in new[]{result.A,result.B})
        {
            f.Char=Math.Min(100,f.Char+charGain);
        }
        return result.Snapshot(flipped);
    }
}
// One visible side, numbered from the tip towards the handle. The pieces
// retain their order on a turn. Each extreme belongs to its own piece.
public readonly struct GrillOverview
{
    public readonly int Count,Least,Darkest;
    public readonly double Cook,Char;
    public readonly bool Glazed,Wet;

    internal GrillOverview(GrillPlace place,bool down)
    {
        this=default;
        Count=place.Surfaces.Count;
        for(int n=0;n<Count;n++)
        {
            var face=place.Face(place.Surfaces[n],down);
            if(n==0 || face.Cook<Cook){Cook=face.Cook;Least=n+1;}
            if(n==0 || face.Char>Char){Char=face.Char;Darkest=n+1;}
            Wet|=face.Wet>0;
            Glazed|=face.Glazed || face.Wet>0;
        }
    }
}
public sealed class GrillPlace
{
    public bool Skewer {get;set;}
    public bool Flipped {get;set;}
    public bool Turned {get;set;}
    public bool Brushed {get;set;}
    public int Seconds {get;set;}
    public int ContactA {get;set;}
    public int ContactB {get;set;}
    public bool HasGlaze(bool down)=>Surfaces.Any(p=>Face(p,down).Glazed||Face(p,down).Wet>0);
    public int Day {get;set;}=-1;
    public PanState? Food {get;set;}
    public List<GrillPiece> Surfaces {get;set;}=new();
    public GrillFace Face(GrillPiece p,bool down)=>down!=Flipped?p.B:p.A;
    public GrillOverview Overview(bool down)=>new(this,down);
    public (double Cook,double Char,double Wet,bool Glazed) ReadFace(int piece,bool down)
    {
        var face=Face(Surfaces[piece],down);
        return (face.Cook,face.Char,face.Wet,face.Glazed);
    }
    public double Cook(bool down)=>Surfaces.Count==0?0:Surfaces.Average(p=>Face(p,down).Cook);
    public double Char(bool down)=>Surfaces.Count==0?0:Surfaces.Max(p=>Face(p,down).Char);
    public bool Empty=>Food==null&&!Skewer;
    public bool CanLoad=>Seconds==0 && !Brushed && Surfaces.Count<(Skewer?4:1);
    public Pan Read()=>Food==null?new Pan(PanKind.StewPot):Pan.RestoreState(PanKind.StewPot,Food);
    public bool Insert(Pan staged,int day)
    {
        if(!CanLoad || staged.IngredientCount!=Surfaces.Count+1 || !staged.CanDryHeat || !staged.CanFinish)return false;
        Food=staged.CaptureState();
        Surfaces.Insert(0,GrillPiece.Resume(staged.Ingredients[0],Flipped));
        Day=Day<0?day:Math.Min(day,Day);
        return true;
    }
    public void Glaze()
    {
        Brushed=true;
        if(Food!=null){var pan=Read();pan.GrillAction(false);Food=pan.CaptureState();}
        foreach(var piece in Surfaces)
        {
            var face=Face(piece,false);
            face.Glazed=true;
            face.Wet=Math.Min(15,face.Wet+9d/Surfaces.Count);
        }
    }
    public bool Flip()
    {
        if(Food==null)return false;
        Flipped=!Flipped;
        if(Seconds>0)Turned=true;
        var pan=Read();pan.GrillAction(true);Food=pan.CaptureState();
        return true;
    }
    internal void Tick(double grill)
    {
        if(Food==null)return;
        var pan=Read();
        if(pan.IngredientCount!=Surfaces.Count)throw new InvalidOperationException("烤位记录不一致");
        if(grill>45)Seconds++;
        // Only count actual hot contact on each side of this batch.
        if(grill>=100)
        {
            if(Flipped)ContactA++;
            else ContactB++;
        }
        pan.GrillSecond(this,grill);
        Food=pan.CaptureState();
    }
    public FinishedPortion? Plate()
    {
        if(Food==null)return null;
        var pan=Read();
        for(int i=0;i<Surfaces.Count;i++)pan.Ingredients[i].PlatedFaces=Surfaces[i].Snapshot(Flipped);
        var names=pan.Ingredients.Select(x=>x.Name).Distinct().ToArray();
        var name=names.Length>1?"什锦":names[0];
        if(Seconds>0)name=Pan.RoastName(name);
        if(Skewer&&!name.EndsWith("串",StringComparison.Ordinal))name+="串";
        var portion=pan.FinishScored(name,1).Single().ForServing(false);
        portion.FromSkewer=Skewer;
        return portion;
    }
}
public sealed class GrillSauce
{
    public string Id {get;set;}="";
    public decimal Cost {get;set;}
}
public sealed class GrillCycle
{
    public GrillPlace[] Places {get;set;}={new(),new(),new()};
    public List<GrillSauce> Sauce {get;set;}=new();
    public int Heat {get;set;}
    public double Temperature {get;set;}=20;
    public bool Interrupted {get;set;}
    public bool Move(int from,int to)
    {
        if(from is <0 or >=3 || to is <0 or >=3 || from==to ||
           Places[from].Empty || !Places[to].Empty)return false;
        (Places[from],Places[to])=(Places[to],Places[from]);
        return true;
    }
    public void Tick(Func<int,bool> pay,bool night=false)
    {
        if(night){Heat=0;Temperature=20;}
        if(Heat>0&&!pay(Heat)){Interrupted=true;Heat=0;}
        Temperature=ThermalProfile.Approach(Temperature,Heat switch{1=>130,2=>172,3=>225,_=>20},Heat>0?.19:.16,1);
        if(Temperature<20.05)Temperature=20;
        foreach(var p in Places)
        {
            if(night)foreach(var f in p.Surfaces)f.A.Temperature=f.B.Temperature=20;
            p.Tick(Temperature);
        }
    }
}
public sealed partial class Pan
{
    // Reheating a plated dish can change its cooking history again. Its name
    // needs only one roast prefix, irrespective of which appliance heated it.
    internal static string RoastName(string name)=>name.StartsWith("烤",StringComparison.Ordinal)?name:"烤"+name;

    // Containers of liquid are excluded. A plated solid keeps its own sauce.
    internal bool CanDryHeat => LiquidMicroliters==0 || Ingredients.Any(x=>x.IsPrepared&&!x.IsLiquidCarrier&&x.SolidAmount>0);
    internal void GrillAction(bool flip)
    {
        Changed();
        process.Add(flip?"翻面":"刷酱");
        if(flip)foreach(var part in Ingredients)HeatDough(part,turn:true);
    }
    internal void GrillSecond(GrillPlace place,double grill)
    {
        Changed();
        if(place.Seconds>0)process.Add("烧烤");
        if(place.Skewer)process.Add("串烤");
        if(place.Turned)process.Add("翻面");
        if(place.Brushed)process.Add("刷酱");
        BodyTemperatureCelsius=grill;
        var foods=Ingredients;
        for(int i=0;i<foods.Count;i++)
        {
            var food=foods[i];var piece=place.Surfaces[i];
            var top=place.Face(piece,false);var contact=place.Face(piece,true);
            double warmAir=20+(grill-20)*.30;
            top.Heat(warmAir+.23*(contact.Temperature-warmAir),.105,food.FoodThermal);
            contact.Heat(grill,.16,food.FoodThermal);
            double beforeCook=food.Thermal.Maturity,beforeChar=food.Thermal.Charring;
            food.Thermal.FromGrill(top,contact);
            if(food.IsPrepared)
            {
                food.ReheatMaturity=Math.Min(100,food.ReheatMaturity+Math.Max(0,food.Thermal.Maturity-beforeCook));
                food.ReheatCharring=Math.Min(100,food.ReheatCharring+Math.Max(0,food.Thermal.Charring-beforeChar));
                HeatDough(food,1,grilled:true);
            }
        }
        foreach(var s in Seasonings)s.Thermal.Advance(grill,.10,1,null);
        if(place.Turned && place.ContactA>=5 && place.ContactB>=5 && place.Surfaces.All(p=>Math.Min(p.A.Cook,p.B.Cook)>=95 &&
            Math.Max(p.A.Char,p.B.Char) is >=3 and <25))process.Add("双面微焦");
        else process.Remove("双面微焦");
    }
}
