namespace ProbablyStolenCooking.Core;

// A batch has one physical slot. Each thermal snapshot is replaced, never modified
// in place, so staging a failed transfer cannot cook the original food.
public sealed class DoughHeat
{
    public FoodProcessShare[]? ProcessPerUnit {get;set;}
    public bool ShouldSerializeProcessPerUnit()=>ProcessPerUnit is {Length:>0};
    public string Form {get;set;}="";
    public double Integrity {get;set;}
    public decimal PiecesPerUnit {get;set;}
    // Per-unit composition survives a cut, a merge and reheating. Null denotes
    // legacy dough without a known ratio, or dough without a meat filling.
    public decimal? MeatFraction {get;set;}
    public bool ShouldSerializeMeatFraction()=>MeatFraction.HasValue;
    // Keep exact batch units instead of rounded ratios. E.g. a quarter tomato
    // in 1.475 portions must still yield 14 × .25 = 3.5 before score rounding.
    public decimal RecipeAmount {get;set;}
    public decimal RecipeFilling {get;set;}
    public bool ShouldSerializeRecipeFilling()=>RecipeFilling>0;
    public DoughSource[]? RecipeSources {get;set;}
    public bool ShouldSerializeRecipeSources()=>RecipeSources is {Length:>0};
    private string? SourceKey=>RecipeSources==null ? null : string.Join("|",RecipeSources
        .Select(p=>p.Key+"="+p.Amount.ToString("G29",System.Globalization.CultureInfo.InvariantCulture)));
    public Dictionary<string,decimal>? RecipeTags {get;set;}
    public bool ShouldSerializeRecipeAmount()=>RecipeAmount>0;
    public bool ShouldSerializeRecipeTags()=>RecipeTags!=null;
    private string? RecipeKey=>RecipeTags==null ? null : string.Join("|",RecipeTags
        .OrderBy(p=>p.Key,StringComparer.Ordinal)
        .Select(p=>p.Key.Length+":"+p.Key+"="+p.Value.ToString("G29",System.Globalization.CultureInfo.InvariantCulture)));
    public double Thickness {get;set;}
    public double Surface {get;set;}
    public double Center {get;set;}
    public double SkinCook {get;set;}
    public double FillCook {get;set;}
    public double FillChar {get;set;}
    public double Quality {get;set;}
    public double FillingQuality {get;set;}
    public bool Filled {get;set;}
    public double SideSeconds {get;set;}
    public double Steamed {get;set;}
    public double Boiled {get;set;}
    public double Fried {get;set;}
    public double Baked {get;set;}
    public double Grilled {get;set;}
    public bool ShouldSerializeGrilled()=>Grilled>0;
    public double Seared {get;set;}
    public Dictionary<string,decimal>? Held {get;set;}
    public bool Broken=>Filled && Integrity<=20;
    public double Cook=>Filled?Math.Min(SkinCook,FillCook):SkinCook;
    internal DoughHeat Update(double outer,double dt,bool turn,bool wet,bool oil,
        Dictionary<string,decimal> pool,bool serve=false,bool cooling=false,bool steamed=false,bool residual=false,bool baked=false,bool grilled=false)
    {
        var h=(DoughHeat)MemberwiseClone();
        if(cooling) h.Center=h.Surface=outer;
        if(turn)
        {
            h.SideSeconds=0;
            if(Filled) h.Integrity=Math.Max(0,Integrity-(SkinCook<40?3:1));
        }
        if(dt>0)
        {
            h.SideSeconds+=dt;
            h.Surface=ThermalProfile.Approach(Surface,outer,.6/Thickness,dt);
            h.Center=ThermalProfile.Approach(Center,h.Surface,(Broken?.35:.12)/Thickness,dt);
            h.SkinCook=Math.Min(100,SkinCook+dt*Math.Clamp((h.Surface-60)/15,0,4));
            h.FillCook=Math.Min(100,FillCook+dt*Math.Clamp((h.Center-65)/17,0,3));
            if(Filled)h.FillChar=Math.Min(100,FillChar+dt*FoodThermalProfile.ForFood(Form).CharringPerSecond((Center+h.Center)*.5));
            if(h.Surface>=75 && !residual)
            {
                if(ProcessPerUnit is {Length:>0})
                {
                    string step=grilled?"烧烤":baked?"烘烤":steamed?"蒸制":wet?"水煮":oil?"煎制":"贴底煎";
                    if(ProcessPerUnit.Any(s=>s.Steps.LastOrDefault()!=step))
                        h.ProcessPerUnit=ProcessPerUnit.Select(s=>s.After(step)).ToArray();
                }
                if(grilled)h.Grilled+=dt;
                else if(baked)h.Baked+=dt;
                else if(steamed)h.Steamed+=dt;
                else if(wet) h.Boiled+=dt;
                else if(oil) h.Fried+=dt;
                else h.Seared+=dt;
                if(Filled && !steamed && !baked)
                {
                    double strain=wet?.025:.04+Math.Max(0,h.SideSeconds-25)*.002;
                    h.Integrity=Math.Max(0,Integrity-dt*(strain+Math.Max(0,h.Surface-135)*.004));
                }
            }
        }
        if((serve || h.Broken) && h.Held!=null)
        {
            Check.AddAmounts(pool,h.Held);
            h.Held=null;
        }
        return h;
    }
    // Condition and geometry, never quantity. Identical split pieces can reunite
    // after a JSON round trip without growing the preparation list exponentially.
    internal object Key=>(Form,PiecesPerUnit,Integrity,Thickness,Surface,Center,SkinCook,FillCook,Quality,FillingQuality,
        Filled,SideSeconds,Steamed,Boiled,Fried,Seared,FillChar,Baked,Grilled,MeatFraction,RecipeAmount,RecipeFilling,RecipeKey,SourceKey,
        string.Join("|",ProcessPerUnit?.Select(s=>s.Key+"="+s.Amount.ToString("G29",System.Globalization.CultureInfo.InvariantCulture))??Array.Empty<string>()));

