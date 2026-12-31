using HarmonyLib;
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

// Only wine fruit enters WineHelper. Other cultures can share the raw-material
// catalogue without becoming wine ingredients or inheriting wine prices.
internal static class Cellar
{
    internal enum Use { Wine, Pickle, Dairy }
    internal sealed class Culture
    {
        internal readonly Use Kind;
        internal readonly string Name;
        internal readonly int Condition;
        internal Culture(Use kind,string name,int condition=0)
            => (Kind,Name,Condition)=(kind,name,condition);
    }
    internal static readonly Dictionary<string,Culture> Materials=new()
    {
        ["cooking_hydro_apple"]=new(Use.Wine,"水培苹果",1),
        ["cooking_sour_pear"]=new(Use.Wine,"温室酸梨",1),
        ["cooking_earth_apple"]=new(Use.Wine,"Earth™苹果",2),
        ["cooking_stone_fruit"]=new(Use.Wine,"石头果",1),
        ["cooking_sugar_pod"]=new(Use.Wine,"糖荚",0),
        ["cooking_malt_grain"]=new(Use.Wine,"发芽麦粒",1),
        ["cooking_leaf_cabbage"]=new(Use.Pickle,"叶菜"),
        ["cooking_cucumber"]=new(Use.Pickle,"黄瓜"),
        [PreserveBatch.Yogurt]=new(Use.Dairy,"太空酸奶"),
        [PreserveBatch.MilkPowder]=new(Use.Dairy,"植脂乳粉")
    };
    // Retiring the culture only closes new batches. A sealed pair still belongs to its owner.
    internal static bool CanSetCurd => Materials.TryGetValue(PreserveBatch.Yogurt,out var main) && main.Kind==Use.Dairy &&
        Materials.TryGetValue(PreserveBatch.MilkPowder,out var side) && side.Kind==Use.Dairy;
    internal const string GrainId="cooking_malt_grain";
    internal const string Vintage=ModEntry.Id+".grain_vintage.v1";
    private const string BrewedDay=ModEntry.Id+".grain_brewed_day.v1";
    internal const string Source=ModEntry.Id+".wine.source.1";
    internal const string WineFruit="WINE_INGREDIENT_TAG";
    internal static void Bind(GameItem fruit)
    {
        if (!Materials.TryGetValue(fruit.identifier,out var c)||c.Kind!=Use.Wine) return;
        fruit.ModifyTag(WineFruit,t=>t.Enable(),false);
        fruit.ModifyTag("BERRY_CONDITION_INT",t=>t.Enable().SetInt(c.Condition),false);
        fruit.shortDescription+=" · 可装入酿酒瓶";
    }
    private const string State="WINE_CONTAINER_STATE", Fake="WINE_COUNTERFEIT_TAG";
    private const string Yeast="WINE_YEAST_TAG", Reusable="WINE_YEAST_REUSABLE_TAG";
    private static bool OurFruit(string id)=>Materials.TryGetValue(id,out var c)&&c.Kind==Use.Wine;
    internal sealed class Part
    {
        public string Id="";
        public int Units;
        public long Cost;
        public string? Origin;
        public bool IsYeast,Returned;
    }

    // References to the native items live only across StartFermentation, never in a save.
    internal sealed class Brew
    {
        private readonly List<(GameItemElement item,GameInventory bin,Part part)> inputs=new();
        internal static Brew? Capture(GameItem bottle)
        {
            if(bottle.ReadTagInt(State)!=0||bottle.IsTag(Fake))return null;
            var brew=new Brew();
            foreach(var item in GraphUtils.FindAllChildrenType<GameItem>(bottle))
            {
                bool yeast=item.IsTag(Yeast);
                if(!yeast&&!item.IsTag(WineFruit))continue;
                if(item is not GameItemElement view||view.IsDestroyed()||item.unitCount<=0||
                    item.parentInventory is not { } bin||!bin.childItems.Contains(item)||
                    string.IsNullOrEmpty(item.identifier)||item.IsTag("WINE_YEAST_ILLEGAL_TAG"))return null;
                brew.inputs.Add((view,bin,new Part {Id=item.identifier,Units=item.unitCount,
                    Cost=checked(Math.Max(0,item.unitValue)*item.unitCount),
                    Origin=item.identifier=="cooking_earth_apple"?"地球":item.identifier==GrainId?"产地未登记":"",
                    IsYeast=yeast,Returned=yeast&&item.IsTag(Reusable)}));
            }
            return brew.inputs.Any(i=>!i.part.IsYeast)?brew:null;
        }

