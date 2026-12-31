#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;
internal static partial class CookingGameplay
{
    private static VesselState? StarterState(GameItem item)
    {
        if(item==null || !item.IsTag(VesselStateTag) || !item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))return null;
        var snapshot=new NativeVesselSnapshot(item);
        if(snapshot.Volume<=0)return null;
        var saved=ReadVessel(item,snapshot);
        return saved?.Tags.GetValueOrDefault(StarterBroth.Pending)>0?saved:null;
    }
    private static string StarterHint(VesselState state)
    {
        bool risk=state.Tags.Any(t=>t.Value>0 && Soup.IsRiskTag(t.Key)) || state.Effects.GetValueOrDefault("有毒")>0 ||
            state.Material.ForeignTrace || state.NativeParts?.Select((v,i)=>(v,i)).Any(p=>p.v>0 &&
                NativeLiquidProfiles.All.TryGetValue(Liquid.Liquids[p.i].identifier,out var liquid) &&
                liquid.Category is "危险" or "工业")==true;
        return $"{StarterBroth.Name(state.Tags)} · {state.Volume/1000m:0.###} mL。整份回锅，占一个调料位；使用后不能再留底。" +
            (risk?" 含危险成分或变质料。":"");
    }
    // Both the tablet and bulk sales call CanSellThisItem. Only restore a liquid
    // record when its persisted tags could actually include a pending starter.
    private static bool PendingStarter(GameItem item)
    {
        if(item==null || !item.IsTag(VesselStateTag))return false;
        var record=item.ReadTagString(VesselStateTag);
        return !string.IsNullOrEmpty(record) &&
            (record.IndexOf(StarterBroth.Pending,StringComparison.Ordinal)>=0 || record.IndexOf("\\u",StringComparison.Ordinal)>=0) &&
            StarterState(item)!=null;
    }
    [HarmonyLib.HarmonyPatch(typeof(PlayerStore),"CanSellThisItem",new[]{typeof(GameItem),typeof(bool)})]
    private static class KeepStarterOutOfBatch
    {
        private static bool Prefix(GameItem __0,ref bool __result)
        {
            if(!PendingStarter(__0))return true;
            __result=false;
            return false;
        }
    }
    [HarmonyLib.HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.SellItemFromTable))]
    private static class KeepStarterForCooking
    {
        private static bool Prefix(PlayerStore __instance)=>!PendingStarter(__instance.currentNegociatedItem);
    }
    private static bool StarterGesture() =>
#if COOKING_DISABLE_STARTER
        false;
#else
        Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
}
#endif
