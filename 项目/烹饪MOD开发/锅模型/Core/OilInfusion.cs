namespace ProbablyStolenCooking.Core;

// A subset of the existing material account, never a second portion.
// When oil is poured first it carries its own aromatics, even above soup.
public sealed class OilInfusion
{
    public Dictionary<string,decimal> Flavors {get;set;}=new();
    public Dictionary<string,decimal> Sources {get;set;}=new();
    public Dictionary<string,decimal> Ingredients {get;set;}=new();

    internal OilInfusion Map(Func<decimal,decimal> scale)=>new()
    {
        Flavors=Flavors.ToDictionary(x=>x.Key,x=>scale(x.Value)),
        Sources=Sources.ToDictionary(x=>x.Key,x=>scale(x.Value)),
        Ingredients=Ingredients.ToDictionary(x=>x.Key,x=>scale(x.Value))
    };

    internal void Add(OilInfusion other)
    {
        Check.AddAmounts(Flavors,other.Flavors);
        Check.AddAmounts(Sources,other.Sources);
        Check.AddAmounts(Ingredients,other.Ingredients);
    }

    internal void Debit(OilInfusion moved)
    {
        Adjust(Flavors,moved.Flavors,null);
        Adjust(Sources,moved.Sources,null);
        Adjust(Ingredients,moved.Ingredients,null);
    }

    private static void Adjust(Dictionary<string,decimal> account,Dictionary<string,decimal>? prior,
        Dictionary<string,decimal>? target)
    {
        if(prior!=null)foreach(var p in prior)
        {
            decimal left=account.GetValueOrDefault(p.Key)-p.Value;
            if(left>0)account[p.Key]=left;
            else account.Remove(p.Key);
        }
        if(target!=null)Check.AddAmounts(account,target);
    }

    internal static void Split(MaterialState from,MaterialState portion,long oil,long takeOil)
    {
        if(oil<=0 || from.Infusion==null)return;
        var prior=portion.Infusion;
        var target=takeOil==0?null:from.Infusion.Map(n=>takeOil==oil?n:n*takeOil/oil);
        Adjust(portion.SourceAmounts,prior?.Sources,target?.Sources);
        Adjust(portion.IngredientAmountsById,prior?.Ingredients,target?.Ingredients);
        Adjust(portion.AppliedTaste??=new(),prior?.Flavors,target?.Flavors);
        portion.Infusion=target;
    }
}

public sealed partial class Pan
{
    // Advance an actual pending dose once, on oil contact. No bonus is
    // awarded for another stir, another transfer or another frame of heat.
    private void BloomChili(bool poured)
    {
        if(OilMicroliters<=0 || OilTemperatureCelsius<120 || WaterMicroliters>OilMicroliters ||
            Measured("辣谷粉") is not {Distribution:{ } shares} spice || shares[0]<=0)return;
        decimal amount=shares[0];
        shares[0]=0;
        string flavor=!poured?"焙椒香":ingredientCount>0?"泼辣香":"炝椒香";
        string step=!poured?"油煸辣谷粉":ingredientCount>0?"热油泼辣":"热油炝椒";
        var mat=spice.Contents.Material.Copy();
        var aroma=new OilInfusion { Sources={{spice.Name,amount}},
            Flavors={{"辣味",amount},{flavor,amount*(!poured?.30m:.20m)}} };
        (mat.Infusion??=new OilInfusion()).Add(aroma);
        decimal stronger=aroma.Flavors[flavor];
        (mat.AppliedTaste??=new())[flavor]=mat.AppliedTaste.GetValueOrDefault(flavor)+stronger;
        tastes[flavor]=tastes.GetValueOrDefault(flavor)+stronger;
        mat.OilCost=Math.Min(spice.Contents.Cost,mat.OilCost+spice.Contents.Cost*(amount/spice.Doses));
        spice.Contents=spice.Contents.WithMaterial(mat,step);
        Changed();
    }

    // The ladle may deliberately pick up chopped onion at the surface.
    // A normal pour or soup ladle still handles liquid only.
    public bool CanTakeWithSplash(IngredientSlot slot) =>
        OilMicroliters>0 && CanTransferIngredient(slot) &&
        positions[FindPosition(slot)] is {Name:"管葱",IsPrepared:false,CharcoalReady:false,
            Cut:>=CutLevel.RoughChopped,Frame:null,PreviousPreparation.Count:0} part &&
        part.TagAmounts.GetValueOrDefault("葱") is >0 and <=1;

    public bool TryPreviewSplash(IngredientSlot slot,long requestedMicroliters,out LiquidPortion? liquid,out Pan? part)
    {
        liquid=null;
        part=null;
        return requestedMicroliters>0 && CanTakeWithSplash(slot) &&
            RestoreState(Kind,CaptureState()).TryTakeWithSplash(slot,requestedMicroliters,out liquid,out part);
    }

