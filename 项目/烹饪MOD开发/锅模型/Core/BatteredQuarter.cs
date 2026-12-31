namespace ProbablyStolenCooking.Core;

public sealed partial class Pan
{
    private const string DippedStep="奶冻挂糊";
    internal static bool SinglePreparedPiece(IReadOnlyList<CookedIngredientState> pieces)=>
        pieces.Count==1 && pieces[0].Dough?.Form is "面条" or "奶冻块" or "裹浆奶冻";

    internal static bool DippedQuarter(FinishedPortion serving)=>
        !serving.IsConsumed && !serving.IsDrink && serving.Preparation.Count==1 &&
        serving.Preparation[0].Dough is {Form:"裹浆奶冻",Filled:true,SkinCook:0} &&
        serving.ProcessingHistory.Contains(DippedStep) && serving.ProcessingHistory.Contains(PuddingCut.Step) &&
        serving.LooseItems.Count==0 && serving.WaterMicroliters==0 && serving.OilMicroliters==0 &&
        serving.SolidAmount>0 && serving.DessertCut==null;

    // One real set quarter and, optionally, one paid portion of wet batter.
    // The water binds to the skin. It is neither frying oil nor free soup.
    internal static FinishedPortion? PrepareQuarter(FinishedPortion slice,Pan? coating)
    {
        if(slice.IsConsumed || slice.DessertCut is not {Count:1} || slice.LooseItems.Count!=0 ||
            slice.SolidAmount<=0 || slice.WaterMicroliters+slice.OilMicroliters>0 ||
            !slice.ProcessingHistory.Contains(PuddingCut.Step))return null;
        bool wet=coating!=null;
        string label=wet?"裹浆奶冻":"奶冻块";
        double center=slice.TemperatureCelsius,outer=center;
        var contents=slice.Contents;
        var flavor=new Dictionary<string,decimal>(slice.RawTastes);
        decimal total=slice.SolidAmount;
        var sources=slice.Preparation.SelectMany(DoughSource.Read)
            .Select(p=>p.With(p.Amount,wet)).ToList();
        if(coating!=null)
        {
            if(coating.IngredientCount!=1 || coating.OilMicroliters!=0 || coating.WaterMicroliters!=50000 ||
                coating.Seasonings.Count!=0 || coating.LooseItems.Count!=0)return null;
            var flour=coating.Ingredients[0];
            var batter=coating.CurrentContents();
            batter.Material.BindLiquid(new DrinkInput{Water=coating.WaterMicroliters,Solutes=new(coating.solutes)});
            contents=CombineContents(new[]{contents,batter},new[]{DippedStep});
            Check.AddAmounts(flavor,coating.Tastes);
            outer=flour.Thermal.TemperatureCelsius;
            sources.AddRange(flour.CurrentPreparation().SelectMany(DoughSource.Read));
            total+=flour.SolidAmount;
        }
        var heritage=contents.Material.ProcessShares;
        var heat=new DoughHeat
        {
            Form=label,Integrity=100,Quality=50,FillingQuality=50,Thickness=1,
            SkinCook=wet?0:100,FillCook=100,Filled=wet,Surface=outer,Center=center,
            RecipeAmount=total,RecipeFilling=wet?slice.SolidAmount:0,PiecesPerUnit=1/total,
            RecipeSources=DoughSource.Combine(sources),ProcessPerUnit=heritage,
            RecipeTags=contents.Tags.Where(p=>p.Value<total).ToDictionary(p=>p.Key,p=>p.Value)
        };
        var state=new CookedIngredientState(label,CutLevel.Quartered,outer,heat.Cook,0,total,
            contents.Tags.Keys.ToArray(),heat);
        return new FinishedPortion(label,0,(long)decimal.Floor(contents.Cost),outer,contents,flavor,
            contents.Sources,new[]{state},0,0,false,false){PlateCelsius=slice.PlateCelsius};
    }

    internal IngredientPortion? AddQuarter(FinishedPortion block)
    {
        if(IngredientCount>=IngredientCapacity || !SinglePreparedPiece(block.Preparation) ||
            block.Preparation[0].Dough?.Form is not ("裹浆奶冻" or "奶冻块") || block.IsConsumed ||
            !block.ProcessingHistory.Contains(PuddingCut.Step) || block.LooseItems.Count!=0 ||
            block.WaterMicroliters+block.OilMicroliters!=0)return null;
        var center=block.Preparation[0].Dough!;
        var token=InsertIngredient(center.Form,CutLevel.Quartered,
            CreateState(center.Surface,0,center.Cook,0),FoodThermalProfile.ForFood(center.Form),
            block.Contents,true,block.RawTastes);
        token.IsPrepared=true;
        token.PreviousPreparation=block.Preparation;
        return token;
    }
}
