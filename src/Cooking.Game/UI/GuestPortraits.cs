#if COOKING_WALL
using HarmonyLib;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

// A visitor stores a name, while SpriteDict and the mod loader own the actual
// sprites. Never replace an existing alias, even when it points to the same art.
internal static class GuestPortraits
{
    private const string Prefix = "dsk_guest_";
    private const string First = Prefix + "lottery_first";
    private const string Return = Prefix + "lottery_return";
    private static Dictionary<string, Sprite>? scene;
    private static readonly Dictionary<string, Sprite> owned = new(StringComparer.Ordinal);
    private static readonly ConditionalWeakTable<StoreClient, string> factory = new();

    private static bool Known(string role) => role is
        "t1_worker" or "t1_porter" or "t1_resident" or "t1_cleaner" or "t1_driver" or
        "joint" or "archivist" or "juice_cabin" or "juice_charter" or "iron_guest" or
        "last_supper" or "retiring_guest" or WallPreview.RetiredBaristaId;

    private static bool Matches(StoreClient client, string role) =>
        client.sourceModId == ModEntry.Id && client.identifier == (role == WallPreview.RetiredBaristaId
            ? role : ModEntry.Id + ".guest." + role);

    private static void Detach()
    {
        if (scene != null)
            foreach (var pair in owned)
                if (scene.TryGetValue(pair.Key, out var value) && ReferenceEquals(value, pair.Value))
                    scene.Remove(pair.Key);
        owned.Clear();
        scene = null;
    }

    private static void BindScene()
    {
        var atlas = SpriteDict.Instance;
        var current = atlas == null ? null : atlas.spriteDictionary;
        if (ReferenceEquals(scene, current)) return;
        Detach();
        scene = current;
    }

    private static bool Register(string key)
    {
        if (scene == null) return false;
        var items = ModLoader.Mods.Find(m => m.Manifest?.ID == ModEntry.Id)?.Sprites;
        Sprite? sprite = null;
        items?.TryGetValue(key, out sprite);
        if (scene.TryGetValue(key, out var present))
        {
            if (!owned.TryGetValue(key, out var ours) || !ReferenceEquals(present, ours))
            {
                owned.Remove(key);
                return false;
            }
            if (sprite != null && ReferenceEquals(ours, sprite)) return true;
            scene.Remove(key);
        }
        owned.Remove(key);
        if (sprite == null) return false;
        scene.Add(key, sprite);
        owned.Add(key, sprite);
        return true;
    }

    private static string? RegisterPortrait(string key)
    {
        if (Register(key)) return key;
        return key == Return && Register(First) ? First : null;
    }

    internal static bool TryUse(StoreClient client, string role) => TryUseVisit(client, role, null);

    // The visit owns the phase. Both outfits belong to the same lottery client.
    internal static bool TryUseVisit(StoreClient client, string role, string? phase)
    {
        if ((role != "lottery" && !Known(role)) || !Matches(client, role)) return false;
        string? key = role == "lottery" ? phase switch
        {
            "first" => First,
            "return" => Return,
            _ => null
        } : Prefix + role;
        if (key != null) BindScene();
        if (key == null || RegisterPortrait(key) is not { } selected)
        {
            Resolve(client, true);
            return false;
        }
        // A reloaded client may already be wearing one outfit when the visit
        // requests the other. Never save that alias as the factory fallback.
        if (client.spriteName?.StartsWith(Prefix, StringComparison.Ordinal) != true)
            factory.GetValue(client, c => c.spriteName ?? "");
        client.spriteName = selected;
        return true;
    }

    // After loading, an already queued guest can carry a name from a previous
    // process. Repair that alias without changing other clients or rerolling seats.
    internal static void Resolve(StoreClient? client, bool disabling = false)
    {
        if (client == null || client.sourceModId != ModEntry.Id ||
            client.spriteName?.StartsWith(Prefix, StringComparison.Ordinal) != true) return;
        string key = client.spriteName;
        bool outfit = key is First or Return;
        string role = outfit ? "lottery" : key.Substring(Prefix.Length);
        if ((!outfit && !Known(role)) || !Matches(client, role)) return;
        BindScene();
        if (!disabling)
        {
            if (scene == null) return;
            if (RegisterPortrait(key) is { } selected)
            {
                client.spriteName = selected;
                return;
            }
        }

        if (role is "joint" or "archivist" && CookingGameplay.SetKitchenPortrait(client, role)) return;
        if (factory.TryGetValue(client, out var original) && original.Length != 0 &&
            (scene == null || scene.TryGetValue(original, out var sprite) && sprite != null))
            client.spriteName = original;
        else if (scene != null)
            client.spriteName = role switch
            {
                WallPreview.RetiredBaristaId => SpriteDict.GetRandomChefFemaleSpriteName(),
                "juice_cabin" or "juice_charter" or "archivist" or "lottery" => SpriteDict.GetRandomUpperSpriteName(),
                _ => SpriteDict.GetRandomScavSpriteName()
            };
        else
            // Disabling between scenes can leave a cold, queued customer with
            // neither a factory snapshot nor an atlas to pick from. Keep a
            // stock key that is valid in both supported game versions.
            client.spriteName = role switch
            {
                WallPreview.RetiredBaristaId => "femaleChef1",
                "joint" => "maleEng2",
                "archivist" => "femaleUpper13",
                "juice_cabin" => "femaleUpper1",
                "juice_charter" => "maleUpper7",
                "lottery" => "maleUpper1",
                "t1_resident" => "femaleScav14",
                "t1_cleaner" => "femaleScav6",
                "t1_driver" => "maleScav5",
                "t1_porter" => "maleScav4",
                "iron_guest" => "maleScav10",
                "last_supper" => "maleScav6",
                "retiring_guest" => "maleScav9",
                _ => "maleScav1"
            };
        factory.Remove(client);
    }

    private static void Revisit(bool disabling)
    {
        BindScene();
        if (!PlayerStore.HasInstance) return;
        var store = PlayerStore.Instance;
        Resolve(CookingGameplay.AtCounter(), disabling);
        if (store.storeClientManager?.clientStack is { } waiting)
            foreach (var guest in waiting) Resolve(guest, disabling);
    }

    internal static void Refresh()
    {
        // Changing saves can reuse the same SpriteDict instance.
        Detach();
        Revisit(false);
    }

    internal static void Clear()
    {
        Revisit(true);
        Detach();
    }
}

// GetNextClient and the shop map both resolve the sprite just before display.
// Only a kitchen client already assigned one of our own keys can enter recovery.
[HarmonyPatch(typeof(StoreClient), nameof(StoreClient.GetSprite))]
internal static class GuestPortraitOnDisplay
{
    private static void Prefix(StoreClient __instance) => GuestPortraits.Resolve(__instance);
}
#endif
