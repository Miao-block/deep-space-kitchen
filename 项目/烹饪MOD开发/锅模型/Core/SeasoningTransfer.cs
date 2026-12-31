namespace ProbablyStolenCooking.Core;

public sealed partial class Pan
{
    public bool CanTransferIngredient(IngredientSlot slot)
    {
        int index=FindPosition(slot);
        if(IsCovered || index<0 || positions[index] is not { } food)return false;
        // A fresh strip is modeled by DoughHeat, unlike a dried noodle. A
        // reheated plate never receives the transfer flag, even with one strip.
        return food.IsPrepared
            ?food.IsTransferable && SinglePreparedPiece(food.PreviousPreparation)
            :food.IsTransferable || food.TagAmounts.ContainsKey("面条");
    }

    public bool TryPreviewLiquid(long requestedMicroliters,LiquidTool tool,out LiquidPortion? portion)
    {
        portion=null;
        if(requestedMicroliters<=0 || IsCovered || LiquidMicroliters==0)return false;
        var copy=RestoreState(Kind,CaptureState());
        return copy.TryTakeLiquid(Math.Min(requestedMicroliters,LiquidMicroliters),tool,out portion);
    }

    private int NextSeasoningSlot() => Enumerable.Range(1,SeasoningCapacity)
        .First(slot=>seasonings.All(s=>s.Slot!=slot));

    // The native slot holds the first opened dose. Later doses of that same
    // pack type increase its material, not the number of inventory children.
    internal SeasoningPortion? Measured(string name) =>
        seasonings.FirstOrDefault(s=>s.Name==name && s.Distribution!=null);

