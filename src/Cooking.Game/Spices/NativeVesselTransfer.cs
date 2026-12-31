#if (COOKING_WALL || VESSEL_TEST)
using ProbablyStolenCooking.Core;
#if COOKING_WALL
using HarmonyLib;
using System.Reflection;
#endif

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // The kitchen already stages its own writes, including the native rollback.
    // Observe only external operations. Never interfere with the vanilla pour or
    // its permission checks, water features, prices, temperatures and filters.
    [ThreadStatic] private static GameItem? kitchenVessel;
    private readonly struct KitchenVesselWrite : IDisposable
    {
        private readonly GameItem? previous;
        internal KitchenVesselWrite(GameItem item) { previous=kitchenVessel; kitchenVessel=item; }
        public void Dispose() => kitchenVessel=previous;
    }

    // AddLiquid updates the actual feature for each component, not the public
    // label. Only a completed kitchen fill starts a fresh, untested batch.
    // Never relabel native bottle transfers or the source of a partial pour.
    static partial void RefreshFilledWaterLabel(GameItem vessel)
    {
        if (vessel.IsTag(WineHelper.WINE_CONTAINER_TAG)) return;
        vessel.DisableTag(WaterHelper.STRIP_TESTED_TAG, false);
        WaterFeatureHelper.InitWaterFeature(vessel, false);
    }

    private sealed partial class NativeVesselSnapshot
    {
        // EmptyContainer followed by per-component AddLiquid cannot recover
        // the previous bottle's advertised quality, test result or value.
        // Only actual writes need this snapshot; sprite/ledger reads do not.
        private int? advertised;
        private long price;
        private bool exposed, tested, matched;

        internal void RememberWaterLabel(GameItem vessel)
        {
            if (vessel.IsTag(WineHelper.WINE_CONTAINER_TAG)) return;
            var feature = WaterFeatureHelper.GetWaterFeature(vessel);
            advertised = feature.customIntValue1;
            price = vessel.unitValue;
            exposed = feature.IsExposed();
            matched = feature.isFeatureMatch;
            tested = vessel.IsTag(WaterHelper.STRIP_TESTED_TAG);
        }

        private void RestoreWaterLabel(GameItem vessel)
        {
            if (advertised is not int prior) return;
            WaterFeatureHelper.InitWaterFeature(vessel, false);
            WaterFeatureHelper.SetPresumedPurity(vessel, prior);
            var feature = WaterFeatureHelper.GetWaterFeature(vessel);
            feature.isFeatureMatch = matched;
            feature.SetExposed(exposed);
            if (tested) vessel.EnableTag(WaterHelper.STRIP_TESTED_TAG, false);
            else vessel.DisableTag(WaterHelper.STRIP_TESTED_TAG, false);
            vessel.unitValue = price;
        }
    }

    private enum VesselChange { Add, Remove, Transfer, Transform }

#if COOKING_WALL
    [HarmonyPatch]
    private static class ObserveNativeVessel
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var method in new[]{"AddWater","AddLiquid","Remove","RemoveAndReturn","EmptyContainer",
                "PurifyToBaseWater","OnWaterPurificationTabletAdded2","OnUVUsed","RemoveContaminantFromContainer"})
                yield return AccessTools.Method(typeof(WaterHelper),method);
        }

        private static void Prefix(MethodBase __originalMethod, GameItem __0, out NativeVesselChange? __state)
        {
            var kind=__originalMethod.Name switch
            {
                "AddWater" or "AddLiquid" => VesselChange.Add,
                "Remove" or "RemoveAndReturn" or "EmptyContainer" => VesselChange.Remove,
                _ => VesselChange.Transform
            };
            __state=NativeVesselChange.Begin(kind,__0);
        }
        private static void Finalizer(NativeVesselChange? __state, Exception? __exception) =>
            __state?.End(__exception!=null);
    }

    [HarmonyPatch(typeof(WaterHelper),nameof(WaterHelper.TransferLiquid))]
    private static class ObserveNativeTransfer
    {
        private static bool Prefix(GameItem __0, GameItem __1, out NativeVesselChange? __state)
        {
            // GameItem.Target runs the bottle's native pour before the bowl's
            // handler. A rinse drains directly and must never also fill the bowl.
            __state=null;
            if(OwnsRinse(__0,__1))return false;
            __state=NativeVesselChange.Begin(VesselChange.Transfer,__0,__1);
            return true;
        }

        private static void Finalizer(NativeVesselChange? __state, Exception? __exception) =>
            __state?.End(__exception!=null);
    }