        internal Part[]? Consumed(GameItem bottle)
        {
            if(bottle.ReadTagInt(State)!=1||bottle.IsTag(Fake))return null;
            foreach(var (item,bin,part) in inputs)
            {
                if(bin.childItems.Contains(item))return null;
                if(part.Returned)
                {
                    if(item.IsDestroyed()||item.unitCount!=part.Units||item.parentInventory is not { } target||
                        ReferenceEquals(target,bin)||!target.childItems.Contains(item))return null;
                }
                else if(!item.IsDestroyed()||item.parentInventory!=null)return null;
            }
            return inputs.Select(i=>i.part).ToArray();
        }
    }

    internal static void Started(GameItem bottle,Brew? brew)
    {
        if(brew?.Consumed(bottle) is not { } parts)return;
        var ids=parts.Where(p=>!p.IsYeast).Select(p=>p.Id).Distinct().ToArray();
        if(ids.Any(OurFruit))
        {
            bottle.ModifyTag(Source,t=>t.Enable().SetString(JsonConvert.SerializeObject(parts)),false);
            Describe(bottle);
        }
#if COOKING_WALL
        if(!ReferenceEquals(bottle,sampleInProgress))
        {
            var cameraEvent=WineCameraEvent(ids);
            if(cameraEvent!=null)WallPreview.CameraEvent(cameraEvent);
        }
#endif
    }

    private static string? WineCameraEvent(string[] ids) =>
        ids.Length>0 && ids.All(id=>id!=GrainId && (id=="wine_berry" || OurFruit(id)))
            ? ids.Length==1 ? "wine_single" : "wine_mixed"
            : null;

    private static Part[]? Read(GameItem bottle)
    {
        if(!bottle.IsTag(Source)||bottle.IsTag(Fake))return null;
        var text=bottle.ReadTagString(Source);
        if(string.IsNullOrWhiteSpace(text)||text.Length>16384)return null;
        try
        {
            // Legacy labels contain one identifier per item and no origin or yeast record.
            var parts=text.StartsWith("[",StringComparison.Ordinal)?JsonConvert.DeserializeObject<Part[]>(text):
                text.Split('|').Select(id=>new Part {Id=id,Units=1}).ToArray();
            return parts!=null&&parts.All(p=>p!=null&&p.Units>0&&!string.IsNullOrWhiteSpace(p.Id)&&
                (!p.Returned||p.IsYeast))&&parts.Any(p=>!p.IsYeast&&OurFruit(p.Id))?parts:null;
        }
        catch(JsonException){return null;}
    }

    // Only a finished genuine wine with identifiable fruit can satisfy a wine order.
    internal static bool TryClassify(GameItem bottle,out string fruit,out bool mixed)
    {
        fruit="";mixed=false;
        if(!WineHelper.IsFinishedWine(bottle)||WineHelper.GetWineQualityTier(bottle)<=0||
            Read(bottle) is not { } parts)return false;
        var ids=parts.Where(p=>!p.IsYeast).Select(p=>p.Id).Distinct().ToArray();
        if(ids.Contains(GrainId)||ids.Any(id=>id!="wine_berry"&&!OurFruit(id)))return false;
        mixed=ids.Length>1;
        if(!mixed)fruit=ids[0];
        return true;
    }

