namespace ProbablyStolenCooking.Core;

public sealed partial class Pan
{
    private bool arranging;
    // The oven and grill process all items on the tray. Record that fact on
    // each constituent before it can leave the tray and meet a different dish.
    private CookingMethods? FinishMethods(CookedIngredientState piece)
    {
        string? method=process.Contains("烘烤")?"烘烤":process.Contains("烧烤")?"烧烤":null;
        if(method==null || piece.Dough!=null || piece.Methods?.Order.LastOrDefault()==method)return piece.Methods;
        var result=piece.Methods?.Copy()??new CookingMethods();
        result.Order.Add(method);
        return result;
    }

    // A staging pan is disposable. It never owns the serving being previewed
    // and never adds a heat tick or a reheat credit.
    internal bool PutOnPlate(FinishedPortion dish,string operation)
    {
        if(dish.IsConsumed||dish.IsDrink||dish.IsSeasoningOnly||dish.SolidAmount<=0||dish.LooseItems.Count!=0)
            return false;
        var piece=StagePortion(FinishedPortion.RestoreState(dish.CaptureState()),null,operation);
        if(piece!=null)arranging=true;
        return piece!=null;
    }

    internal static FinishedPortion? JoinHotPlates(FinishedPortion main,FinishedPortion side)
    {
        if(main.ColdLayout!=null||side.ColdLayout!=null||ReferenceEquals(main,side))return null;
        var staged=new Pan(PanKind.StewPot);
        if(!staged.PutOnPlate(main,"合盘")||!staged.PutOnPlate(side,"合盘"))return null;
        var joined=staged.FinishScored("热拼盘",1).Single().CaptureState();
        joined.PlateCelsius=main.PlateCelsius;
        joined.TemperatureCelsius=(double)(((decimal)main.TemperatureCelsius*main.TotalTasteWeight+
            (decimal)side.TemperatureCelsius*side.TotalTasteWeight)/(main.TotalTasteWeight+side.TotalTasteWeight));
        joined.ColdDressing=main.ColdDressing??side.ColdDressing;
        return FinishedPortion.RestoreState(joined);
    }

    private static CookingScoreDetails ScoreOnPlate(FinishedPortion plate)
    {
        var staged=new Pan(PanKind.StewPot);
        if(!staged.PutOnPlate(plate,"装盘"))throw new ArgumentException("无法核对原盘配量");
        return CookingScore.Evaluate(staged);
    }

    // Compare like-for-like materialized servings, rather than comparing a
    // fresh seasoning slot on the first pour with an embedded one on the next.
    // This makes the differential telescope even across save / reload.
    internal FinishedPortion DressPlate(FinishedPortion basis,string dressing)
    {
        var meal=FinishScored(basis.Name,1,recordPlating:false).Single();
        var state=meal.CaptureState();
        var before=ScoreOnPlate(basis);
        var after=ScoreOnPlate(meal);
        int change=after.Score-before.Score;
        state.Score=checked(basis.Score+change);
        var deltas=before.Matches.Select(m=>(m.Rule,Points:-m.Points))
            .Concat(after.Matches.Select(m=>(m.Rule,m.Points))).GroupBy(x=>x.Rule)
            .Select(g=>(Rule:g.Key,Points:g.Sum(x=>x.Points))).Where(x=>x.Points!=0);
        state.ScoreNotes=basis.ScoreNotes.Concat(deltas.Select(x=>$"调味·{x.Rule}({x.Points:+0;-0})")).ToArray();
        state.Material!.Division=null;
        state.Value=checked((long)decimal.Round(meal.Contents.PricedCost*CookingScore.Reward(state.Score).Multiplier,
            0,MidpointRounding.AwayFromZero));
        state.TemperatureCelsius=basis.TemperatureCelsius;
        state.PlateCelsius=basis.PlateCelsius;
        state.ColdArtwork=basis.ColdArtwork?.ToArray();
        state.ColdLayout=basis.ColdLayout?.ToArray();
        state.DessertCut=basis.DessertCut;
        state.ColdDressing=dressing;
        state.FromSkewer=basis.FromSkewer;
        return FinishedPortion.RestoreState(state);
    }

    internal static bool CanShapeFruit(FinishedPortion meal,int cell)
    {
        if(cell is <0 or >=6 || meal.IsConsumed || meal.IsEmpty || meal.ProcessingHistory.Contains("拌匀") ||
           meal.ColdLayout is not {Length:6} layout || meal.ColdArtwork is not {Length:6} art)return false;
        // A fruit tag alone also describes flavourings, jams and berries. Only
        // a whole, identifiable apple or pear on this particular cell has a skin.
        string? id=(layout[cell],art[cell]) switch
        {
            ("水培苹果","fY0" or "bY0")=>"cooking_hydro_apple",
            ("温室酸梨","fY0" or "bY0")=>"cooking_sour_pear",
            ("Earth™苹果","fR0" or "bR0")=>"cooking_earth_apple",
            _=>null
        };
        return id!=null&&meal.Contents.Material.IngredientAmountsById.GetValueOrDefault(id)>=1;
    }

    internal static FinishedPortion? ShapeFruit(FinishedPortion meal,int cell)
    {
        if(!CanShapeFruit(meal,cell))return null;
        var state=meal.CaptureState();
        var code=state.ColdArtwork![cell];
        state.ColdArtwork[cell]=(code[0]=='b'?"f":"b")+code.Substring(1);
        return FinishedPortion.RestoreState(state);
    }

    internal static FinishedPortion? MoveColdCell(FinishedPortion meal,int from,int to)
    {
        if(from is <0 or >=6||to is <0 or >=6||from==to||meal.IsConsumed||meal.IsEmpty||meal.ProcessingHistory.Contains("拌匀")||
            meal.ColdLayout is not {Length:6} layout||string.IsNullOrEmpty(layout[from])||
            meal.ColdArtwork is not {Length:6})return null;
        var state=meal.CaptureState();
        if(state.ColdArtwork is not { } art||state.ColdLayout is not { } cells)return null;
        (cells[from],cells[to])=(cells[to],cells[from]);
        (art[from],art[to])=(art[to],art[from]);
        return FinishedPortion.RestoreState(state);
    }
}
