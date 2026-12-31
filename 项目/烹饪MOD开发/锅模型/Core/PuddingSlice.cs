namespace ProbablyStolenCooking.Core;

// A plate carries real quarters, even after pieces from different batches
// are moved to the same tray. No external list of plated objects is needed.
public record struct PuddingCut(int Count)
{
    internal bool Valid=>Count>0;
    internal bool CanSplit=>Count>=2 && Valid;
    internal string Label=>"夜班布丁 "+Count+"/4";
    internal const string Step="分切布丁";
    internal const string Base="夜班布丁底";

    internal static bool Whole(FinishedPortion dish)=>
        dish.DessertCut==null && !dish.ProcessingHistory.Contains(Step);
    internal static bool CanCut(FinishedPortion dish)=>
        ColdRecipe.Recipe(dish)==ColdRecipe.Pudding &&
        (Whole(dish)||dish.DessertCut is {CanSplit:true});

    // Replating already-set slices does not cook or price them again. The
    // tray still owns the new layout, physical plate, contents and temperature.
    internal static FinishedPortion Replate(FinishedPortion dish,List<FinishedPortion> slices)
    {
        var state=dish.CaptureState();
        int n=slices.Sum(s=>s.DessertCut?.Count??4);
        state.Name=Base;
        state.DessertCut=new PuddingCut(n);
        state.Calories=slices.Sum(s=>s.Calories);
        state.Value=slices.Sum(s=>s.Value);
        state.Score=(int)Math.Round(slices.Sum(s=>(decimal)s.Score*(s.DessertCut?.Count??4))/n);
        state.ScoreNotes=slices.All(s=>s.ScoreNotes.SequenceEqual(slices[0].ScoreNotes))?
            slices[0].ScoreNotes.ToArray():new[]{"拼盘按各块份量计分"};
        state.DressedPudding=slices.Any(s=>s.DressedPudding);
        if(state.DressedPudding)state.ColdDressing="drizzle";
        return FinishedPortion.RestoreState(state);
    }

    internal static bool Divide(FinishedPortion dish,out FinishedPortion first,out FinishedPortion rest)
    {
        first=rest=null!;
        if(!CanCut(dish))return false;
        var batch=dish.DessertCut??new PuddingCut(4);
        decimal Part(decimal n,bool take)=>take?n/batch.Count:n-n/batch.Count;
        long Units(long n,bool take)
        {
            long piece=n/batch.Count+(n%batch.Count>0?1:0);
            return take?piece:n-piece;
        }
        FinishedPortion Cut(bool take)
        {
            var state=dish.CaptureState();
            decimal Split(decimal n)=>Part(n,take);
            var span=new PuddingCut(take?1:batch.Count-1);
            state.Name=Base;
            state.DessertCut=span;
            state.ProcessingHistory=state.ProcessingHistory.Append(Step).Distinct().ToArray();
            state.Material=state.Material!.Map(Split);
            state.Cost=Split(state.Cost);
            state.Value=Units(state.Value,take);
            state.Calories=(int)Units(state.Calories,take);
            state.Tags=state.Tags.ToDictionary(p=>p.Key,p=>Split(p.Value));
            state.Effects=state.Effects.ToDictionary(p=>p.Key,p=>Split(p.Value));
            state.Tastes=state.Tastes.ToDictionary(p=>p.Key,p=>Split(p.Value));
            state.Preparation=state.Preparation.Select(p=>new CookedIngredientState(
                p.Name,p.Cut,p.TemperatureCelsius,p.Maturity,p.Charring,Split(p.Amount),
                p.IdentityTags,p.Dough,p.Faces,p.Methods)).ToArray();
            return FinishedPortion.RestoreState(state);
        }
        first=Cut(true);rest=Cut(false);
        return ColdRecipe.Recipe(first)==ColdRecipe.Pudding && ColdRecipe.Recipe(rest)==ColdRecipe.Pudding;
    }
}