    internal static void Clear(GameItem bottle)
    {
        bottle.state.dict.Remove(Vintage);bottle.modifiedState?.dict.Remove(Vintage);
        bottle.state.dict.Remove(BrewedDay);bottle.modifiedState?.dict.Remove(BrewedDay);
        bottle.state.dict.Remove(Source);
        bottle.modifiedState?.dict.Remove(Source);
    }
    private static string NameOf(string id)=>OurFruit(id)?Materials[id].Name:
        id=="wine_berry"?"荧光莓":"其他酒料";

    internal static void Finished(GameItem bottle)
    {
        if(WineHelper.IsFinishedWine(bottle) && WineHelper.GetWineQualityTier(bottle)>0 &&
            !bottle.IsTag(BrewedDay) && Read(bottle)?.Any(p=>!p.IsYeast && p.Id==GrainId)==true)
        {
            int day=StoreStation.GetDayCounter();
            if(day>0 && GameMaster.current?.turnManager is {} calendar)
            {
                int year=calendar.GetYears();
                bottle.ModifyTag(BrewedDay,t=>t.Enable().SetInt(day),false);
                bottle.ModifyTag(Vintage,t=>t.Enable().SetInt(year),false);
            }
        }
        Describe(bottle);
    }

    internal static bool GrainSource(GameItem bottle,out Part[] parts,out int day,out int quality)
    {
        parts=Array.Empty<Part>();day=0;quality=0;
        if(bottle==null || !WineHelper.IsFinishedWine(bottle) || bottle.IsTag(Fake) ||
            !bottle.IsTag(BrewedDay) || !bottle.IsTag(Vintage) || Read(bottle) is not {} all)return false;
        day=bottle.ReadTagInt(BrewedDay);quality=WineHelper.GetWineQualityTier(bottle);
        if(day<=0 || bottle.ReadTagInt(Vintage)<=0 || quality<=0 ||
            all.Where(p=>!p.IsYeast).Any(p=>p.Id!=GrainId || p.Origin!="产地未登记"))return false;
        parts=all;return true;
    }

    internal static void Describe(GameItem bottle)
    {
        if(bottle.IsTag(Fake)){Clear(bottle);return;}
        if(Read(bottle) is not { } parts)return;
        var groups=parts.Where(p=>!p.IsYeast).GroupBy(p=>(p.Id,p.Origin)).ToArray();
        string recipe=string.Join("、",groups.Select(g=>NameOf(g.Key.Id)+
            (g.Key.Origin=="地球"&&g.Key.Id=="cooking_earth_apple"?"（地球）":"")+"×"+g.Sum(p=>(long)p.Units)));
        foreach(var group in parts.Where(p=>p.IsYeast).GroupBy(p=>p.Returned))
            recipe+=" · 酵母×"+group.Sum(p=>(long)p.Units)+(group.Key?"（已归还）":"");
        if(WineHelper.IsFinishedWine(bottle))
        {
            if(WineHelper.GetWineQualityTier(bottle)<=0)
            {
                Clear(bottle);
                bottle.shortDescription="酿造失败。";
                return;
            }
            var ids=groups.Select(g=>g.Key.Id).Distinct().ToArray();
            bottle.SetName(ids.Contains(GrainId)?ids.Length==1?"纯麦原酒":"谷果混酿":ids.Length==1?NameOf(ids[0])+"酒":"混酿果酒");
            bottle.shortDescription=recipe+" · 已发酵，可继续陈放。";
        }
        else if(bottle.ReadTagInt(State)==1)bottle.shortDescription=recipe+" · 正在发酵。";
    }

#if COOKING_WALL
    // The native start routine expels reusable yeast and destroys it if no
    // destination accepts it. Query the native slots before it empties the bottle.
    internal static bool HasYeastSpace(GameItem bottle)
    {
        // Keep the native missing-input and low-water messages (749 mL minimum).
        if (bottle.ReadTagInt(State) != 0 ||
            WaterHelper.GetCurrentCapacityML(bottle) < 749) return true;
        var inputs = GraphUtils.FindAllChildrenType<GameItem>(bottle);
        if (!inputs.Any(i => i.IsTag(Reusable)) ||
            !inputs.Any(i => i.IsTag(WineFruit) || i.IsTag("WINE_YEAST_ILLEGAL_TAG"))) return true;
        if (MapUIManager.Instance?.isOutside == true) return true;
        var shop = EmporiumEntry.Instance;
        if (shop == null) return true;
        if (!WallPreview.CurrentKitchen && !WallPreview.HasOrdinaryWineShop(shop)) return true;
        var reserved = new List<SlotMarker>();
        foreach (var yeast in inputs)
        {
            if (!yeast.IsTag(Reusable)) continue;
            bool Fits(GameInventory? target) => ReserveYeast(target, yeast, reserved);
            if (Fits(shop.invElement)) continue;
            // Unlike TryRouteOverflow, this overload delegates the destination
            // check to us. No transfer or machine flush occurs during the check.
            if (shop.invElement != null && HopperHelper.TryRouteOverflowInto(shop.invElement, yeast, Fits)) continue;
            if (!Fits(shop.backInvinvElement) && !Fits(shop.showcaseElement) && !Fits(shop.frontInvinvElement)) return false;
        }
        return true;
    }

