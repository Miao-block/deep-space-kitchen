using System.Collections.ObjectModel;

namespace ProbablyStolenCooking.Core;

public enum PanKind { FryingPan, Wok, StewPot, BoilingPot }
public enum HeatLevel { Off, Low, Medium, High }

public sealed partial class Pan
{
    public const int IngredientCapacity = 6;
    public const int SeasoningCapacity = 8;
    public const long TasteWeightUnitMicroliters = 400000;

    private readonly IngredientPortion?[] positions = new IngredientPortion?[IngredientCapacity];
    private readonly List<SeasoningPortion> seasonings = new(SeasoningCapacity);
    private readonly Dictionary<string, decimal> tastes = new();
    private readonly HashSet<string> process = new();
    private readonly ThermalProfile thermal;
    private readonly NightProfile night;
    private readonly IReadOnlyList<double> wallWeights;
    private readonly double layerMicroliters;
    private int ingredientCount;
    private HeatLevel heat;

    public Pan(PanKind kind, double? layerWaterMilliliters = null, int? boilingPotCapacityMilliliters = null,
        ThermalProfile? thermal = null, NightProfile? night = null, long? lastSettledNight = null)
    {
        if (kind != PanKind.BoilingPot && boilingPotCapacityMilliliters.HasValue)
            throw new ArgumentException("Only the boiling pot takes a custom capacity.", nameof(boilingPotCapacityMilliliters));
        var (capacity, layer, weights) = kind switch
        {
            PanKind.FryingPan => (200, 100.0, new[] { 1.0, 0.8 }),
            PanKind.Wok => (1000, 250.0, new[] { 1.0, 0.7, 0.4, 0.15 }),
            PanKind.StewPot => (5000, 5000.0 / 6, new[] { 1.0, 0.45, 0.2, 0.1, 0.05, 0.05 }),
            PanKind.BoilingPot => (boilingPotCapacityMilliliters ?? 10000, 5000.0 / 6,
                new[] { 1.0, 0.35, 0.1, 0.05, 0.0, 0.0 }),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        Check.InRange(capacity, 1, int.MaxValue, nameof(boilingPotCapacityMilliliters));
        Kind = kind;
        WaterCapacityMilliliters = capacity;
        LayerWaterMilliliters = Check.InRange(layerWaterMilliliters ?? layer, 0.001, int.MaxValue,
            nameof(layerWaterMilliliters));
        layerMicroliters = LayerWaterMilliliters * 1000;
        this.thermal = (thermal ?? new ThermalProfile()).CopyValidated();
        this.night = night ?? new NightProfile();
        wallWeights = this.thermal.WallWeights ?? weights;
        LastSettledNight = lastSettledNight;
        BodyTemperatureCelsius = WaterTemperatureCelsius = OilTemperatureCelsius = this.thermal.AmbientCelsius;
        Seasonings = seasonings.AsReadOnly();
        Tastes = new ReadOnlyDictionary<string, decimal>(tastes);
    }

    public PanKind Kind { get; }
    public int WaterCapacityMilliliters { get; }
    public long LiquidCapacityMicroliters => WaterCapacityMilliliters * 1000L;
    public double LayerWaterMilliliters { get; }
    public int PositionCount => Math.Max(3, ingredientCount);
    // Preserve snapshot semantics. A held view keeps its former order when the pan rotates.
    private IReadOnlyList<IngredientPortion?>? positionView;
    private IReadOnlyList<IngredientPortion>? ingredientView;
    private CookingScoreDetails? preview;
    public long DisplayRevision { get; private set; }
    public CookingScoreDetails PreviewScore() => preview ??= CookingScore.Evaluate(this);
    private void Changed(bool order=false,bool rotationOnly=false)
    {
        DisplayRevision++;
        // Default rules use stable ingredient slots, temperatures and quantities.
        // Rotation changes the next heating step, not the score until heat advances.
        if (!rotationOnly) preview=null;
        if (!order) return;
        positionView=null;
        ingredientView=null;
    }
    public IReadOnlyList<IngredientPortion?> Positions => positionView ??=
        Array.AsReadOnly(positions.Take(PositionCount).ToArray());
    // Read-only scoring view. Physical slots and the live pan are never rewritten.
    private IReadOnlyList<IngredientPortion>? scoringIngredients;
    internal bool HasFilledDough {get;private set;}
    internal bool OnlyBread {get;private set;}
    // A plate can hold separate cooked and raw records for one batch of buns.
    // Credit only the filling in each record, regardless of how they were merged.
    private static decimal[]? FillingShares(IngredientPortion item,CookedIngredientState[] parts)
    {
        if(!parts.Any(p=>p.Dough is {Filled:true,RecipeTags:null}))return null;
        var shares=new decimal[parts.Length];
        foreach(string tag in new[]{"肉","肉类"})
        {
            bool Uses(CookedIngredientState p)=>p.Amount>0 && p.IdentityTags!.Contains(tag) &&
                (tag=="肉" || !p.IdentityTags!.Contains("肉"));
            decimal pool=item.TagAmounts.GetValueOrDefault(tag),known=0,legacy=0;
            if(pool<=0)continue;
            for(int i=0;i<parts.Length;i++)
            {
                var part=parts[i];
                if(!Uses(part))continue;
                // Ordinary meat retains its own identity and thermal history.
                if(part.Dough is not {Filled:true} dough){pool-=part.Amount;continue;}
                if(dough.MeatFraction is >=0 and <=1)
                    known+=(shares[i]=part.Amount*dough.MeatFraction.Value);
                else legacy+=part.Amount;
            }
            pool=Math.Max(0,pool);
            // Old saves have only a total. Reserve the measured shares first,
            // then spread the remaining meat across legacy dough by mass.
            decimal knownPool=Math.Min(pool,known);
            decimal legacyPool=Math.Min(legacy,pool-knownPool);
            for(int i=0;i<parts.Length;i++)
            {
                var part=parts[i];
                if(!Uses(part)||part.Dough is not {Filled:true} dough)continue;
                bool measured=dough.MeatFraction is >=0 and <=1;
                decimal weight=measured?shares[i]:part.Amount;
                ref decimal amount=ref (measured?ref knownPool:ref legacyPool);
                ref decimal total=ref (measured?ref known:ref legacy);
                decimal take=weight<=0?0:weight>=total?amount:Math.Min(amount,weight*amount/total);
                shares[i]=Math.Min(take,part.Amount);
                amount-=shares[i];total-=weight;
            }
        }
        return shares;
    }
    internal Pan ForScoring()
    {
        var items = Ingredients;
        if (!items.Any(i => i.IsPrepared || i.HasMincedSources)) return this;
        var view = (Pan)MemberwiseClone();
        var expanded = new List<IngredientPortion>();
        view.OnlyBread=items.All(i=>i.IsPrepared && i.PreviousPreparation.Count>0 && i.PreviousPreparation.All(p=>p.Dough!=null));
        foreach (var item in items)
        {
            if (!item.IsPrepared && !item.HasMincedSources) { expanded.Add(item); continue; }
            var pieces=item.CurrentPreparation().ToArray();
            var shares=FillingShares(item,pieces);
            for(int i=0;i<pieces.Length;i++)
            {
                var piece=pieces[i];
                if (piece.Amount <= 0) continue;
                bool filled=piece.Dough?.Filled==true;
                view.HasFilledDough |= filled;
                var keys=piece.IdentityTags!;
                if(piece.Dough is {Filled:true,RecipeAmount:>0,RecipeSources:{Length:>1} sources} batch)
                {
                    // Keep a real filling separate from its wrapper, even if they
                    // carry equal tag amounts. Never create solids from water/oil.
                    var whole=keys.Where(t=>t=="面食"||t=="带馅"||t==piece.Name).ToArray();
                    decimal left=piece.Amount;
                    decimal wrapper=sources.Where(s=>!s.Filling).Sum(s=>s.Amount);
                    foreach(bool filling in new[]{true,false})
                    {
                        var group=sources.Where(s=>s.Filling==filling).ToArray();
                        decimal total=group.Sum(s=>s.Amount);
                        decimal budget=Math.Min(left,WeightedShare(total,piece.Amount,batch.RecipeAmount));
                        // Keep the original one-to-one wrapper/filling basis.
                        // Extra filling displaces only its measured volume,
                        // without diluting the wrapper or the other ingredients.
                        if(filling && total>wrapper && wrapper>0 && batch.RecipeFilling>0 && total>batch.RecipeFilling)
                        {
                            decimal extra=WeightedShare(batch.RecipeFilling,total-wrapper,total);
                            budget=Math.Min(left,WeightedShare(wrapper+extra,piece.Amount,batch.RecipeAmount));
                        }
                        foreach(var source in group)
                        {
                            if(budget<=0||total<=0)break;
                            decimal amount=source.Amount==total?budget:WeightedShare(source.Amount,budget,total);
                            if(amount>0)AddPart(amount,source.Tags.Intersect(keys).Union(whole),
                                filling ? WeightedShare(source.Amount,piece.Amount,batch.RecipeAmount) : null);
                            budget-=amount;left-=amount;total-=source.Amount;
                        }
                    }
                    if(left>0)AddPart(left,whole);
                }
                else if(piece.Dough is {Filled:true,RecipeAmount:>0,RecipeTags:{ } recipe} dough)
                {
                    // One scoring slice per distinct amount, not one per tag.
                    // Overlapping labels share a slice, preserving solid weight
                    // and preventing two tags on one ingredient from pairing.
                    decimal Share(string tag)=>recipe.TryGetValue(tag,out var units)
                        ? Math.Min(piece.Amount,WeightedShare(units,piece.Amount,dough.RecipeAmount))
                        : piece.Amount;
                    var amounts=keys.ToDictionary(k=>k,Share);
                    decimal start=0;
                    foreach(decimal end in amounts.Values.Append(piece.Amount).Distinct().OrderBy(n=>n))
                    {
                        if(end<=start)continue;
                        AddPart(end-start,keys.Where(k=>amounts[k]>=end));
                        start=end;
                    }
                }
                else if(filled && (keys.Contains("肉")||keys.Contains("肉类")))
                {
                    decimal meat=shares![i];
                    if(meat>0)AddPart(meat,keys);
                    if(meat<piece.Amount)AddPart(piece.Amount-meat,keys.Where(k=>k is not ("肉" or "肉类")));
                }
                else AddPart(piece.Amount,keys);
                void AddPart(decimal amount,IEnumerable<string> labels,decimal? pairingAmount=null)
                {
                    var tags=labels.ToDictionary(k=>k,_=>amount);
                    expanded.Add(new IngredientPortion(item.Slot,piece.Name,piece.Cut,
                        new ThermalState(piece.TemperatureCelsius,piece.Maturity,piece.Charring),
                        FoodThermalProfile.ForFood(piece.Name),new PortionContents(tags),false)
                        { ScoreAmount=amount,PairingAmount=pairingAmount });
                }
            }
        }
        view.scoringIngredients = expanded.AsReadOnly();
        return view;
    }

    public IReadOnlyList<IngredientPortion> Ingredients => scoringIngredients ?? (ingredientView ??=
        Array.AsReadOnly(positions.Reverse().OfType<IngredientPortion>().ToArray()));
    public int IngredientCount => scoringIngredients?.Count ?? ingredientCount;
    public IReadOnlyList<SeasoningPortion> Seasonings { get; }
    public IReadOnlyDictionary<string, decimal> Tastes { get; }
    public double BodyTemperatureCelsius { get; private set; }
    private bool onStove = true;
    public bool IsOnStove
    {
        get => onStove;
        set
        {
            if (!value && onStove && ingredientCount > 0)
                InterruptCarbonization();
            if (onStove != value) Changed();
            onStove = value;
        }
    }
    private bool covered;
    public bool IsCovered
    {
        get => covered;
        set { if (covered!=value) Changed(); covered=value; }
    }
    public bool IsMonitored => IsOnStove;
    public HeatLevel Heat
    {
        get => heat;
        set
        {
            Check.InRange((int)value, 0, (int)HeatLevel.High, nameof(value));
            if (value == HeatLevel.Off && ingredientCount > 0)
                InterruptCarbonization();
            if (heat!=value) Changed();
            heat = value;
        }
    }

    public decimal SolidAmount => Ingredients.Sum(item => item.SolidAmount);
    public decimal TotalTasteWeight => SolidAmount + (solidTasteOnly ? 0 : (decimal)LiquidMicroliters / TasteWeightUnitMicroliters);

    public IngredientPortion? AddIngredient(string name, CutLevel cut = CutLevel.Whole, double? temperatureCelsius = null,
        double donenessProgress = 0, IEnumerable<string>? tags = null, IReadOnlyDictionary<string, decimal>? tastes = null,
        decimal cost = 0, int calories = 0, FoodThermalProfile? foodThermal = null, double? maturity = null,
        double? charring = null, IReadOnlyDictionary<string, decimal>? effects = null,
        long releasableWaterMicroliters = 0, long releasableFatMicroliters = 0)
    {
        if (ingredientCount == IngredientCapacity)
            return null;
        Check.Name(name);
        Check.InRange((int)cut, 0, (int)CutLevel.VeryFinelyMinced, nameof(cut));
        var (identity, tasteAmounts) = ClassifyTags(tags, tastes);
        var contents = new PortionContents(identity, effects, cost, calories, new[] { name },
            material: new MaterialState { SourceAmounts = new() { [name] = 1 } });
        contents.Material.SolidTags = new(identity);
        var created = InsertIngredient(name, cut, CreateState(temperatureCelsius, donenessProgress, maturity, charring),
            foodThermal ?? FoodThermalProfile.ForFood(name), contents, identity.ContainsKey("可取出"), tasteAmounts);
        if (created != null)
        {
            created.ReleasableWaterMicroliters = Math.Max(0, releasableWaterMicroliters);
            created.ReleasableFatMicroliters = Math.Max(0, releasableFatMicroliters);
        }
        return created;
    }

    public bool TryTransferIngredient(IngredientSlot slot, Pan destination)
    {
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));
        int index = FindPosition(slot);
        if (!CanTransferIngredient(slot) || destination.IsCovered ||
            ReferenceEquals(this, destination) || destination.ingredientCount == IngredientCapacity)
            return false;
        IngredientPortion portion = positions[index]!;
        var carried = TakeTasteShare(portion.SolidAmount / TotalTasteWeight);
        portion.Contents=MoveDoses(portion.Contents,slot);
        DebitFlavor(carried,portion.Contents.Material);
        positions[index] = null;
        ingredientCount--;
        PackDown();
        if (!portion.CharcoalReady)
            portion.CharcoalSeconds = 0;
        portion.Slot = destination.NextSlot();
        destination.PutOnTop(portion);
        destination.solidTasteOnly = false;
        Check.AddAmounts(destination.tastes, carried);
        destination.process.UnionWith(process.Where(step=>step is not ("沸干" or "过夜烧干")));
        destination.residues.UnionWith(residues);
        if (ingredientCount==0) solidTasteOnly=false;
        if (!CanFinish && LiquidMicroliters==0) process.Clear();
        ClearTracesIfEmpty();
        return true;
    }

    public bool TrySetCut(IngredientSlot slot, CutLevel cut)
    {
        Check.InRange((int)cut, 0, (int)CutLevel.VeryFinelyMinced, nameof(cut));
        int index = FindPosition(slot);
        if (index < 0)
            return false;
        Changed();
        positions[index]!.Cut = cut;
        return true;
    }

    public SeasoningPortion? AddSeasoning(string name, bool trackDoneness = false, double? temperatureCelsius = null,
        double donenessProgress = 0, IEnumerable<string>? tags = null, IReadOnlyDictionary<string, decimal>? tastes = null,
        decimal cost = 0, int calories = 0, IReadOnlyDictionary<string, decimal>? effects = null)
    {
        if (UsedSeasoningSlots >= SeasoningCapacity)
            return null;
        if (!trackDoneness && donenessProgress != 0)
            throw new ArgumentException("Cook progress requires a seasoning that tracks doneness.", nameof(donenessProgress));
        var (identity, flavor) = ClassifyTags(tags, tastes);
        if (name is "梦尘" or "梦魇尘")
        {
            if (!flavor.ContainsKey("鲜味"))
                flavor.Add("鲜味", 1);
            effects ??= name == "梦尘"
                ? new Dictionary<string, decimal> { ["致幻"] = 1, ["欣快感"] = 1 }
                : new Dictionary<string, decimal> { ["致幻"] = 1, ["重欣快感"] = 1, ["有毒"] = 1 };
        }
        var contents = new PortionContents(identity, effects, cost, calories, new[] { name },
            material: new MaterialState { SourceAmounts = new() { [name] = 1 } });
        var portion = new SeasoningPortion(NextSeasoningSlot(), name,
            CreateState(temperatureCelsius, donenessProgress), trackDoneness, contents);
        Check.AddAmounts(this.tastes, flavor);
        Changed();
        seasonings.Add(portion);
        solidTasteOnly = false;
        return portion;
    }

    public bool Stir() => Rotate(reverse: false);
    public bool StirReverse() => Rotate(reverse: true);

    public bool CanStirIngredient(IngredientSlot slot) => !IsCovered && FindPosition(slot)>=0;

    // A row gesture only turns this piece. Preserve the relative order of
    // every other layer, including air gaps in a nearly empty pan.
    public bool StirIngredient(IngredientSlot slot,bool reverse)
    {
        int index=FindPosition(slot);
        if(IsCovered || index<0)return false;
        var piece=positions[index]!;
        ShiftLayer(index,reverse);
        Coat(turned:true,only:slot);
        TurnPiece(piece);
        return true;
    }

    private bool Rotate(bool reverse)
    {
        if(IsCovered)return false;
        // A swirl of liquid shows the coating without producing a portion.
        if(ingredientCount==0)return LiquidMicroliters>0;
        ShiftLayer(reverse?PositionCount-1:0,reverse);
        Coat(turned:true);
        foreach(var part in Ingredients)TurnPiece(part);
        return true;
    }

    private void ShiftLayer(int index,bool reverse)
    {
        var selected=positions[index];
        int end=reverse?0:PositionCount-1;
        if(reverse)Array.Copy(positions,0,positions,1,index);
        else Array.Copy(positions,index+1,positions,index,end-index);
        positions[end]=selected;
        Changed(order:true,rotationOnly:true);
    }

    private void TurnPiece(IngredientPortion part)
    {
        if(OilMicroliters>0 && OilTemperatureCelsius>=120 &&
            (!part.IsPrepared || part.PreviousPreparation.Any(x=>x.Dough!=null)))part.Methods.RecentHotTurn=5;
        HeatDough(part,turn:true);
    }

    private int FindPosition(IngredientSlot slot) => Array.FindIndex(positions, candidate => candidate?.Slot == slot);

    private IngredientSlot NextSlot() => Enumerable.Range(0, IngredientCapacity).Select(index => (IngredientSlot)index)
        .First(slot => FindPosition(slot) < 0);

    private void PackDown()
    {
        Changed(order:true);
        int next = 0;
        for (int index = 0; index < IngredientCapacity; index++)
            if (positions[index] != null)
                positions[next++] = positions[index];
        Array.Clear(positions, next, IngredientCapacity - next);
    }

    private void PutOnTop(IngredientPortion portion)
    {
        PackDown();
        positions[ingredientCount++] = portion;
    }

    private IngredientPortion InsertIngredient(string name, CutLevel cut, ThermalState state, FoodThermalProfile food,
        PortionContents contents, bool canTransfer, IReadOnlyDictionary<string, decimal> flavor)
    {
        var portion = new IngredientPortion(NextSlot(), name, cut, state, food, contents, canTransfer);
        Check.AddAmounts(tastes, flavor);
        PutOnTop(portion);
        solidTasteOnly = false;
        return portion;
    }

    private ThermalState CreateState(double? temperature, double legacyProgress, double? maturity = null, double? charring = null)
    {
        Check.InRange(legacyProgress, 0, 9, nameof(legacyProgress));
        double legacyMaturity = legacyProgress switch
        {
            0 => 0, < 1 => legacyProgress, < 6 => (legacyProgress - 1) * 20 + (legacyProgress == 1 ? 0.001 : 0),
            _ => 100
        };
        double legacyChar = legacyProgress switch
        {
            >= 9 => 100, >= 8 => 50 + (legacyProgress - 8) * 35, >= 7 => 25 + (legacyProgress - 7) * 25, _ => 0
        };
        return new ThermalState(temperature ?? thermal.AmbientCelsius, maturity ?? legacyMaturity, charring ?? legacyChar);
    }

    private static (Dictionary<string, decimal> Identity, Dictionary<string, decimal> Taste) ClassifyTags(
        IEnumerable<string>? tags, IReadOnlyDictionary<string, decimal>? flavor)
    {
        var taste = new Dictionary<string, decimal>(Check.Amounts(flavor));
        var identity = new Dictionary<string, decimal>();
        foreach (string tag in tags ?? Array.Empty<string>())
        {
            if (tag is "酸味" or "甜味" or "苦味" or "辣味" or "咸味" or "鲜味" || flavor?.ContainsKey(tag) == true)
                taste.TryAdd(tag, 1);
            else
                identity.TryAdd(Check.Name(tag), 1);
        }
        return (identity, taste);
    }

    private Dictionary<string, decimal> TakeTasteShare(decimal proportion)
    {
        var moved = new Dictionary<string,decimal>();
        foreach(var pair in tastes)
        {
            decimal reserved=TrackedFlavor(pair.Key)+(pair.Key=="鲜味"?broth.Material.BoneTaste:0m);
            if(pair.Value>reserved)moved[pair.Key]=(pair.Value-reserved)*proportion;
        }
        foreach (var pair in moved)
        {
            tastes[pair.Key] -= pair.Value;
            if (tastes[pair.Key] == 0)
                tastes.Remove(pair.Key);
        }
        return moved;
    }

    internal static Dictionary<string, decimal> ScaleAmounts(IReadOnlyDictionary<string, decimal> amounts, decimal proportion) =>
        amounts.Where(pair => pair.Value * proportion != 0)
            .ToDictionary(pair => pair.Key, pair => pair.Value * proportion);
}

