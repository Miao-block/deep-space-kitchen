#if COOKING_WALL
using HarmonyLib;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static void TapesLoaded(LoadedMod mod)
    {
        if (mod.Manifest.ID != ModEntry.Id) return;
        // Native assets have already been decoded. Resolve human-readable filenames
        // only within this mod, preserving the stable key stored on old cassettes.
        var ready = new HashSet<int>();
        var aliases = new Dictionary<int, UnityEngine.AudioClip>();
        var duplicates = new HashSet<int>();
        foreach (var pair in mod.Sounds)
        {
            int slot = TapeCatalog.Match(pair.Key);
            if (slot < 0 || !UsableTape(pair.Value)) continue;
            if (pair.Key == TapeCatalog.Id(slot)) ready.Add(slot);
            else if (aliases.ContainsKey(slot)) duplicates.Add(slot);
            else aliases.Add(slot, pair.Value);
        }
        foreach (var pair in aliases)
        {
            if (ready.Contains(pair.Key) || duplicates.Contains(pair.Key)) continue;
            AudioDirectory.RegisterModClip(ModHelper.GetSoundIdentifier(ModEntry.Id, TapeCatalog.Id(pair.Key)), pair.Value);
            ready.Add(pair.Key);
        }
        string missing = string.Join(", ", Enumerable.Range(0, TapeCatalog.Tracks.Length)
            .Where(i => !ready.Contains(i)).Select(TapeCatalog.Id));
        log?.Log($"[COOKING_TAPES] {ready.Count}/{TapeCatalog.Tracks.Length} loaded. Missing or ambiguous in Sounds/: {missing}");
    }

    // The unsuffixed ID also loads tapes from the original eleven-slot release.
    private static readonly string[] TapeSprites = { "cassette5", "cassette8", "cassette6", "cassette9",
        "cassette10", "cassette3", "cassette4", "cassette8b", "cassette9b", "cassette10b", "cassette11b" };
    private static readonly string[] ConditionKeys = { "item_cassette_pristine", "item_cassette_damaged", "item_cassette_corrupted" };

    internal static string TapeId(int slot, int state) => TapeCatalog.Id(slot) + (state switch
    {
        CassetteHelper.STATE_DAMAGED => "l",
        CassetteHelper.STATE_CORRUPTED => "d",
        _ => ""
    });

    internal static void RegisterTapes(ModItemDirectory directory)
    {
        for (int i = 0; i < TapeCatalog.Tracks.Length; i++)
        {
            var track = TapeCatalog.Tracks[i];
            var sprite = TapeSprites[i];
            var key = ModHelper.GetSoundIdentifier(ModEntry.Id, TapeCatalog.Id(i));
            for (int state = 0; state < ConditionKeys.Length; state++)
            {
                int condition = state;
                directory.Add(TapeId(i, condition), () => MiscItemDirectory.MusicCassette(key,
                    track.Title + LocHelper.GetLocalizedItem(ConditionKeys[condition]), sprite,
                    CookingTapeArtist.PrefixId + track.Artist, condition));
            }
        }
    }

    private static bool UsableTape(UnityEngine.AudioClip clip) =>
        clip != null && clip.loadState != UnityEngine.AudioDataLoadState.Failed && clip.samples > 0;

    internal static bool TapeAvailable(string key)
    {
        var audio = AudioManager.Instance;
        return audio != null && audio.audioDirectory != null && audio.audioDirectory.HasAudioClip(key) &&
            UsableTape(audio.audioDirectory.GetAudioClip(key));
    }

#if COOKING_PLAYTEST
    internal static void GiveTapes()
    {
        var shop = EmporiumEntry.Instance;
        if (shop == null || shop.backInvinvElement == null || shop.invElement == null || PlayerStore.Instance == null) return;
        int count = 0, available = 0;
        for (int i = 0; i < TapeCatalog.Tracks.Length; i++)
        {
            string id = TapeCatalog.Id(i);
            if (!TapeAvailable(ModHelper.GetSoundIdentifier(ModEntry.Id, id))) continue;
            available++;
            string claimed = "tape.claimed.v1." + id;
            if (ModHelper.GetModDataBool(ModEntry.Id, claimed, false)) continue;
            var item = ModHelper.SpawnItem(id);
            if (item == null) continue;
            ModHelper.SetItemOwnerShip(item, true);
            if (!MoveItem(item, shop.invElement) && !MoveItem(item, shop.backInvinvElement))
            {
                item.Destroy();
                break;
            }
            ModHelper.SetModDataBool(ModEntry.Id, claimed, true);
            count++;
        }
        log?.Log($"[COOKING_TAPES] available={available} received={count}");
    }
#endif
}

[HarmonyPatch(typeof(MachineCassettePlayer), "GetTrackListFromCassette")]
internal static class CookingTapeFilter
{
    internal static readonly HashSet<string> Own = new(Enumerable.Range(0, TapeCatalog.Tracks.Length)
        .Select(i => ModHelper.GetSoundIdentifier(ModEntry.Id, TapeCatalog.Id(i))), StringComparer.Ordinal);
    private static void Postfix(List<string> __result) =>
        TapeCatalog.SkipMissing(__result, Own, CookingGameplay.TapeAvailable);
}

// The native frame counts physical cassettes, whereas playback indexes playable ones.
// Map the queried item to the native ordinal for this call only, preserving native colours.
[HarmonyPatch(typeof(CassetteHelper), nameof(CassetteHelper.GetPlayingFrameColor))]
internal static class CookingTapeFrame
{
    private static void Prefix(ref GameItem __0)
    {
        if (__0 == null || !__0.IsTag(CassetteHelper.CASSETTE_TAG) || __0.parentInventory == null ||
            MachineCassettePlayer.GetDeckOwner(__0.parentInventory) == null) return;
        var items = __0.parentInventory.childItems;
        int skipped = 0, ordinal = 0;
        foreach (var item in items)
        {
            if (!item.IsTag(CassetteHelper.CASSETTE_TAG)) continue;
            var key = item.ReadTagString(CassetteHelper.CASSETTE_CONTENT);
            bool absent = CookingTapeFilter.Own.Contains(key) && !CookingGameplay.TapeAvailable(key);
            if (ReferenceEquals(item, __0))
            {
                if (absent) { __0 = null!; return; }
                if (skipped == 0) return;
                foreach (var physical in items)
                    if (physical.IsTag(CassetteHelper.CASSETTE_TAG) && ordinal-- == 0)
                    {
                        __0 = physical;
                        return;
                    }
                return;
            }
            if (absent) skipped++;
            else ordinal++;
        }
    }
}
#endif