    private static bool ReserveYeast(GameInventory? target, GameItem yeast, List<SlotMarker> reserved)
    {
        bool Reserve(SlotMarker? slot)
        {
            if (slot?.inventory == null || slot.targetItem != null || slot.numTransfer < yeast.unitCount ||
                ReferenceEquals(slot.inventory, yeast.parentInventory)) return false;
            foreach (var prior in reserved)
                if (ReferenceEquals(prior.inventory, slot.inventory) &&
                    (prior.itemGridShape == null || slot.itemGridShape == null ||
                    prior.itemGridShape.IntersectsBounds(slot.itemGridShape))) return false;
            reserved.Add(slot);
            return true;
        }

        var first = target?.TryFindOneValidInventorySlot(yeast);
        if (Reserve(first)) return true;
        // A 6x2 bottle can hold two 2x2 bioreactors. The first slot is still
        // physically empty, so check the other positions without moving either.
        if (first == null || reserved.Count == 0 || target is not GameGridInventory grid) return false;
        var shape = new GridShapeBuilder(yeast.modifiedShape);
        for (int y = 0; y < grid.inventoryShape.height; y++)
            for (int x = 0; x < grid.inventoryShape.width; x++)
                if (Reserve(grid.TryInventorySlot(yeast, shape.SetTransform(x, y, false, 0), yeast.modifiedState)))
                    return true;
        return false;
    }

    private static GameItem? sampleInProgress;
    // Only the sample bottle advances. It runs the native callback registered by InitWineBottle.
    internal static GameItem? PearSample()=>WineSample("cooking_sour_pear");
    internal static GameItem? GrainSample()=>WineSample(GrainId);
    private static GameItem? WineSample(string ingredient)
    {
        GameItem? bottle=null,pear=null,yeast=null;
        bool ready=false;
        try
        {
            bottle=ModHelper.SpawnItem("wine_bottle");
            pear=ModHelper.SpawnItem(ingredient);
            yeast=ModHelper.SpawnItem("wine_yeast");
            if(bottle==null||pear==null||yeast==null)return null;
            sampleInProgress=bottle;
            WaterHelper.FillWithPureWater(bottle);
            if(GraphUtils.TryAcceptAll(bottle,pear,-1)!=0||GraphUtils.TryAcceptAll(bottle,yeast,-1)!=0||
                !WineHelper.TryStartFermentation(bottle))return null;
            for(int n=0;n<4&&bottle.ReadTagInt(State)==1;n++)
                bottle.onCycleEndSlotItemFunc?.Invoke(bottle,null,null);
            ready=ingredient==GrainId?GrainSource(bottle,out _,out _,out _):TryClassify(bottle,out var id,out _)&&id==ingredient;
            return ready?bottle:null;
        }
        finally
        {
            if(ReferenceEquals(bottle,sampleInProgress))sampleInProgress=null;
            if(pear is GameItemElement p&&!p.IsDestroyed())p.Destroy();
            if(yeast is GameItemElement y&&!y.IsDestroyed())y.Destroy();
            if(!ready)bottle?.Destroy();
        }
    }
#endif
}

