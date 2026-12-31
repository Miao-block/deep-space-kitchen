using HarmonyLib;

namespace ProbablyStolenCooking.Integration;

// Origin belongs to an individual cut. Never edit a directory item, its price,
// stolen state, or the native MEAT_TYPE_TAG that husbandry and fish tanks use.
internal static class MeatOrigin
{
    private const string Native = "MEAT_TYPE_TAG";
    private const string Butcher = ModEntry.Id + ".butcherCut.v1";
    internal const string CargoCut = ModEntry.Id + ".cargoCut.v1";
    private enum Source { None, Unknown, Human, Rat, Fish, Animal }

    private static bool ButcherCut(string id) => id is "raw_meat" or "small_raw_meat" or "fat_meat";

    internal static void MarkOffer(GameItem? item, bool owned, string? seller)
    {
        if (owned || item == null || !ButcherCut(item.identifier) ||
            seller is not ("wanted2" or "wanted2_return") || item.IsTag(Butcher) ||
            !string.IsNullOrEmpty(item.ReadTagString(Native))) return;
        item.ModifyTag(Butcher, tag => tag.Enable(), false);
    }

    private static Source Resolve(GameItem item)
    {
        string id = item.identifier;
        if (id is "tiny_fish_fillet" or "small_fish_fillet" or "fish_fillet" or "large_fish_fillet"
            or "small_eel_fillet" or "eel_fillet") return Source.Fish;
        // Eggs can carry a species too. Only inspect meat cuts and processed meat.
        if (id == "processed_meat") return Source.Unknown;
        if (!ButcherCut(id) && id is not ("morsel" or "small_morsel")) return Source.None;
        string species = item.ReadTagString(Native);
        if (species == "ANIMAL_RAT") return Source.Rat;
        if (species is "FISH" or "FISH_TILAPIA" or "FISH_GRAFT_TILAPIA" or "FISH_GUTTER_TILAPIA"
            or "FISH_STURGEON" or "FISH_EEL" or "FISH_ELECTRIC_EEL") return Source.Fish;
        if (!string.IsNullOrEmpty(species)) return Source.Unknown;
        if (item.IsTag(Butcher) || item.IsTag(CargoCut)) return Source.Human;
        return id == "fat_meat" ? Source.Animal : Source.Unknown;
    }

    internal static string[] Apply(GameItem item, string[] tags)
    {
        string[] extra = Resolve(item) switch
        {
            Source.Human => new[] { "肉", "人肉", "人类来源" },
            Source.Rat => new[] { "肉", "鼠肉", "鼠类来源" },
            Source.Fish => new[] { "肉", "鱼肉", "动物肉", "动物来源" },
            Source.Animal => new[] { "肉", "动物肉", "动物来源" },
            Source.Unknown => new[] { "肉", "肉源不明" },
            _ => Array.Empty<string>()
        };
        return extra.Length == 0 ? tags : tags.Union(extra).ToArray();
    }

    internal static bool SameSource(GameItem left, GameItem right) =>
        left.identifier != right.identifier || Resolve(left) == Resolve(right);
}

[HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.TryAddDirectSellingItemToTable),
    new[] { typeof(GameItem), typeof(bool), typeof(bool), typeof(bool), typeof(int) })]
internal static class ButcherOfferOrigin
{
    private static void Prefix(PlayerStore __instance, GameItem __0, bool __1) =>
        MeatOrigin.MarkOffer(__0, __1, __instance.currentClientInstance?.GetClientBlueprint()?.identifier);
}

[HarmonyPatch(typeof(GameItem), nameof(GameItem.MayStack))]
internal static class MeatOriginStackGuard
{
    private static void Postfix(GameItem __instance, GameItem __0, ref bool __result)
    {
        if (__result && __0 != null) __result = MeatOrigin.SameSource(__instance, __0);
    }
}
