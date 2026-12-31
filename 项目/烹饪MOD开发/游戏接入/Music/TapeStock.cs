#if COOKING_WALL
using HarmonyLib;
using System.Reflection.Emit;

namespace ProbablyStolenCooking.Integration;

// DisplayManufacturer knows only the game's own artist keys.
[HarmonyPatch(typeof(GameItem), "DisplayManufacturer")]
internal static class CookingTapeArtist
{
    internal const string PrefixId = ModEntry.Id + ".artist.";
    private static bool Prefix(RichTextBuilder __0, string __1)
    {
        if (__1 == null || !__1.StartsWith(PrefixId, StringComparison.Ordinal)) return true;
        __0.AddLine(" " + __1.Substring(PrefixId.Length), underline: true);
        return false;
    }
}

internal static class TapeStock
{
    private static IEnumerable<int> PlayableSlots()
    {
        for (int i = 0; i < TapeCatalog.Tracks.Length; i++)
            if (CookingGameplay.TapeAvailable(ModHelper.GetSoundIdentifier(ModEntry.Id, TapeCatalog.Id(i))))
                yield return i;
    }

    internal static int Count() => CassetteHelper.TRACK_COUNT + PlayableSlots().Count();

    internal static string Resolve(int number, int state)
    {
        if (number <= CassetteHelper.TRACK_COUNT) return CassetteHelper.GetCassetteId(number, state);
        int slot = PlayableSlots().ElementAt(number - CassetteHelper.TRACK_COUNT - 1);
        return CookingGameplay.TapeId(slot, state);
    }

    // Keep the native RNG call, branch targets and stack signatures intact.
    internal static string SupplierId(string prefix,string number) =>
        int.TryParse(number,out int n) && n>CassetteHelper.TRACK_COUNT
            ? Resolve(n,CassetteHelper.STATE_PRISTINE) : prefix+number;
    internal static string SupplierVariant(string prefix,string number,string suffix) =>
        int.TryParse(number,out int n) && n>CassetteHelper.TRACK_COUNT
            ? Resolve(n,suffix=="d" ? CassetteHelper.STATE_CORRUPTED : CassetteHelper.STATE_DAMAGED)
            : prefix+number+suffix;
}

// Keep the original ownership scan, preference for new songs, upgrades, and sale chances.
// Extend only the loop bound and ID lookup in this particular method.
[HarmonyPatch(typeof(CassetteHelper), nameof(CassetteHelper.PickUnownedCassetteId))]
internal static class CookingTapeCollection
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var bounds = code.Where(c => c.LoadsConstant(CassetteHelper.TRACK_COUNT)).ToList();
        var lookups = code.Where(c => c.Calls(AccessTools.Method(typeof(CassetteHelper), nameof(CassetteHelper.GetCassetteId)))).ToList();
        if (bounds.Count != 1 || lookups.Count != 2) return code;
        bounds[0].opcode = OpCodes.Call;
        bounds[0].operand = AccessTools.Method(typeof(TapeStock), nameof(TapeStock.Count));
        foreach (var call in lookups)
            call.operand = AccessTools.Method(typeof(TapeStock), nameof(TapeStock.Resolve));
        return code;
    }
}

// The supplier also builds three IDs inline, outside CassetteHelper. Leave its
// day gates and sale calls intact. Only replace the recognized ID expressions.
[HarmonyPatch(typeof(StoreClientList), nameof(StoreClientList.PlaceSupplierInventory))]
internal static class CookingTapeSupplier
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var random = AccessTools.Method(typeof(RNG), nameof(RNG.GetRandomInt), new[] { typeof(int), typeof(int) });
        for (int i = 0; i + 8 < code.Count; i++)
        {
            if (!code[i].LoadsConstant("cassette") || !code[i+1].LoadsConstant(1) ||
                !code[i+2].LoadsConstant(CassetteHelper.TRACK_COUNT) || !code[i+3].Calls(random)) continue;
            int state = code[i+7].LoadsConstant("d") ? CassetteHelper.STATE_CORRUPTED :
                code[i+7].LoadsConstant("l") ? CassetteHelper.STATE_DAMAGED : CassetteHelper.STATE_PRISTINE;
            int end = i + (state == CassetteHelper.STATE_PRISTINE ? 7 : 8);
            if (state==CassetteHelper.STATE_PRISTINE)
            {
                if (!code[end].Calls(AccessTools.Method(typeof(string),nameof(string.Concat),
                    new[] { typeof(string),typeof(string) }))) continue;
                code[end].operand=AccessTools.Method(typeof(TapeStock),nameof(TapeStock.SupplierId));
            }
            else
            {
                if (!code[end].Calls(AccessTools.Method(typeof(string),nameof(string.Concat),
                    new[] { typeof(string),typeof(string),typeof(string) }))) continue;
                code[end].operand=AccessTools.Method(typeof(TapeStock),nameof(TapeStock.SupplierVariant));
            }
            code[i+2].opcode=OpCodes.Call;
            code[i+2].operand=AccessTools.Method(typeof(TapeStock),nameof(TapeStock.Count));
        }
        return code;
    }
}
#endif