#if COOKING_WALL
internal static partial class WallPreview
{
    // An unlicensed shop has inventories but no kitchen. Wait until this
    // particular shop has actually loaded, including its native return grids.
    internal static bool HasOrdinaryWineShop(EmporiumEntry shop) =>
        !failed && !awaitingInventory && PlayerStore.HasInstance && owner!=null &&
        ReferenceEquals(owner,PlayerStore.Instance) && owner.playerLocation==PlayerStore.PlayerLocation.IN_STORE &&
        MapUIManager.Instance!=null && shop.invElement!=null && shop.backInvinvElement!=null &&
        shop.showcaseElement!=null && shop.frontInvinvElement!=null;
}

[HarmonyPatch(typeof(WineHelper), nameof(WineHelper.TryStartFermentation))]
internal static class WineReturn
{
    private const string Label = "留 2×2";
    private const string Hint = "请为每台酵母生物反应器留出 2×2 空位，再点一次开始发酵。";

    private static bool Prefix(GameItem __0, ref bool __result)
    {
        if (Cellar.HasYeastSpace(__0)) return true;
        __result = false;
        var window = __0.contentWindow;
        if (window?.childElement is not MachineryPanelRow row ||
            row.GetPanel("control")?.content is not MachineryButton button || button.description == Hint) return false;
        string text = button.text, description = button.description;
        button.SetDescription(Hint).SetText(Label);
        __0.onOneSecondItemFunc += Recheck;
        // Only while a blocked bottle's controls remain open. A successful
        // native retry detaches the window; never touch its old controls.
        void Recheck(GameItem bottle, GameInventory inventory, SlotMarker slot)
        {
            if (ReferenceEquals(bottle.contentWindow, window))
            {
                if (window.IsVisible() && !Cellar.HasYeastSpace(bottle)) return;
                if (button.description == Hint) button.SetDescription(description);
                if (button.text == Label) button.SetText(text);
            }
            bottle.onOneSecondItemFunc -= Recheck;
        }
        return false;
    }
}
#endif

[HarmonyPatch(typeof(WineHelper),nameof(WineHelper.InitWineBottle))]
internal static class WineLoad
{
    static void Postfix(GameItem __0)
    {
        __0.onLoaded-=Cellar.Describe;
        __0.onLoaded+=Cellar.Describe;
    }
}
[HarmonyPatch(typeof(WineHelper),nameof(WineHelper.StartFermentation))]
internal static class WineInput
{
    static void Prefix(GameItem __0,out Cellar.Brew? __state)=>__state=Cellar.Brew.Capture(__0);
    static void Postfix(GameItem __0,Cellar.Brew? __state)=>Cellar.Started(__0,__state);
}
[HarmonyPatch(typeof(WineHelper),nameof(WineHelper.FinishFermentation))]
internal static class WineReady
{
    static void Postfix(GameItem __0)=>Cellar.Finished(__0);
}
[HarmonyPatch(typeof(WineHelper),nameof(WineHelper.ResetToEmptyBottle))]
internal static class WineReset
{
    static void Postfix(GameItem __0)
    {
        Cellar.Clear(__0);
        CookingGameplay.ReleaseImportedBottle(__0);
    }
}
