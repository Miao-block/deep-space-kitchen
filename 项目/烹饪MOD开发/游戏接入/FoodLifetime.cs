#if COOKING_WALL
using HarmonyLib;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string OvernightDayTag = ModEntry.Id + ".overnight.day";
    internal const string OvernightKindTag = ModEntry.Id + ".overnight.kind";
    static partial void ReleaseServingArt(GameItem item);

    // TrackItem is common to direct sales and barter. Some failed moves still
    // reach it. Feedback, returns and subsequent callbacks need the actual sold
    // item, including its recipe. Only drop derived previews at this point.
    [HarmonyPatch(typeof(SoldItem),nameof(SoldItem.TrackItem))]
    private static class SoldFoodPreview
    {
        [HarmonyPostfix]
        internal static void Released(GameItem __0)
        {
            if(__0!=null && EmporiumEntry.Instance?.soldElement is { } sold &&
                ReferenceEquals(__0.parentInventory,sold))
            {
#if COOKING_DINER
                dinerSnapshots.Remove(__0);
#endif
                ReleaseServingArt(__0);
            }
        }
    }

    // One terminal boundary for consumption, combining and actual trash pickup.
    // Never run on merely closing a window, dropping into the bin, or staging
    // a move. No equipment contents, native inventory or sold records are deleted.
    [HarmonyPatch(typeof(GameItemElement),nameof(GameItemElement.Destroy))]
    private static class DestroyedFood
    {
        [HarmonyPostfix]
        internal static void Released(GameItemElement __instance)
        {
            if(__instance==null || !__instance.IsDestroyed() || __instance.parentInventory!=null)return;
            try
            {
                var raw=__instance.state?.dict;
                var modified=__instance.modifiedState?.dict;
                bool kitchen=__instance.identifier?.StartsWith("cooking_",StringComparison.Ordinal)==true;
                if(!kitchen && raw!=null)
                    foreach(var key in raw.Keys)
                        if(key.StartsWith(ModEntry.Id+".",StringComparison.Ordinal)){kitchen=true;break;}
                if(!kitchen && modified!=null && !ReferenceEquals(modified,raw))
                    foreach(var key in modified.Keys)
                        if(key.StartsWith(ModEntry.Id+".",StringComparison.Ordinal)){kitchen=true;break;}
                if(!kitchen)return;
#if COOKING_DINER
                dinerSnapshots.Remove(__instance);
#endif
                ReleaseServingArt(__instance);
                mealStorage.Remove(__instance);
                woks.Remove(__instance);
                boards.Remove(__instance);
                stoves.Remove(__instance);
                packagers.Remove(__instance);
                spiceJars.Remove(__instance);
                kitchenDrives.Remove(__instance);
                grills.Remove(__instance);
                doughStations.Remove(__instance);
                CookingUi.ForgetKitchenWindow(__instance);
                WallPreview.ForgetObservedItem(__instance);
                // Disable alone may keep a serialized payload. Drop only known
                // kitchen-owned payloads from this terminal object, never its
                // native metadata or any object referenced by the contents.
                foreach(var key in Payloads)
                {
                    raw?.Remove(key);
                    modified?.Remove(key);
                }
            }
            catch(Exception error)
            {
                if(!warned){warned=true;UnityEngine.Debug.LogWarning("[Kitchen lifetime] "+error.Message);}
            }
        }
        private static bool warned;
        private static readonly string[] Payloads={FinishedTag,DrinkSeal,MealObjectsTag,PulpTag,VesselStateTag,
            ServingQueueTag,PanStateTag,PanPartsTag,DrinkMachineTag,DoughRecord,DoughMachineRecord,
            BatterTag,RecoveredTag,GrillTag,SpitTag,BrushTag,OvernightDayTag,OvernightKindTag};
    }
}

internal static partial class WallPreview
{
    internal static void ForgetObservedItem(GameItem item)
    {
        if(ReferenceEquals(voiceLastPot,item))voiceLastPot=null;
        for(int i=provisionalPots.Count-1;i>=0;i--)
            if(ReferenceEquals(provisionalPots[i].Pot,item))provisionalPots.RemoveAt(i);
        for(int i=0;i<inspected.Length;i++)
            if(ReferenceEquals(inspected[i],item))inspected[i]=null;
    }
}
#endif