#endif

    private sealed class NativeVesselChange
    {
        private sealed class Side
        {
            internal readonly GameItem Item;
            internal readonly int[] Parts;
            internal readonly string Original;
            internal readonly VesselState? Account;
            internal readonly double Temperature;
            internal Side(GameItem item,string metadata)
            {
                Item=item;
                Original=metadata;
                var before=new NativeVesselSnapshot(item);
                Parts=before.Parts;
                Temperature=before.Temperature;
                var known=metadata.Length==0 ? null : ReadVessel(item,before);
                // An old save with just a volume cannot prove the source of
                // a subsequent native transfer. Do not credit that lot twice.
                Account=known?.NativeParts==null ? null : known;
            }
            internal int[] Current() => WaterHelper.GetLiquidParts(Item);
            internal bool StillOurs() => Original==Item.ReadTagString(VesselStateTag) ||
                (WaterHelper.GetCurrentCapacityUL(Item)==0 && Item.ReadTagString(VesselStateTag)=="");
            internal void Retire()
            {
                if (Original.Length!=0 && Original==Item.ReadTagString(VesselStateTag))
                    SaveVessel(Item,null);
            }
        }

        [ThreadStatic] private static NativeVesselChange? current;
        private readonly NativeVesselChange? outer;
        private readonly Side source;
        private readonly Side? target;
        private readonly VesselChange kind;
        private readonly GameItem? filter;
        private readonly int mesh, durability;
        private bool conflict,ended;

        private NativeVesselChange(VesselChange operation, Side first, Side? second)
        {
            kind=operation;source=first;target=second;
            filter=second==null ? null : WaterHelper.GetFilterItem(second.Item);
            if (filter!=null && filter.identifier!="uv_filter" && filter.IsTag("WATER_FILTER"))
            {
                mesh=filter.ReadTagInt("FILTER_SIZE_TAG");
                durability=DurabilityHelper.GetRealDurability(filter);
            }
            outer=current;current=this;
        }

        private bool Touches(GameItem? v) => v!=null &&
            (ReferenceEquals(source.Item,v)||ReferenceEquals(target?.Item,v));

        internal static NativeVesselChange? Begin(VesselChange kind, GameItem a, GameItem? b=null)
        {
            if(a==null || ReferenceEquals(a,b) || ReferenceEquals(a,kitchenVessel) ||
                (b!=null && ReferenceEquals(b,kitchenVessel))) return null;
            try
            {
                bool nested=false;
                for(var op=current;op!=null;op=op.outer)
                    if(op.Touches(a)||op.Touches(b)) { op.conflict=true; nested=true; }
                string left=a.ReadTagString(VesselStateTag),right=b?.ReadTagString(VesselStateTag)??"";
                if(left.Length==0 && right.Length==0)
                {
#if COOKING_WALL
                    // Capture a real coffee base before a filter removes the grounds
                    // or a small cup rounds individual native solutes to whole µL.
                    if(kind!=VesselChange.Transfer || b==null ||
                        a.ReadTagInt(Liquid.GetCurrentPartFromId("coffee_mush"))<=0) return null;
#else
                    return null;
#endif
                }
                return new NativeVesselChange(kind,new Side(a,left),b==null?null:new Side(b,right)){conflict=nested};
            }
            catch(Exception e)
            {
                log?.Log($"[COOKING_NATIVE_LIQUID_READ] {e.Message}");
                return null;
            }
        }

        internal void End(bool failed)
        {
            if(ended) return;
            ended=true;
            try
            {
                var now=source.Current();
                var other=target?.Current();
                bool unchanged=now.SequenceEqual(source.Parts)&&(target==null||other!.SequenceEqual(target.Parts));
                // Preserve even a legacy record verbatim on a refused or failed no-op.
                if(unchanged&&!conflict)return;
                if(failed||conflict||!source.StillOurs()||(target!=null&&!target.StillOurs())||
                    !TryCommit(now,other))
                    Invalidate();
            }
            catch(Exception e)
            {
                Invalidate();
                log?.Log($"[COOKING_NATIVE_LIQUID_SYNC] {e.Message}");
            }
            finally { current=outer; }
        }

        private void Invalidate()
        {
            // Never rewind a vanilla filter, inventory action or completed debit.
            // Only retire the pre-event records if the result is ambiguous.
            Clear(source); if(target!=null)Clear(target);
            static void Clear(Side side)
            {
                try { side.Retire(); }
                catch(Exception e) { log?.Log($"[COOKING_NATIVE_LIQUID_CLEAR] {e.Message}"); }
            }
        }

        private static int[]? Delta(int[] more,int[] less)
        {
            if(more.Length!=less.Length) return null;
            var amounts=new int[more.Length];
            for(int i=0;i<amounts.Length;i++)
            {
                if(more[i]<less[i]||less[i]<0)return null;
                amounts[i]=more[i]-less[i];
                if(amounts[i]>0&&!NativeLiquidProfiles.All.ContainsKey(Liquid.Liquids[i].identifier))return null;
            }
            return amounts;
        }

        private static VesselState Raw(int[] parts,bool drink=false)
        {
            var ids=parts.Select((n,i)=>new KeyValuePair<string,int>(Liquid.Liquids[i].identifier,n)).Where(x=>x.Value>0).ToArray();
            var state = new VesselState{Volume=parts.Sum(),NativeParts=parts,Tastes=NativeLiquidProfiles.Tastes(ids),
                Material=drink ? new MaterialState() : NativeOilMaterial(ids.Where(x=>x.Key==Liquid.LIQUID_FAT).Sum(x=>x.Value))};
#if COOKING_WALL
            var raw=ids.ToDictionary(p=>p.Key,p=>(long)p.Value);
            DrinkBatch.AddRawProperties(state.Material,raw);
            state.Cost=DrinkBatch.RawWaterCost(raw);
#endif
            return state;
        }

        private static LiquidPortion Slice(VesselState state,int amount,int[] parts,double temperature)
        {
            var fraction=(decimal)amount/state.Volume;
            int oil=parts.Where((_,i)=>Liquid.Liquids[i].identifier==Liquid.LIQUID_FAT).Sum();
            int sourceOil=state.NativeParts!.Where((_,i)=>Liquid.Liquids[i].identifier==Liquid.LIQUID_FAT).Sum();
#if COOKING_WALL
            if(state.Material.DrinkWeights.GetValueOrDefault(DrinkBatch.MainKey)>0 &&
                !Soup.IsSoup(state.Volume-sourceOil,state.Material,state.Tags))
                return state.DrinkShare(amount,sourceOil,oil,temperature);
#endif
            var content=state.ShareLiquid(state.Volume-sourceOil,sourceOil,amount-oil,oil);
            var tastes=state.TasteShare(content,fraction);
            if(amount<state.Volume && !Soup.IsSoup(state.Volume-sourceOil, state.Material, state.Tags) &&
                state.Material.DustUnits == 0 && state.Material.AddedSaltUnits == 0 && state.Material.OilCost == 0)
            {
                // Keep fractional tails at the source. Repeated splits of a
                // nonterminating decimal can otherwise change floor(price) by one.
                static decimal Down(decimal n) => n>=10000000000000000m ? n : decimal.Truncate(n*1000000000000m)/1000000000000m;
                static Dictionary<string,decimal> Whole(IReadOnlyDictionary<string,decimal> d) =>
                    d.ToDictionary(p=>p.Key,p=>Down(p.Value));
                content=new PortionContents(Whole(content.Tags),Whole(content.Effects),Down(content.Cost),content.Calories,
                    content.Sources,content.WasIrradiated,content.ProcessingHistory,content.Material.Map(Down));
                tastes=Whole(tastes);
            }
            return new LiquidPortion(amount-oil,oil,temperature,temperature,tastes,content);
        }

        // Check the measured settlement without spending the cartridge twice.
        private bool MatchesFilter(int[] removed,int[] received)
        {
            if (filter==null) return removed.SequenceEqual(received);
            if (filter.identifier=="uv_filter")
                return removed.Select((n,i)=>Liquid.Liquids[i].identifier is "microbe" or "catalytic_culture" ? 0 : n)
                    .SequenceEqual(received);
            int remaining=durability;
            for (int i=0;i<removed.Length;i++)
            {
                int amount=removed[i];
                var liquid=Liquid.Liquids[i];
                if (amount>0 && remaining>0 && liquid.identifier!="microbe" && liquid.particleSize>=mesh &&
                    liquid.filterVolumeRemoved>0)
                {
                    int floor=(int)(amount*liquid.filterMinimumPurity);
                    int steps=Math.Min(10000,(int)Math.Ceiling((amount-floor)/(double)liquid.filterVolumeRemoved));
                    if (liquid.filterDurabilityUsage>0)
                        steps=Math.Min(steps,(int)Math.Ceiling(remaining/(double)liquid.filterDurabilityUsage));
                    remaining=(int)Math.Max(0L,remaining-(long)steps*liquid.filterDurabilityUsage);
                    amount=(int)Math.Max(floor,amount-(long)steps*liquid.filterVolumeRemoved);
                }
                if (amount!=received[i]) return false;
            }
            return remaining==DurabilityHelper.GetRealDurability(filter);
        }

        private bool TryCommit(int[] now,int[]? other)
        {
            var account=source.Account;
#if COOKING_WALL
            if(account==null && source.Original.Length==0 && kind==VesselChange.Transfer &&
                source.Parts.Where((n,i)=>n>0 && Liquid.Liquids[i].identifier=="coffee_mush").Any())
                account=Raw(source.Parts,drink:true);
#endif
            if(account==null && target?.Account==null)return false;
            if(kind==VesselChange.Add)
            {
                var added=Delta(now,source.Parts);
                if(added==null||account==null)return false;
                account.Receive(Slice(Raw(added),added.Sum(),added,source.Temperature));
                SaveVessel(source.Item,account);
                return true;
            }
            if(kind==VesselChange.Transform)return false;
            var removed=Delta(source.Parts,now);
            if(removed==null)return false;
            int debit=removed.Sum();
            if(debit<=0||!WaterHelper.SplitProportionally(source.Parts,debit).SequenceEqual(removed))return false;
            var moved=account==null ? null : Slice(account,debit,removed,source.Temperature);
            VesselState? dest=null;
            if(target!=null)
            {
                var received=Delta(other!,target.Parts);
                if(received==null||received.Where((n,i)=>n>removed[i]).Any())return false;
                int credit=received.Sum();
                if (!MatchesFilter(removed,received)) return false;
                if(credit>0)
                {
                    dest=target.Account??Raw(target.Parts);
                    // Charged for everything lost by source, credited only for
                    // what actually reached the destination after a native filter.
                    var origin=account??Raw(removed);
                    var withdrawn=moved??Slice(origin,debit,removed,source.Temperature);
                    var deposited=withdrawn;
                    if (credit!=debit)
                    {
                        var share=Slice(origin,credit,received,source.Temperature);
                        static Dictionary<string,int> Amounts(int[] parts) => parts.Select((v,i)=>(v,i))
                            .Where(p=>p.v>0).ToDictionary(p=>Liquid.Liquids[p.i].identifier,p=>p.v);
                        var tastes=FilteredTransfer.CreditTastes(withdrawn.Tastes,withdrawn.Contents.Material,
                            Amounts(removed),Amounts(received),share.Contents.Material);
                        deposited=new LiquidPortion(share.WaterMicroliters,share.OilMicroliters,
                            source.Temperature,source.Temperature,tastes,share.Contents);
                    }
                    dest.Receive(deposited);
                }
            }
            if(account!=null)
            {
                account.Consume(debit,moved!.Tastes,moved.Contents);
                SaveVessel(source.Item,account);
            }
            else source.Retire();
            if(dest!=null && !conflict && target!=null)
            {
#if COOKING_WALL
                KeepCupTemperature(source.Item,source.Temperature);
                // Native transfers mix one solute at a time. A missing tag is
                // read as 0°C there, while the kitchen uses ambient temperature.
                long before=target.Parts.Sum(), added=dest.Volume-before;
                double degrees=(target.Temperature*before+source.Temperature*added)/dest.Volume;
                if(target.Item.identifier==DrinkCupId)
                {
                    var limits=DrinkTemperatureLimits(target.Item);
                    degrees=Math.Clamp(CupTemperature(target.Temperature,before,source.Temperature,added),limits.Min,limits.Max);
                }
                target.Item.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG,
                    tag=>tag.Enable().SetDouble(degrees),false);
#endif
                SaveVessel(target.Item,dest);
            }
            return !conflict;
        }
    }
}
#endif
