using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

public sealed class ModEntry : IMod
{
    internal const string Id = "cooking_wok_prototype";
#if COOKING_WALL
    internal const string KitchenVersion = "0.4.49";
#endif
    private ModLog? log;
    private ModManifest? manifest;
    private bool enabled;

    public void Init(ModManifest manifest)
    {
        log = new ModLog(manifest);
        CookingGameplay.SetLog(log);
        this.manifest = manifest;
    }

    public void OnEnable()
    {
        if (enabled) return;
        if (manifest != null)
            CookingUi.Initialize(manifest);
        enabled = true;
        ModHook.OnModItemDirectoryInit += CookingGameplay.RegisterItems;
        ModHook.OnGoingSleepEarly += CookingGameplay.SettleNight;
        ModHook.OnGoingSleepLate += CookingGameplay.SettleFreshnessNight;
        // ModLoader.LoadModDll already applies this assembly's attributes before
        // Init. A second pass overwrites the first release's pending action.
#if COOKING_WALL
        CookingGameplay.ServingArtwork.RestoreAll();
        ModHook.OnGameLoadedNormal += CookingGameplay.ServingArtwork.Sweep;
        WallPreview.RegisterKitchenCareer();
#if COOKING_DINER
        ModHook.OnGameLoadedNormal += CookingGameplay.ReleaseDiningTables;
#endif
        ModHook.OnGameLoadedNormal += GuestPortraits.Refresh;
        ModHook.OnGameLoadedNormal += WallPreview.Load;
        ModHook.OnGameLoadedLate += WallPreview.CompleteLoad;
        ModHook.OnGoingSleepLate += WallPreview.ResetKitchenTimer;
        ModHook.OnGoingSleepLate += WallPreview.LeaveOvernight;
        ModHook.OnPlaceInventorInventoryItemEarly += WallPreview.OfferJacksonCore;
        ModHook.OnModItemDirectoryInit += WallPreview.RegisterRepairCard;
        ModHook.OnGenerateCustomerVeryLate += WallPreview.AddRepairVisit;
        ModHook.OnModAssetsLoaded += CookingGameplay.TapesLoaded;
        ModHook.OnGenerateCustomerEarly += CookingGameplay.AddTrader;
#endif
#if COOKING_WALL || (COOKING_DINER && COOKING_PLAYTEST)
        ModHook.OnCreateTooltipEarly += CookingGameplay.ServingTooltip;
#endif
#if COOKING_DINER && (COOKING_WALL || COOKING_PLAYTEST)
        ModHook.OnGenerateCustomerNormal += CookingGameplay.AddDiner;
#endif
#if COOKING_PLAYTEST
        log?.Log("[COOKING_PLAYTEST] enabled");
#endif
#if COOKING_WALL
        log?.Log("[COOKING_WOK_PROTOTYPE_READY] " + KitchenVersion);
#else
        log?.Log("[COOKING_WOK_PROTOTYPE_READY]");
#endif
    }

    public void OnDisable()
    {
        if (!enabled) return;
        enabled = false;
#if COOKING_DINER && (COOKING_WALL || COOKING_PLAYTEST)
        ModHook.OnGenerateCustomerNormal -= CookingGameplay.AddDiner;
#endif
#if COOKING_WALL || (COOKING_DINER && COOKING_PLAYTEST)
        ModHook.OnCreateTooltipEarly -= CookingGameplay.ServingTooltip;
#endif
        ModHook.OnModItemDirectoryInit -= CookingGameplay.RegisterItems;
        ModHook.OnGoingSleepEarly -= CookingGameplay.SettleNight;
        ModHook.OnGoingSleepLate -= CookingGameplay.SettleFreshnessNight;
#if COOKING_WALL
#if COOKING_DINER
        ModHook.OnGameLoadedNormal -= CookingGameplay.ReleaseDiningTables;
        CookingGameplay.ReleaseDiningTables();
#endif
        WallPreview.UnregisterKitchenCareer();
        ModHook.OnGameLoadedNormal -= GuestPortraits.Refresh;
        GuestPortraits.Clear();
        ModHook.OnGameLoadedNormal -= WallPreview.Load;
        ModHook.OnGameLoadedLate -= WallPreview.CompleteLoad;
        ModHook.OnGoingSleepLate -= WallPreview.ResetKitchenTimer;
        ModHook.OnGoingSleepLate -= WallPreview.LeaveOvernight;
        ModHook.OnPlaceInventorInventoryItemEarly -= WallPreview.OfferJacksonCore;
        ModHook.OnModItemDirectoryInit -= WallPreview.RegisterRepairCard;
        ModHook.OnGenerateCustomerVeryLate -= WallPreview.AddRepairVisit;
        WallPreview.CloseRepairCard();
        ModHook.OnModAssetsLoaded -= CookingGameplay.TapesLoaded;
        ModHook.OnGenerateCustomerEarly -= CookingGameplay.AddTrader;
        ModHook.OnGameLoadedNormal -= CookingGameplay.ServingArtwork.Sweep;
        CookingGameplay.ServingArtwork.ClearAll();
        WallPreview.Close();
#endif
        CookingUi.Shutdown();
    }
}

[HarmonyPatch(typeof(EmporiumEntry), nameof(EmporiumEntry.OneSecPrefixFunction))]
internal static class HeldWokTick
{
    private static void Prefix() => CookingGameplay.BeginSecond();
    private static void Postfix() => CookingGameplay.CompleteSecond();
}

[HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SaveGame))]
internal static class SaveCookingState
{
    private static void Prefix() => CookingGameplay.SaveOwnedWoks();
}

#if COOKING_WALL || COOKING_PLAYTEST
[HarmonyPatch(typeof(EmporiumEntry), "Update")]
internal static class CookingFrameUpdate
{
    private static int processedFrame=-1;
#if COOKING_SMOKE && COOKING_PLAYTEST
    private static double lastKit = -10;
    private static double lastStep = -10;
#endif
    private static void Postfix()
    {
        if (processedFrame==Time.frameCount) return;
        processedFrame=Time.frameCount;
#if COOKING_WALL
        WallPreview.Tick();
#if COOKING_PLAYTEST
#if COOKING_ROOM_LAB
        WallPreview.TracePointer();
        if (Input.GetKeyDown(KeyCode.F10)) WallPreview.InspectDelivery();
#endif
        if (Input.GetKeyDown(KeyCode.F10) &&
            (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) &&
            (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
            WallPreview.CheckKitchenComponents();

        if (Input.GetKeyDown(KeyCode.F6) &&
            (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) &&
            (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)))
            CookingGameplay.GiveTapes();
#endif
#endif
#if COOKING_PLAYTEST
#if COOKING_DINER && !COOKING_WALL
        if (Input.GetKeyDown(KeyCode.F9))
            CookingGameplay.DinerSample();
#endif
#if COOKING_SMOKE
        double now = Time.realtimeSinceStartup;
        if (Input.GetKeyDown(KeyCode.F9) && now - lastStep >= 0.75)
        {
            lastStep = now;
            CookingGameplay.SmokeStep();
            return;
        }
        if (Input.GetKeyDown(KeyCode.F8) && now - lastKit >= 0.75)
        {
            lastKit = now;
            CookingGameplay.GiveTestKit();
        }
#else
        if (Input.GetKeyDown(KeyCode.F8))
            CookingGameplay.GiveTestKit();
#endif
#endif
    }
}
#endif