    internal string Dish(bool steam)
    {
        if(Cook<1)return Form;
        double roast=Math.Max(Baked,Grilled);
        if(roast>0 && roast>=Math.Max(Math.Max(Boiled,Steamed),Math.Max(Fried,Seared)))return Pan.RoastName(Form);
        steam |= Steamed>0 && Steamed>=Math.Max(Boiled,Math.Max(Fried,Seared));
        bool water=Boiled>0 && Boiled>=Math.Max(Fried,Seared);
        return (water,Form) switch
        {
            (_, "饺子") when steam=>"蒸饺", (_, "包子") when steam=>"蒸包",
            (_, _) when steam=>"蒸"+Form,
            (true,"饺子")=>"水饺",(false,"饺子")=>"煎饺",
            (true,"面条")=>"汤面",(false,"面条")=>"炒面",
            (false,"包子")=>"生煎包",
            _=>(water?"煮":Fried>Seared?"煎":"烙")+Form
        };
    }
}

public sealed partial class DoughBatch
{
    public DrinkInput AsFood()
    {
        decimal weight=Volume/100000m;
        var tags=new Dictionary<string,decimal>(Tags);
        if(Water>0)tags.Remove("粉末");
        tags["面食"]=tags[Name]=weight;
        if(Filling>0) tags["带馅"]=weight;
        var material=Origin.Copy();
        if(material.SourceAmounts.Count==0)material.SourceAmounts=Ingredients.ToDictionary(x=>x.Key,x=>x.Value/100000m);
        material.SolidTags=new(tags);
        double toast=Toast.Length==0?0:Toast.Average(t=>(double)t);
        double localChar=Toast.Length==0?0:Toast.Average(t=>Math.Max(0,t-.65)*100);
        double startCook=toast*80;
        double startChar=Math.Min(100,PriorChar+localChar);
        return new DrinkInput {Id="cooking_dough_piece",Name=Name,Cost=Cost,Calories=(int)decimal.Floor(Calories),
            Temperature=Temperature,Tags=tags,Tastes=new(Tastes),Effects=new(Effects),Material=material,
            Amount=weight,Yield=Math.Max(1,Water),History=History.Concat(new[]{"白案",Name}).Distinct().ToArray(),
            Maturity=startCook,Charring=startChar};
    }
}