    public bool TryTakeWithSplash(IngredientSlot slot,long requestedMicroliters,out LiquidPortion? liquid,out Pan? part)
    {
        liquid=null;
        part=null;
        if(requestedMicroliters<=0 || !CanTakeWithSplash(slot))return false;
        var food=positions[FindPosition(slot)]!;
        long amount=Math.Min(requestedMicroliters,OilMicroliters);
        decimal fraction=(decimal)amount/OilMicroliters;
        decimal solid=food.SolidAmount*fraction;
        if(solid<=0 || amount<OilMicroliters && solid>=food.SolidAmount)return false;
        part=new Pan(Kind);
        liquid=Withdraw(0,amount);
        if(fraction==1)return TryTransferIngredient(slot,part);

        var carried=TakeTasteShare(solid/TotalTasteWeight);
        var removed=ScaleContents(food.Contents,fraction);
        food.Contents=SubtractContents(food.Contents,removed);
        removed=MoveDoses(removed,slot,solidFraction:fraction);
        DebitFlavor(carried,removed.Material);
        var heat=new ThermalState(food.Thermal.TemperatureCelsius,food.Thermal.Maturity,food.Thermal.Charring);
        heat.ObserveHeat(food.Thermal.PeakTemperatureCelsius);
        var piece=part.InsertIngredient(food.Name,food.Cut,heat,food.FoodThermal,removed,true,carried);
        piece.Methods=food.Methods.Copy();
        piece.ReleasableWaterMicroliters=(long)(food.ReleasableWaterMicroliters*fraction);
        piece.ReleasedWaterMicroliters=(long)(food.ReleasedWaterMicroliters*fraction);
        piece.ReleasableFatMicroliters=(long)(food.ReleasableFatMicroliters*fraction);
        piece.ReleasedFatMicroliters=(long)(food.ReleasedFatMicroliters*fraction);
        piece.ReleasedCalories=(int)(food.ReleasedCalories*fraction);
        food.ReleasableWaterMicroliters-=piece.ReleasableWaterMicroliters;
        food.ReleasedWaterMicroliters-=piece.ReleasedWaterMicroliters;
        food.ReleasableFatMicroliters-=piece.ReleasableFatMicroliters;
        food.ReleasedFatMicroliters-=piece.ReleasedFatMicroliters;
        food.ReleasedCalories-=piece.ReleasedCalories;
        part.process.UnionWith(process.Where(step=>step is not ("沸干" or "过夜烧干")));
        part.residues.UnionWith(residues);
        return true;
    }

    private void InfuseOnion(IngredientPortion food,int position)
    {
        if(food.IsPrepared || food.Name!="管葱" || OilMicroliters<=0 || OilTemperatureCelsius<120 ||
            food.Thermal.Maturity<75 || GetCoverage(position).OilContact<=0)return;
        bool burnt=food.Thermal.Charring>=50;
        string step=burnt?"葱油过焦":"煸香管葱";
        if(food.ProcessingHistory.Contains(step) || (!burnt && food.ProcessingHistory.Contains("葱油过焦")))return;
        var source=food.Contents;
        // A 40 mL batch extracts at most a twentieth of the remaining onion.
        // Record the withdrawal on the solid before the next heat tick.
        decimal fraction=Math.Min(.05m,OilMicroliters/800000m);
        decimal mass=source.Material.SourceAmounts.GetValueOrDefault(food.Name)*fraction;
        if(mass<=0)return;
        var aroma=new OilInfusion { Sources={{food.Name,mass}} };
        const string id="cooking_tube_onion";
        if(source.Material.IngredientAmountsById.TryGetValue(id,out decimal units))
            aroma.Ingredients[id]=units*fraction;
        if(burnt)aroma.Flavors["苦味"]=mass*5;
        else
        {
            aroma.Flavors["油香"]=mass*3;
            aroma.Flavors["葱香"]=mass*4;
        }
        decimal price=source.Cost*fraction;
        var material=new MaterialState{ SourceAmounts=new(aroma.Sources),IngredientAmountsById=new(aroma.Ingredients),
            OilCost=price,AppliedTaste=new(aroma.Flavors),Infusion=aroma };
        var extract=new PortionContents(cost:price,sources:new[]{food.Name},wasIrradiated:source.WasIrradiated,
            processingHistory:new[]{step},material:material);
        // Charge the cost only once. The oil carries the extract; the onion
        // did not previously contain free oil or the newly generated flavor.
        var debit=material.Copy();
        debit.OilCost=0;
        debit.AppliedTaste=null;
        debit.Infusion=null;
        var left=SubtractContents(source,extract.WithMaterial(debit,step));
        food.Contents=left.WithMaterial(left.Material,step);
        broth=CombineContents(new[]{broth,extract});
        Check.AddAmounts(tastes,aroma.Flavors);
        Changed();
    }
}
