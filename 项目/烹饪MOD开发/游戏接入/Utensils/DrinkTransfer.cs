#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string DrinkSeal = ModEntry.Id + ".sealed_drink.v1";
    private sealed class DrinkSealState
    {
        public string EmptyName { get; set; } = "";
        public long EmptyValue { get; set; }
        public string? OriginalLabel { get; set; }
        public string? EmptyDescription { get; set; }
        public GrainReceipt? Grain {get;set;}
        public bool ShouldSerializeGrain()=>Grain!=null;
        public int Day { get; set; }
        public FinishedPortionState Serving { get; set; } = new();
    }

    internal static bool IsDrinkBottle(GameItem vessel) => vessel != null && vessel.IsTag(DrinkSeal);

    private static DrinkSealState? ReadSeal(GameItem vessel)
    {
        if (!IsDrinkBottle(vessel)) return null;
        try
        {
            var state=JsonConvert.DeserializeObject<DrinkSealState>(vessel.ReadTagString(DrinkSeal));
            if (state?.Serving is not { IsDrink:true, IsConsumed:false, IsEmpty:false } ||
                state.EmptyValue < 0 || string.IsNullOrWhiteSpace(state.EmptyName)) return null;
            return state;
        }
        catch (JsonException) { return null; }
    }

    internal static FinishedPortion? ReadDrinkBottle(GameItem vessel)
    {
        var state=ReadSeal(vessel);
        if (state==null) return null;
        try { return FinishedPortion.RestoreState(state.Serving); }
        catch (Exception e) { log?.Log($"[DRINK_READ] {e.Message}"); return null; }
    }

    // A loose pour is still native liquid. Rebuild the same temporary batch as a
    // return to the mixer, without withdrawing anything, renaming or sealing it.
    internal static FinishedPortion? PreviewLooseDrink(GameItem vessel)
    {
        try
        {
            var preview=LooseDrinkBatch(vessel);
            return preview?.Fill(preview.Volume,preview.SuggestName());
        }
        catch(Exception){return null;}
    }

    // The fridge probes a dragged item every frame. Reuse the soup ledger's
    // exact component comparison, with a separate, weakly held admission memo.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameItem,SoupQuote> chilledDrinks=new();

    internal static bool CanRefrigerateDrink(GameItem vessel)
    {
        if (!PackagingVessel(vessel) || IsDrinkBottle(vessel)) return false;
        var ledger=vessel.ReadTagString(VesselStateTag);
        if (string.IsNullOrEmpty(ledger) || WaterHelper.GetCurrentCapacityUL(vessel)<=0) return false;
        var memo=chilledDrinks.GetOrCreateValue(vessel);
        if (!memo.Matches(vessel,ledger))
        {
            memo.Prepared=ReadLooseDrink(vessel,true,out memo.Parts)!=null;
            memo.Ledger=ledger;
        }
        return memo.Prepared;
    }

    private static DrinkBatch? LooseDrinkBatch(GameItem vessel) => ReadLooseDrink(vessel,false,out _);

    private static DrinkBatch? ReadLooseDrink(GameItem vessel,bool requireMeasured,out int[]? measured)
    {
        measured=null;
        if (vessel==null || IsDrinkBottle(vessel) || !vessel.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)
            || string.IsNullOrEmpty(vessel.ReadTagString(VesselStateTag))) return null;
        try
        {
            var snapshot=new NativeVesselSnapshot(vessel);
            measured=snapshot.Parts;
            var account=ReadVessel(vessel,snapshot);
            if (account==null || (requireMeasured && account.NativeParts==null) ||
                (!account.Material.DrinkWeights.Any(p=>p.Value>0 &&
                p.Key is not (DrinkBatch.SolventKey or DrinkBatch.WaterKey or DrinkBatch.WaterCostKey)) &&
                !account.Processing.Any(h=>h is "调制" or "榨汁"))) return null;
            var parts=snapshot.Parts.Select((n,i)=>(n,i)).Where(p=>p.n>0)
                .ToDictionary(p=>Liquid.Liquids[p.i].identifier,p=>(long)p.n);
            long oil=parts.GetValueOrDefault(Liquid.LIQUID_FAT);
            var share=new LiquidPortion(snapshot.Volume-oil,oil,snapshot.Temperature,snapshot.Temperature,
                account.Tastes,account.Share(1m));
            var preview=new DrinkBatch {Capacity=snapshot.Volume};
            return preview.Receive(parts,snapshot.Temperature,share) ? preview : null;
        }
        catch (Exception) { return null; } // Invalid third-party metadata must not break a native tooltip.
    }

    private static bool DrinkContainerReady(GameItem vessel) =>
        vessel!=null && vessel.unitCount==1 && !IsDrinkBottle(vessel) &&
        vessel.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && GeneralHelper.IsItemEffectivelyOwned(vessel);

    internal static bool CanUseDrinkPort(GameItem vessel,bool intoBatch) =>
        DrinkContainerReady(vessel) && (intoBatch || WaterHelper.GetFilterItem(vessel)==null);

    internal static string? LooseVesselHint(GameItem vessel)
    {
        if (vessel==null || IsDrinkBottle(vessel) || !vessel.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)) return null;
        if (!PackagingVessel(vessel)) return "仅供周转，请转入可封口的杯瓶。";
        return WaterHelper.GetFilterItem(vessel)!=null ? "请先卸下滤芯再取液或封口。" : null;
    }

    internal static (int Min,int Max) DrinkTemperatureLimits(GameItem vessel)
    {
        if (vessel==null || !vessel.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) ||
            WaterHelper.GetCurrentCapacityUL(vessel)<=0) return (TemperPhysics.Cold,TemperPhysics.Hot);
        var parts=WaterHelper.GetLiquidParts(vessel).Select((n,i)=>(n,i)).Where(p=>p.n>0)
            .ToDictionary(p=>Liquid.Liquids[p.i].identifier,p=>(long)p.n);
        return DrinkSense.Limits(parts.Values.Sum(),parts.GetValueOrDefault("fat"),parts);
    }
    internal static double BottleDegrees(GameItem vessel)
    {
        var limits=DrinkTemperatureLimits(vessel);
        return Math.Clamp(NativeLiquidTemperature(vessel),limits.Min,limits.Max);
    }

    // The wall belongs to the receiving cup. Adding a second pour to a
    // half-filled cup carries the existing liquid and wall at one temperature.
    // No wall volume, price or ingredient is added to the drink ledger.
    internal static double CupTemperature(double current,long volume,double incoming,long amount)
    {
        const long wall=25000;
        return (current*(volume+wall)+incoming*amount)/(volume+wall+amount);
    }

    private static void KeepCupTemperature(GameItem vessel,double degrees)
    {
        if(vessel.identifier==DrinkCupId && WaterHelper.GetCurrentCapacityUL(vessel)==0)
            vessel.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG,t=>t.Enable().SetDouble(degrees),false);
    }

    internal static bool PackagingVessel(GameItem i) => i.unitCount==1 &&
        i.identifier is (DrinkCupId or DrinkBottleId or "mini_bottle" or "small_bottled_water"
            or "bottled_water" or "large_bottled_water") &&
        (IsDrinkBottle(i) || i.IsTag(WaterHelper.LIQUID_CONTAINER_TAG));

    internal static string? DrinkSealProblem(GameItem owner,GameSlotInventory slot,MachineDrive drive)
    {
        if (!IsPackagerOnCounter(owner) || !GeneralHelper.IsItemEffectivelyOwned(owner)) return "先摆好包装机";
        if (slot.childItem is not { } vessel) return "放入盛饮品的杯瓶";
        if (IsDrinkBottle(vessel)) return "已封口，请取走";
        if (!PackagingVessel(vessel) || !DrinkContainerReady(vessel) ||
            !ReferenceEquals(slot,vessel.parentInventory) || ItemPinHelper.IsPinned(vessel) || slot.IsRemoveLocked())
            return "请检查杯瓶归属及锁定";
        if (!CanUseDrinkPort(vessel,false)) return LooseVesselHint(vessel);
        if (WaterHelper.GetCurrentCapacityUL(vessel)<=0) return "请先装入饮品";
        return drive.Problem();
    }

    internal static string SealDrinkInPlace(GameItem owner,GameSlotInventory slot,MachineDrive drive)
    {
        if (DrinkSealProblem(owner,slot,drive) is { } problem) return problem;
        var vessel=slot.childItem!;
        long volume=WaterHelper.GetCurrentCapacityUL(vessel);
        var batch=new DrinkBatch {Capacity=volume};
        // Move all liquid through the normal ledger in one transaction. Failure of the
        // inner seal restores the empty vessel, then DrinkTransfer restores its contents.
        bool ok=DrinkTransfer(batch,vessel,true,volume,()=>
        {
            if (batch.Volume!=volume || !FillDrinkBottle(batch,vessel,volume,batch.SuggestName(),
                MachineDrive.SealBonus(drive.Quality),()=>
                {
                    if (!ReferenceEquals(slot.childItem,vessel) || !drive.Draw())
                        throw new InvalidOperationException("封口中断");
                })) throw new InvalidOperationException("杯瓶封装失败");
        });
        if (!ok) return "未封装，请检查液体与电池";
        drive.Completed();
        WallPreview.CameraEvent("drink_sealed");
        return "已封装，取走整瓶出售";
    }

    private static long ContainerEmptyValue(GameItem vessel)
    {
        long price = vessel.ReadTagInt(WaterHelper.LIQUID_CONTAINER_BASE_PRICE_TAG);
        if (price > 0) return price;
        if (vessel.identifier == DrinkCupId) return CupPrice;
        if (vessel.identifier == DrinkBottleId) return BottlePrice;
        // A missing native shell price is not evidence of a packaging
        // cost. unitValue may still be the previous *full* drink price.
        return 0;
    }

    private static void ClearSealedWaterFeatures(GameItem vessel)
    {
        while (vessel.FindItemFeatureByCategory("CATEGORY_WATER_PURITY") is { } wf)
            vessel.RemoveItemFeature(wf);
        vessel.RemoveItemFeatureByID(WaterFeatureHelper.WATER_PURITY_INCONCLUSIVE);
        vessel.DisableTag(WaterHelper.STRIP_TESTED_TAG, false);
        if (vessel.IsGameItemType("WATER"))
            vessel.RemoveGameItemType("WATER");
    }

    private static bool FillDrinkBottle(DrinkBatch batch, GameItem vessel, long amount, string name, int bonus, Action commit)
    {
        if (!CanUseDrinkPort(vessel,false) || !PackagingVessel(vessel) ||
            WaterHelper.GetCurrentCapacityUL(vessel)!=0 ||
            amount<=0 || amount>WaterHelper.GetFreeCapacity(vessel) ||
            amount>batch.Volume) return false;
        var before=JsonConvert.SerializeObject(batch);
        var seal=new DrinkSealState {EmptyName=vessel.name, EmptyValue=ContainerEmptyValue(vessel),
            EmptyDescription=vessel.shortDescription ?? "",
            Day=StoreStation.GetDayCounter(),
            OriginalLabel=GeneralHelper.HasCustomName(vessel) ? GeneralHelper.GetCustomName(vessel) : null};
        try
        {
            var serving=batch.FillForSeal(amount,name,bonus)!;
            seal.Serving=serving.CaptureState();
            WriteDrinkSeal(vessel,seal);
            commit?.Invoke();
            return true;
        }
        catch (Exception e)
        {
            RestoreBatch(batch,before);
            RestoreEmptyDrink(vessel,seal);
            log?.Log($"[DRINK_FILL] {e.Message}");
            return false;
        }
    }

    private static void WriteDrinkSeal(GameItem vessel,DrinkSealState seal)
    {
        string json=JsonConvert.SerializeObject(seal);
        vessel.DisableTag(WaterHelper.LIQUID_CONTAINER_TAG,false);
        vessel.ModifyTag(DrinkSeal,t=>t.Enable().SetString(json),false);
        vessel.ModifyTag(MadeDayTag,t=>t.Enable().SetInt(seal.Day),false);
        var drink=ReadDrinkBottle(vessel) ?? throw new InvalidOperationException("Invalid drink seal");
        SyncDrinkProduct(vessel,seal,drink);
    }

    private static void SyncDrinkProduct(GameItem vessel,DrinkSealState seal,FinishedPortion drink)
    {
        ClearSealedWaterFeatures(vessel);
        vessel.SetGameItemType(TypeHelper.BREVAGE);
        vessel.SetValue(checked(seal.EmptyValue+drink.Value));
        // Keep calories in the serving. Native FOOD / calorie tags would also
        // admit this sealed vessel to ordinary grocery buyers and cutting boards.
        vessel.shortDescription="正式灌装";
        ApplyDrinkName(vessel,drink);
        RefreshDrinkLook(vessel,true);
    }

    private static void RestoreEmptyDrink(GameItem vessel,DrinkSealState seal)
    {
        // DisableTag keeps the old JSON in TagState even after unsealing.
        vessel.state.dict.Remove(DrinkSeal);
        vessel.modifiedState?.dict.Remove(DrinkSeal);
#if COOKING_DINER
        dinerSnapshots.Remove(vessel);
#endif
        vessel.DisableTag(MadeDayTag,false);
        if (vessel.IsGameItemType(TypeHelper.BREVAGE))
            vessel.RemoveGameItemType(TypeHelper.BREVAGE);
        vessel.EnableTag(WaterHelper.LIQUID_CONTAINER_TAG,false);
        vessel.SetName(seal.EmptyName);
        if (seal.EmptyDescription!=null) vessel.shortDescription=seal.EmptyDescription;
        ResetDrinkName(vessel);
        if (seal.OriginalLabel!=null) GeneralHelper.SetCustomName(vessel,seal.OriginalLabel);
        WaterFeatureHelper.InitWaterFeature(vessel,false);
        // The native liquid-container tag already contributes the shell to the
        // offer. Only a vessel with no native price needs the saved fallback.
        vessel.SetValue(WaterHelper.GetContainerPrice(vessel)>0 ? 0 : seal.EmptyValue);
        RefreshDrinkLook(vessel,false);
    }

    internal static bool ReopenDrink(DrinkBatch batch,GameItem vessel, Action? commit=null)
    {
        // A factory bottle must be exchanged for a regular shell at the same port.
        if (vessel==null || vessel.identifier==EarthColaId) return false;
        var seal=ReadSeal(vessel);
        if (seal==null || !GeneralHelper.IsItemEffectivelyOwned(vessel) || vessel.unitCount!=1 ||
            WaterHelper.GetCurrentCapacityUL(vessel)!=0) return false;
        string before=JsonConvert.SerializeObject(batch);
        string? currentLabel=GeneralHelper.HasCustomName(vessel) ? GeneralHelper.GetCustomName(vessel) : null;
        try
        {
            if (!batch.AddServing(FinishedPortion.RestoreState(seal.Serving))) return false;
            RestoreEmptyDrink(vessel,seal);
            KeepCupTemperature(vessel,seal.Serving.TemperatureCelsius);
            commit?.Invoke();
            return true;
        }
        catch (Exception e)
        {
            RestoreBatch(batch,before);
            WriteDrinkSeal(vessel,seal);
            ResetDrinkName(vessel);
            if (currentLabel!=null) GeneralHelper.SetCustomName(vessel,currentLabel);
            log?.Log($"[DRINK_REOPEN] {e.Message}");
            return false;
        }
    }

    private static void RestoreBatch(DrinkBatch batch,string snapshot) =>
        JsonConvert.PopulateObject(snapshot,batch,new JsonSerializerSettings {ObjectCreationHandling=ObjectCreationHandling.Replace});

    internal static bool DrinkTransfer(DrinkBatch batch, GameItem vessel, bool intoBatch, long amount, Action? commit=null)
    {
        if (!CanUseDrinkPort(vessel,intoBatch) || amount<=0 || amount>int.MaxValue) return false;
        var snapshot=new NativeVesselSnapshot(vessel);
        if (snapshot.Volume>0 && !IsCookingLiquid(vessel)) return false;
        amount=Math.Min(amount,intoBatch ? Math.Min(batch.Capacity-batch.Volume,snapshot.Volume) :
            Math.Min(batch.Volume,WaterHelper.GetFreeCapacity(vessel)));
        if (amount<=0) return false;
        string before=JsonConvert.SerializeObject(batch);
        using var ownLedger=new KitchenVesselWrite(vessel);
        snapshot.RememberWaterLabel(vessel);
        try
        {
            var account=ReadVessel(vessel,snapshot);
            var current=BottleDegrees(vessel);
            if (intoBatch)
            {
                var removed=WaterHelper.RemoveAndReturn(vessel,(int)amount);
                var parts=removed.Where(p=>p.Value>0).GroupBy(p=>p.Key)
                    .ToDictionary(g=>g.Key,g=>g.Sum(p=>(long)p.Value));
                if (!snapshot.DebitsMatch(vessel,removed) || parts.Values.Sum()!=amount)
                    throw new InvalidOperationException("source changed");
                LiquidPortion? share=null;
                if (account!=null)
                {
                    long oil=parts.GetValueOrDefault(Liquid.LIQUID_FAT);
                    long sourceOil=snapshot.Parts.Where((_,i)=>Liquid.Liquids[i].identifier==Liquid.LIQUID_FAT).Sum();
                    share=account.DrinkShare(amount,sourceOil,oil,snapshot.Temperature);
                    account.Consume(amount,share.Tastes,share.Contents);
                }
                if (!batch.Receive(parts,current,share))
                    throw new InvalidOperationException("unsupported liquid");
                KeepCupTemperature(vessel,current);
            }
            else
            {
                if (account==null)
                {
                    var parts=snapshot.Parts.Select((n,i)=>new KeyValuePair<string,int>(Liquid.Liquids[i].identifier,n))
                        .Where(p=>p.Value>0).ToDictionary(p=>p.Key,p=>p.Value);
                    var longParts=parts.ToDictionary(p=>p.Key,p=>(long)p.Value);
                    account=new VesselState {Volume=snapshot.Volume,Tastes=NativeLiquidProfiles.Tastes(parts),
                        Cost=DrinkBatch.RawWaterCost(longParts)};
                    DrinkBatch.AddRawProperties(account.Material,longParts);
                }
                var liquid=batch.Withdraw(amount)!;
                var add=new Dictionary<string,long>(liquid.NativeSolutes);
                add["water"]=liquid.WaterMicroliters-add.Values.Sum();
                add["fat"]=liquid.OilMicroliters;
                foreach (var p in add)
                    if (p.Value>0) WaterHelper.AddLiquid(vessel,p.Key,checked((int)p.Value));
                var after=WaterHelper.GetLiquidParts(vessel);
                if (WaterHelper.GetCurrentCapacityUL(vessel)!=snapshot.Volume+amount ||
                    after.Length!=snapshot.Parts.Length ||
                    after.Where((n,i)=>(long)n-snapshot.Parts[i]!=add.GetValueOrDefault(Liquid.Liquids[i].identifier)).Any())
                    throw new InvalidOperationException("destination changed");
                var limits=DrinkTemperatureLimits(vessel);
                double t=(current*snapshot.Volume+liquid.MixedTemperatureCelsius*amount)/(snapshot.Volume+amount);
                if (vessel.identifier==DrinkCupId)
                    t=CupTemperature(current,snapshot.Volume,liquid.MixedTemperatureCelsius,amount);
                else if (vessel.IsTag(TemperedTag))
                    t=TemperPhysics.Receive(current,snapshot.Volume,liquid.MixedTemperatureCelsius,amount);
                t=Math.Clamp(t,limits.Min,limits.Max);
                vessel.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG,tag=>tag.Enable().SetDouble(t),false);
                RefreshFilledWaterLabel(vessel);
                account.Receive(liquid);
            }
            SaveVessel(vessel,account);
            RefreshDrinkLook(vessel,WaterHelper.GetCurrentCapacityUL(vessel)>0);
            commit?.Invoke();
            return true;
        }
        catch(Exception e)
        {
            RestoreBatch(batch,before);
            snapshot.Restore(vessel);
            log?.Log($"[DRINK_TRANSFER] {e.Message}");
            return false;
        }
    }
}
#endif
