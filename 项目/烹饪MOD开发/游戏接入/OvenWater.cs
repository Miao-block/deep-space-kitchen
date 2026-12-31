#if COOKING_WALL
using Newtonsoft.Json.Linq;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static partial class Oven
    {
        internal static int BathWater=>State.BathWater;
        internal static bool BathRaised=>State.BathRaised;
        internal static string BathInfo=>BathWater>0?
            $"{(BathRaised?"水浴":"外盘已降")} {BathWater/1000m:0.###} mL · {State.BathTemperature:0}°C":"";
        internal static string ToggleBath()=>Change(s=>
        {
            if(!s.Open||s.Running)return "请先开门";
            if(s.Tray==null||s.BathWater<=0)return "放好烤料后，沿外盘加水";
            s.BathRaised=!s.BathRaised;
            return "";
        });
    }

    private static Dictionary<string,int> WaterParts(int[] parts)=>parts
        .Select((n,k)=>(id:Liquid.Liquids[k].identifier,n))
        .Where(x=>x.n>0).ToDictionary(x=>x.id,x=>x.n);

    // Plain water can already have a ledger after a native bottle transfer.
    // Compare its actual constituents instead of treating any bottle as water.
    private static VesselState WaterState(int[] parts,decimal? cost=null)
    {
        var values=WaterParts(parts);
        var raw=RawLiquid(values);
        var result=new VesselState{Cost=cost??raw.Cost,Material=raw.Material,Tastes=NativeLiquidProfiles.Tastes(values)};
        if(cost!=null)result.Material.DrinkWeights[DrinkBatch.WaterCostKey]=result.Cost;
        return result;
    }

    private static bool PlainBottle(GameItem item,NativeVesselSnapshot before,out decimal cost)
    {
        cost=0;
        if(item.IsTag(WineHelper.WINE_CONTAINER_TAG)||item.IsTag(DrinkSeal)||
            before.Parts.Any(n=>n<0)||before.Parts.Sum(n=>(long)n)!=before.Volume)return false;
        if(before.Volume>0 && !OvenCycle.PlainWater(WaterParts(before.Parts)))return false;
        if(string.IsNullOrEmpty(item.ReadTagString(VesselStateTag)))
        {
            cost=WaterState(before.Parts).Cost;
            return true;
        }
        var known=ReadVessel(item,before);
        // The tray can mix two grades of water. Its remaining value is
        // their paid share, not a fresh quote for the resulting purity.
        if(known==null || known.Cost<0 || known.Cost>OvenCycle.WaterLimit(before.Volume) ||
            known.Material.DrinkWeights.GetValueOrDefault(DrinkBatch.WaterCostKey)!=known.Cost)return false;
        cost=known.Cost;
        var raw=WaterState(before.Parts,cost);
        return known.Calories==0 && !known.Irradiated &&
            known.Processing.Length==0 && known.Sources.Length==0 && known.Effects.Count==0 && known.Tags.Count==0 &&
            known.Tastes.Count==raw.Tastes.Count && known.Tastes.All(t=>t.Value==raw.Tastes.GetValueOrDefault(t.Key)) &&
            JToken.DeepEquals(JToken.FromObject(known.Material),JToken.FromObject(raw.Material));
    }

    internal static partial class Oven
    {
        private static string Plan(OvenCycle s,GameItem item,NativeVesselSnapshot before,
            out int amount,out decimal cost)
        {
            amount=0;cost=0;
            if(!s.Open||s.Running)return "开门后才能取水或加水";
            if(!Available(item)||item.unitCount!=1||item.parentInventory!.IsRemoveLocked()||
                !item.parentInventory.childItems.Contains(item))return "水瓶不可取用";
            if(BottleBase(item)==null || !item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)||
                !PlainBottle(item,before,out cost))return "外盘只接原水或空水瓶";
            if(before.Volume==0)
            {
                if(s.BathWater<=0)return "外盘无水";
                amount=-(int)Math.Min(s.BathWater,Math.Max(0,WaterHelper.GetFreeCapacity(item)));
                return amount<0?"":"瓶内没有余量";
            }
            if(s.Tray==null)return "先放入烤料";
            amount=(int)Math.Min(before.Volume,OvenCycle.BathCapacity-s.BathWater);
            return amount>0?"":"外盘已满 · 0 mL";
        }

        internal static string PreviewBath(GameItem item)
        {
            var state=State;
            if(broken)return "烤箱记录异常";
            var reason=Plan(state,item,new NativeVesselSnapshot(item),out int amount,out _);
            return reason!=""?reason:amount<0?$"取回 {-amount/1000m:0.###} mL":$"水浴 +{amount/1000m:0.###} mL";
        }

        internal static string TransferBath(GameItem item)
        {
            NativeVesselSnapshot? pending=null;
            try
            {
                string message=Change(s=>
                {
                    var before=new NativeVesselSnapshot(item);
                    string reason=Plan(s,item,before,out int amount,out decimal cost);
                    if(reason!="")return reason;
                    using var scope=new KitchenVesselWrite(item);
                    before.RememberWaterLabel(item);
                    pending=before;
                    if(amount>0)
                    {
                        decimal debit=OvenCycle.WaterDebit(cost,before.Volume,amount);
                        var parts=WaterHelper.RemoveAndReturn(item,amount);
                        if(!before.DebitsMatch(item,parts)||parts.Sum(p=>(long)p.Value)!=amount||
                            !s.FillBath(parts.Where(p=>p.Value>0).ToDictionary(p=>p.Key,p=>p.Value),before.Temperature,debit))
                            return "水量不符，已退回";
                        cost-=debit;
                    }
                    else
                    {
                        double temp=s.BathTemperature;
                        if(s.TakeBath(-amount,out cost) is not {} parts)return "无法取出";
                        foreach(var p in parts)if(p.Value>0)WaterHelper.AddLiquid(item,p.Key,p.Value);
                        var actual=WaterHelper.GetLiquidParts(item);
                        for(int i=0;i<actual.Length;i++)
                            if(actual[i]!=parts.GetValueOrDefault(Liquid.Liquids[i].identifier))return "取水不完整，已退回";
                        item.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG,t=>t.Enable().SetDouble(temp),false);
                    }
                    if(WaterHelper.GetCurrentCapacityUL(item)!=before.Volume-amount)return "水量不符，已退回";
                    RefreshFilledWaterLabel(item);
                    SaveVessel(item,before.Volume==amount?null:WaterState(WaterHelper.GetLiquidParts(item),cost));
                    return "";
                });
                if(message=="")pending=null;
                return message;
            }
            catch(Exception ex)
            {
                log?.Log($"[Cooking oven water] {ex.Message}");
                return "没能转水";
            }
            finally{pending?.Restore(item);}
        }
    }
}
#endif