public sealed partial class Pan
{
    public IngredientPortion? AddDough(DoughBatch batch)
    {
        if(ingredientCount>=IngredientCapacity || batch.IsEmpty || batch.Flour<=0 || batch.Water+batch.Oil<=0 || batch.Count<1) return null;
        var f=batch.AsFood();
        var heat=new DoughHeat { ProcessPerUnit=f.Material.ProcessShares,Form=batch.Name,PiecesPerUnit=batch.Count/f.Amount,Integrity=batch.Integrity,Surface=batch.Temperature,Center=batch.Temperature,
            Filled=batch.Filling>0,Quality=batch.Quality,FillCook=batch.FillingMaturity,SkinCook=f.Maturity,FillChar=batch.FillingChar,
            FillingQuality=batch.FillQuality*batch.Seam/100*Math.Min(1,5d*batch.Filling/batch.Volume),
            Thickness=Math.Clamp(Math.Pow(batch.Volume/50000d/batch.Count,1d/3)*(1.4-.008*batch.Flatness),.35,4)};
        decimal meat=f.Tags.GetValueOrDefault("肉",f.Tags.GetValueOrDefault("肉类"));
        if(heat.Filled && meat>0)heat.MeatFraction=Math.Min(1m,meat/f.Amount);
        if(heat.Filled || heat.ProcessPerUnit is {Length:>0})heat.RecipeAmount=f.Amount;
        if(heat.Filled)
        {
            // AsFood already combines equal labels from wrapper and filling.
            // Whole-piece labels are implicit and need no duplicate save data.
            heat.RecipeTags=f.Tags.Where(p=>p.Value<f.Amount).ToDictionary(p=>p.Key,p=>p.Value);
            // A single recorded source is still needed if this dish later
            // becomes the filling of a different dough.
            heat.RecipeSources=batch.Sources?.Select(s=>s.With(s.Amount)).ToArray();
            if(heat.RecipeSources is {Length:>1})heat.RecipeFilling=batch.Filling/100000m;
        }
        if(heat.Filled && !heat.Broken)
        {
            heat.Held=f.Tastes.ToDictionary(k=>k.Key,k=>k.Value*.25m);
            foreach(var pair in heat.Held) f.Tastes[pair.Key]-=pair.Value;
        }
        var contents=new PortionContents(f.Tags,f.Effects,f.Cost,f.Calories,f.Material.SourceAmounts.Keys,
            processingHistory:f.History,material:f.Material);
        var item=InsertIngredient(f.Name,CutLevel.Whole,CreateState(f.Temperature,0,heat.Cook,f.Charring),
            FoodThermalProfile.ForFood(f.Name),contents,heat.Form=="面条",f.Tastes);
        item.IsPrepared=true;
        item.PreviousPreparation=new[]{new CookedIngredientState(f.Name,CutLevel.Whole,f.Temperature,heat.Cook,f.Charring,f.Amount,item.Tags,heat)};
        return item;
    }

    internal void HeatDough(IngredientPortion item,double dt=0,bool turn=false,bool serve=false,bool cooling=false,bool steamed=false,bool residual=false,bool baked=false,bool grilled=false)
    {
        CookedIngredientState[]? next=null;
        for(int i=0;i<item.PreviousPreparation.Count;i++)
        {
            var part=item.PreviousPreparation[i];
            if(part.Dough is not { } state) continue;
            var contact=GetCoverage(FindPosition(item.Slot));
            var heat=state.Update(item.Thermal.TemperatureCelsius,dt,turn,
                contact.WaterContact>=.25 && contact.WaterContact>=contact.OilContact,
                contact.OilContact>0,tastes,serve,cooling,steamed,residual,baked,grilled);
            if(turn || serve)preview=null;
            next??=item.PreviousPreparation.ToArray();
            // Keep method changes on the actual dough piece so they survive
            // reheating or splitting, not just on the temporary outer slot.
            var methods=part.Methods;
            if(item.Methods.Order.Count>0 && (methods==null || item.Methods.Order.Any(step=>!methods.Order.Contains(step))))
            {
                methods=methods?.Copy()??new CookingMethods();
                foreach(string step in item.Methods.Order)
                    if(!methods.Order.Contains(step))methods.Record(step,item.Methods.Seconds[step]);
            }
            next[i]=new CookedIngredientState(part.Name,part.Cut,heat.Surface,heat.Cook,part.Charring,part.Amount,part.IdentityTags,heat,part.Faces,methods);
        }
        if(next!=null)item.PreviousPreparation=next;
    }

    // Only a single recovered solid may be cooled. Water runs through it;
    // neither soup, seasonings, score nor the paid value of the rinse enter it.
    public bool CanRinseNoodles()=>ingredientCount==1 && LiquidMicroliters==0 && UsedSeasoningSlots==0 &&
        Ingredients[0] is {SolidAmount:>0} portion && portion.TagAmounts.ContainsKey("面条") &&
        (portion.IsPrepared ? portion.PreviousPreparation.Count==1 &&
            portion.PreviousPreparation[0].Dough is {Form:"面条",Cook:>=95} : portion.Thermal.Maturity>=95);

