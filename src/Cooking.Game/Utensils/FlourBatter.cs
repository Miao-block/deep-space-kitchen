using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string FlourId = PreparationRules.FlourId;
    private const string BatterTag = ModEntry.Id + ".batter.v1";
    private const int BatterWater = PreparationRules.BatterWater;
    private const string FlourHint = "把单份面粉拖到装有至少 50 mL 清水的搪瓷碗上，调成面糊后再下锅。";
    private static readonly string[] BatterTags = { "糊状", "淀粉", "加工品" };
    internal static bool IsBatter(GameItem item) => item.identifier == FlourId && item.IsTag(BatterTag);
    private static bool IsDryFlour(GameItem item) => item.identifier == FlourId && !IsBatter(item) ||
        item.identifier is "cooking_dough_wheat_flour" or "cooking_dough_rice_flour" or "cooking_dough_starch"
            or "cooking_dough_corn_flour" or "cooking_dough_corn_starch";
    private static string FlourUse(GameItem item) => item.identifier==FlourId?FlourHint:"打开白案，将粉和水拖到工作面，拌匀取出后再下锅。";

    internal static bool NonSolid(GameItem item)
    {
#if COOKING_WALL
        if (item.identifier=="cooking_earth_egg" && item.IsTag(EggFoamTag)) return true;
#endif
        if (item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) || IsDryFlour(item) ||
            item.identifier is "cooking_dough_alkali" or "cooking_dough_soda" or "cooking_dough_gluten") return true;
        var tags = PantryFoods.TryGetValue(item.identifier, out var custom)
            ? custom.Tags : NativeFoodProfiles.Tags(item, false);
        return PreparationRules.NonSolid(item.identifier,tags);
    }

    private static void BindFlour(GameItem item)
    {
        void Refresh(GameItem lot)
        {
            lot.canUseOutsideCombat = true;
            if (IsBatter(lot)) lot.SetName("合成面糊");
            lot.shortDescription = IsBatter(lot) ? "已用 50 mL 水调匀，直接拖入锅中。" : FlourHint;
        }
        Refresh(item);
        item.onLoaded += Refresh;
    }

    private static bool CanMixBatter(GameItem flour, GameItem bowl)
    {
#if COOKING_WALL
        if(DoughInBowl(bowl)) return false;
#endif
        if (flour.identifier!=FlourId || !IsDryFlour(flour) || flour.unitCount != 1 || !IsFood(flour) || flour.IsTag(RecoveredTag) ||
            !AvailableForMixing(flour) || !AvailableForMixing(bowl) || bowl.unitCount != 1 ||
            !bowl.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) || bowl.IsTag(WasteSample)) return false;
        long volume = WaterHelper.GetCurrentCapacityUL(bowl);
        long water = bowl.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_WATER));
        return volume >= BatterWater && water*2 > volume &&
            bowl.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_FAT)) == 0 && IsCookingLiquid(bowl);
    }

    private static void BindBatterBowl(GameItem bowl)
    {
        var may = bowl.mayItemTargetThisFunc;
        var can = bowl.canItemTargetThisFunc;
        var act = bowl.onItemTargetThisFunc;
        bowl.mayItemTargetThisFunc = (src,dst) => src.identifier == FlourId ? CanMixBatter(src,dst) : may(src,dst);
        bowl.canItemTargetThisFunc = (src,dst) => src.identifier == FlourId ? CanMixBatter(src,dst) : can(src,dst);
        bowl.onItemTargetThisFunc = (src,dst) =>
        {
            if (src.identifier != FlourId) act(src,dst);
            else if (CanMixBatter(src,dst)) MixBatter(src,dst);
        };
    }

    // Keep dissolved components, flavour and temperature with this exact portion.
    // A failed debit or a rejected drop leaves the water in its original owner.
    private static void MixBatter(GameItem flour, GameItem bowl)
    {
        var snapshot = new NativeVesselSnapshot(bowl);
#if COOKING_WALL || VESSEL_TEST
        using var writer = new KitchenVesselWrite(bowl);
        snapshot.RememberWaterLabel(bowl);
#endif
        var saved = ReadVessel(bowl,snapshot);
        var mixture = new Pan(PanKind.Wok);
        bool committed = false;
        try
        {
            var removed = WaterHelper.RemoveAndReturn(bowl,BatterWater);
            if (WaterHelper.GetCurrentCapacityUL(bowl) != snapshot.Volume - BatterWater ||
                !snapshot.DebitsMatch(bowl,removed) ||
                !ReceiveFromVessel(bowl,mixture,snapshot,snapshot.Temperature,saved,removed,BatterWater,0)) return;
            string state = JsonConvert.SerializeObject(mixture.CaptureState());
            flour.ModifyTag(BatterTag,t=>t.Enable().SetString(state),false);
            committed = true;
            flour.SetName("合成面糊");
            flour.shortDescription = "已用 50 mL 水调匀，直接拖入锅中。";
        }
        finally { if (!committed) snapshot.Restore(bowl); }
    }
}