    public SeasoningPortion? AddSeasoningDose(string name,string id,decimal units,IEnumerable<string>? tags,
        IReadOnlyDictionary<string,decimal> flavor,decimal cost)
    {
        if(IsCovered || units<=0 || string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))return null;
        var entry=Measured(name);
        if(entry==null && UsedSeasoningSlots>=SeasoningCapacity)return null;
        var contents=Dose(name,id,units,tags,flavor,cost);
        if(entry==null)
        {
            entry=new SeasoningPortion(NextSeasoningSlot(),name,CreateState(null,0),false,contents)
                {Distribution=new decimal[IngredientCapacity+1]};
            seasonings.Add(entry);
        }
        else entry.Contents=CombineContents(new[]{entry.Contents,contents});
        entry.Distribution![0]++;
        Check.AddAmounts(tastes,flavor);
        solidTasteOnly=false;
        Changed();
        return entry;
    }

    private static PortionContents Dose(string name,string id,decimal units,IEnumerable<string>? tags,
        IReadOnlyDictionary<string,decimal> flavor,decimal cost)
    {
        var material=new MaterialState { SourceAmounts=new(){[name]=1},AppliedTaste=new(flavor) };
        if(id is "cooking_test_salt" or "cooking_potassium_salt")material.AddedSaltUnits=units;
        return new PortionContents(tags?.Distinct().ToDictionary(k=>k,_=>1m),cost:cost,sources:new[]{name},material:material);
    }

    // Called only after the board has accepted an actual cuttable item.
    // Keep the permission with that one item when it goes back into a pan.
    internal bool EnableBoardTransfer(IngredientSlot slot)
    {
        if(ingredientCount!=1 || IsCovered || LiquidMicroliters!=0 || seasonings.Count!=0)return false;
        var part=Ingredients[0];
        if(part.Slot!=slot || part.IsPrepared || part.IsLiquidCarrier || part.SolidAmount<=0 ||
            part.TagAmounts.ContainsKey("高汤") || part.Name=="汤底")return false;
        part.IsTransferable=true;
        return true;
    }

    public bool CanSeasonIngredient(IngredientSlot slot)
    {
        int i=FindPosition(slot);
        return CanTransferIngredient(slot) && positions[i] is {IsPrepared:false,SolidAmount:>0};
    }

    internal bool TrySeasonIngredient(IngredientSlot slot,string name,string id,decimal units,
        IEnumerable<string>? tags,IReadOnlyDictionary<string,decimal> flavor,decimal cost)
    {
        if(!CanSeasonIngredient(slot))return false;
        var ingredient=positions[FindPosition(slot)]!;
        ingredient.Contents=CombineContents(new[]{ingredient.Contents,Dose(name,id,units,tags,flavor,cost)},
            new[]{"表面调味"});
        Check.AddAmounts(tastes,flavor);
        Changed();
        return true;
    }

    // Index zero is uncontacted seasoning. The six other entries tie real
    // shares to occupied slots. Repeated stirring or loading cannot allocate
    // those shares again. Liquid retains the part not assigned to a solid.
    private void Coat(bool turned,IngredientSlot? only=null)
    {
        if(ingredientCount==0 || seasonings.Count==0)return;
        Span<decimal> weights=stackalloc decimal[IngredientCapacity];
        foreach(var entry in seasonings)
        {
            if(entry.Distribution is not { } shares || shares[0]<=0)continue;
            if(!turned && entry.Thermal.PeakTemperatureCelsius<45)continue;
            decimal total=(decimal)LiquidMicroliters/TasteWeightUnitMicroliters;
            weights.Clear();
            for(int i=0;i<PositionCount;i++)
            {
                if(positions[i] is not {SolidAmount:>0} food)continue;
                var coverage=GetCoverage(i);
                double contact=turned ? 1 : Math.Max(i==0?1:i==1?.5:0,
                    Math.Min(1,coverage.WaterContact+coverage.OilContact));
                decimal weight=food.SolidAmount*(decimal)contact;
                weights[(int)food.Slot]=weight;
                total+=weight;
            }
            if(total<=0)continue;
            decimal remaining=shares[0];
            // A previous row turn may have coated just one piece. Allocate
            // only the unpaid share; repeated turns never season it twice.
            if(entry.Attached>0)
            {
                decimal available=remaining+entry.Attached, pending=0;
                for(int i=0;i<weights.Length;i++)
                {
                    weights[i]=Math.Max(0,available*weights[i]-shares[i+1]*total);
                    pending+=weights[i];
                }
                total=pending+available*LiquidMicroliters/TasteWeightUnitMicroliters;
            }
            if(only.HasValue)
            {
                int i=(int)only.Value;
                if(weights[i]<=0)continue;
                var amount=total==weights[i]?remaining:remaining*weights[i]/total;
                shares[i+1]+=amount;
                shares[0]-=amount;
                continue;
            }
            for(int i=0;i<weights.Length;i++)
            {
                if(weights[i]<=0)continue;
                decimal amount=total==weights[i]?remaining:remaining*weights[i]/total;
                shares[i+1]+=amount;
                remaining-=amount;
                total-=weights[i];
            }
            shares[0]=0;
        }
    }

    private decimal FreeDose(SeasoningPortion entry,long water,long oil)
    {
        decimal free=entry.Doses-entry.Attached;
        bool inOil=WaterMicroliters==0 || OilMicroliters>0 && entry.Contents.Material.Infusion!=null;
        long volume=inOil?OilMicroliters:WaterMicroliters;
        long moved=inOil?oil:water;
        return free<=0 || volume==0 || moved==0 ? 0 : moved==volume?free:free*moved/volume;
    }

    private static PortionContents DoseContents(SeasoningPortion entry,decimal amount)=>
        amount>=entry.Doses?entry.Contents:ScaleContents(entry.Contents,amount/entry.Doses);

    // Capture the same unbound amount a full pour would release. Do not
    // mutate the live pot during a preview, or add this subset to its total.
    private PortionContents LiquidForServing()
    {
        var result=broth;
        foreach(var entry in seasonings)
        {
            if(entry.Distribution==null)continue;
            decimal amount=FreeDose(entry,WaterMicroliters,OilMicroliters);
            if(amount>0)result=CombineContents(new[]{result,DoseContents(entry,amount)});
        }
        return result;
    }

    // The material and its flavor stay together. The source keeps all
    // rounding remainders; the final withdrawal consumes its actual balance.
    private PortionContents MoveDoses(PortionContents destination,IngredientSlot? slot,long water=0,long oil=0,decimal solidFraction=1)
    {
        foreach(var entry in seasonings.ToArray())
        {
            if(entry.Distribution is not { } shares)continue;
            decimal left=entry.Doses;
            decimal amount;
            if(slot.HasValue)
            {
                int i=1+(int)slot.Value;
                amount=shares[i]*solidFraction;
                shares[i]-=amount;
            }
            else
            {
                amount=FreeDose(entry,water,oil);
                if(amount<=0)continue;
                shares[0]=Math.Max(0,shares[0]-amount);
            }
            if(amount<=0 || left<=0)continue;
            var source=entry.Contents;
            var contents=DoseContents(entry,amount);
            if(amount>=left)seasonings.Remove(entry);
            else entry.Contents=SubtractContents(source,contents);
            destination=CombineContents(new[]{destination,contents});
        }
        return destination;
    }

    private void DebitFlavor(Dictionary<string,decimal> moved,MaterialState material)
    {
        if(material.AppliedTaste==null)return;
        foreach(var pair in material.AppliedTaste)
        {
            decimal amount=Math.Min(pair.Value,tastes.GetValueOrDefault(pair.Key));
            if(amount<=0)continue;
            moved[pair.Key]=moved.GetValueOrDefault(pair.Key)+amount;
            tastes[pair.Key]-=amount;
            if(tastes[pair.Key]==0)tastes.Remove(pair.Key);
        }
    }

    private decimal TrackedFlavor(string key)
    {
        decimal Read(PortionContents input)=>input.Material.AppliedTaste?.GetValueOrDefault(key)??0;
        decimal amount=Read(broth);
        foreach(var p in Ingredients)amount+=Read(p.Contents);
        foreach(var s in seasonings)amount+=Read(s.Contents);
        return amount;
    }
}