    public bool RinseNoodles(long waterUl,double temperature)
    {
        if(waterUl<=0 || !double.IsFinite(temperature) || !CanRinseNoodles())return false;
        var portion=Ingredients[0];
        // One solid unit is the same 100 mL equivalent as DoughBatch.AsFood.
        double volume=(double)portion.SolidAmount*100000d;
        double initial=portion.Thermal.TemperatureCelsius;
        portion.Thermal.RestAt(initial+(temperature-initial)*(waterUl/(volume+waterUl)));
        HeatDough(portion,cooling:true);
        var c=portion.Contents;
        if(!c.ProcessingHistory.Contains("过水"))
            portion.Contents=new PortionContents(c.Tags,c.Effects,c.Cost,c.Calories,c.Sources,c.WasIrradiated,
                c.ProcessingHistory.Append("过水"),c.Material);
        Changed();
        return true;
    }

    public string? DoughDishName(bool steamed=false)=>DoughDishAt(WaterMicroliters,steamed);

    private string? DoughDishAt(long water,bool steamed=false)
    {
        string Label(CookedIngredientState p,bool rinsed)
        {
            var d=p.Dough;
            string label=d?.Dish(steamed)??"汤面";
            var steps=p.Methods?.Order;
            if(d?.Form=="饺子" && label=="水饺" && steps!=null)
            {
                int sear=steps.IndexOf("贴底煎");
                if(sear>=0 && steps.IndexOf("加盖炖")>sear)return "煎饺";
            }
            if(label is not ("汤面" or "炒面"))return label;
            if(water>=Pairings.SoupThreshold)return "汤面";
            if(steps?.Contains("热油炒")==true)return "炒面";
            // Cup noodles carry some salt and chili before the player dresses them.
            if(rinsed)return OilMicroliters>0 || seasonings.Count>0 ? "拌面":"过水面";
            return OilMicroliters>0 || seasonings.Count>0 || tastes.ContainsKey("辣味") || tastes.ContainsKey("咸味")
                ?"拌面":"沥水面";
        }
        var main=Ingredients.SelectMany(i=>
        {
            bool rinsed=i.ProcessingHistory.Contains("过水");
            var parts=rinsed && !i.IsPrepared && i.TagAmounts.ContainsKey("面条") ?
                i.CurrentPreparation():i.PreviousPreparation.Where(p=>p.Dough!=null);
            return parts.Select(p=>(Name:Label(p,rinsed),p.Amount));
        }).GroupBy(p=>p.Name).OrderByDescending(g=>g.Sum(p=>p.Amount)).FirstOrDefault();
        return main!=null && main.Sum(p=>p.Amount)>=SolidAmount/4?main.Key:null;
    }

    internal void ScoreDough(List<CookingScoreMatch> matches)
    {
        if(!Ingredients.Any(i=>i.IsPrepared)) return;
        decimal skin=0,fill=0;
        bool raw=matches.Any(m=>m.Rule=="全生");
        decimal total=Math.Max(1m,SolidAmount);
        foreach(var p in Ingredients.Where(i=>i.IsPrepared).SelectMany(i=>i.CurrentPreparation()))
        {
            if(p.Dough is not {} d)continue;
            var w=p.Amount/total;
            double u=d.SkinCook/100,v=d.FillCook/100;
            double quality=Math.Clamp(d.Quality,0,100);
            double clear=Math.Clamp(1-p.Charring/100,0,1);
            skin+=w*(decimal)(DoughBatch.SkinPoints(quality)*u*clear-(raw?0:20*(1-u)));
            if(!d.Filled)continue;
            double fillingClear=Math.Min(clear,Math.Clamp(1-d.FillChar/100,0,1));
            fill+=w*(decimal)(DoughBatch.FillingPoints(quality,d.FillingQuality)*v*fillingClear*(d.Broken?0:1)-52*(1-v)-(d.Broken?10:0));
        }
        if(Math.Round(skin)!=0)matches.Add(new CookingScoreMatch("面皮火候",(int)Math.Round(skin)));
        if(Math.Round(fill)!=0)matches.Add(new CookingScoreMatch("馅心火候",(int)Math.Round(fill)));
    }
}
