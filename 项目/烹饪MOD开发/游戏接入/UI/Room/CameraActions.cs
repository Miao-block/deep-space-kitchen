#if COOKING_WALL
using HarmonyLib;
using System.Reflection;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    [HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.OpenShutter))]
    private static class CameraMorning
    {
        private static void Postfix() => CameraEvent("hello");
    }

    [HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.EndDay))]
    private static class CameraClosing
    {
        private static void Prefix() => CameraEvent("night");
    }

    // Observe only accepted operations. In particular, a salt jar invokes
    // TryDrop recursively with the actual dose, and only that dose gets a line.
    [HarmonyPatch]
    private static class CameraInteraction
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var name in new[]{"Mount","TryDrop","Stir","SetHeat",
                "TryTakeLid","TryUseLadle","TryPourOut","TryTransferIngredient"})
                yield return AccessTools.Method(typeof(CookingGameplay),name);
        }

        private static void Prefix(MethodBase __originalMethod, GameItem __0, out Pan? __state)
        {
            __state=null;
            if (__originalMethod.Name=="TryDrop" && ready && wall.Has(Fixture.Camera) &&
                CookingGameplay.TryGetPan(__0,out var before)) __state=before;
        }

        private static void Postfix(MethodBase __originalMethod, bool __result, object[] __args, Pan? __state)
        {
            if (!__result || !ready || !wall.Has(Fixture.Camera)) return;
            var name=__originalMethod.Name;
            var wok=(GameItem)__args[name=="Mount"?1:0];
            // UnmountAt restores the old heat during a failed grid placement.
            // That write is not a user action and must not reset the pot's age.
            if (name=="SetHeat" && ReferenceEquals(wok,cameraLifting)) return;
            CameraTouched(wok);
            if (name=="TryTransferIngredient") CameraTouched((GameItem)__args[3]);
            if (name=="Mount") TryCameraEvent("mount",wok);
            if (name=="Stir") TryCameraEvent((bool)__args[1]?"reverse":"stir",wok);
            if (name!="TryDrop" || __state==null || !CookingGameplay.TryGetPan(wok,out var after)) return;
            var item=(GameItem)__args[1];
            // The inner TryDrop has already reacted to the dose. The jar
            // itself could otherwise replace a specific line with "salt".
            if (CookingGameplay.CameraJar(item)) return;
            if (CookingGameplay.IsWok(item)) CameraTouched(item);
            string? key=CameraIngredient(item,__state,after);
            if (key!=null) TryCameraEvent(key,wok);
        }
    }

    [ThreadStatic] private static GameItem? cameraLifting;

    [HarmonyPatch(typeof(CookingGameplay),"UnmountAt")]
    private static class CameraUnmount
    {
        private static void Prefix(GameItem __1, out GameItem? __state)
        {
            __state=cameraLifting;
            cameraLifting=__1;
        }
        private static void Postfix(bool __result, GameItem __1)
        {
            if (__result) CameraTouched(__1);
        }
        private static void Finalizer(GameItem? __state) => cameraLifting=__state;
    }

    // These operations return a message through an out parameter. Don't bind
    // __args here: a stale argument array can overwrite the caller's message.
    [HarmonyPatch(typeof(CookingGameplay),nameof(CookingGameplay.TryRecover))]
    private static class CameraRecovery
    {
        private static void Postfix(bool __result, GameItem __0)
        {
            if (__result && ready && wall.Has(Fixture.Camera)) CameraTouched(__0);
        }
    }

    [HarmonyPatch(typeof(CookingGameplay),nameof(CookingGameplay.TryFinish))]
    private static class CameraServing
    {
        private static void Postfix(bool __result, GameItem __0, bool __1)
        {
            if (!__result || !ready || !wall.Has(Fixture.Camera)) return;
            CameraTouched(__0);
            TryCameraEvent(__1 ? "bagged" : "served",__0);
        }
    }

    private static string? CameraIngredient(GameItem item,Pan before,Pan after)
    {
        if (item.identifier=="cooking_dough_piece" || CookingGameplay.IsFinishedFood(item))
        {
            if (after.SolidAmount*100000m+after.LiquidMicroliters>after.LiquidCapacityMicroliters)
                return "dough_universe";
            return item.identifier=="cooking_dough_piece"?"dough_drop":"return";
        }
        if (item.identifier is "cooking_radioactive_salt" or "cooking_volatile_salt") return "radio";
        if (item.identifier is "dream_dust" or "nightmare_dust") return "dust";
        if (item.identifier=="processed_meat") return "peat";
        if (after.LooseItems.Count>before.LooseItems.Count)
        {
            // A trace describes taste, not shape. Printer feedstock can leave
            // the same trace as an empty water or cooking-oil bottle.
            var trace=after.LooseItems.FirstOrDefault(pair=>!before.LooseItems.ContainsKey(pair.Key)).Value;
            if (trace!="塑料味") return "junk";
            return item.identifier is "bottled_water" or "small_bottled_water" or "large_bottled_water"
                or "bottled_water_premium" or "mini_bottle" ||
                item.identifier is { } id && id.StartsWith("cooking_",StringComparison.Ordinal) &&
                    id.EndsWith("_oil",StringComparison.Ordinal) ? "plastic" : "plastic_piece";
        }
        // Only a physical, unprepared fruit in this exact pan qualifies.
        // A returned meal, historical tag or fruit in the other pan does not.
        static bool StoneFruit(IngredientPortion piece) =>
            !piece.IsPrepared && piece.Name=="石头果" && piece.TagAmounts.ContainsKey("石头果");
        if (after.OilMicroliters>before.OilMicroliters)
            return after.Ingredients.Any(StoneFruit) ? "stone_oil" : "oil";
        // WaterMicroliters includes every non-fat component, even pure solute.
        if (after.WaterMicroliters>before.WaterMicroliters &&
            after.WaterMicroliters-before.WaterMicroliters >
                after.NativeSolutes.Values.Sum()-before.NativeSolutes.Values.Sum() &&
            after.NativeSolutes.Any(p=>p.Key is "heavy_metal" or "microplastic" or "organic_waste" or
                "microbe" or "chemical_contaminant" or "physical_contaminant" &&
                (!before.NativeSolutes.TryGetValue(p.Key,out var old) || p.Value>old))) return "water";
        if (after.Ingredients.Count>before.Ingredients.Count)
        {
            var added=after.Ingredients.FirstOrDefault(p=>!before.Ingredients.Any(q=>q.Slot==p.Slot));
            if (added!=null)
            {
                if (after.OilMicroliters>0 && StoneFruit(added)) return "stone_oil";
                var tags=added.Tags;
                if (tags.Contains("人肉")) return "human";
                if (tags.Contains("鼠肉")) return "rat";
                if (tags.Contains("鱼肉") || tags.Contains("鱼卵") || tags.Contains("鱼")) return "fish";
                if (tags.Contains("肉源不明")) return "meat";
                if (tags.Contains("营养果") || tags.Contains("水果")) return "fruit";
            }
        }
        if (after.Tastes.TryGetValue("咸味",out var salt) && salt>0 && salt>=5*after.TotalTasteWeight &&
            (!before.Tastes.TryGetValue("咸味",out var prev) || salt>prev)) return "salt";
        return null;
    }
}

internal static partial class CookingGameplay
{
    internal static bool CameraJar(GameItem item) => spiceJars.TryGetValue(item,out _);
}
#endif
