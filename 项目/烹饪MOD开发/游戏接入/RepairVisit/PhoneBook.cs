#if COOKING_WALL
using HarmonyLib;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // A load may have restored numbers into the existing PlayerStore already.
    // Preserve dial history and a displaced number when rebinding that shop.
    private static void DisconnectKitchenPhones(bool reloading)
    {
        void Disconnect(long number,string key)
        {
            PhoneClientList.DialogFuncs?.Remove(key);
            if (owner?.PhoneClientDict is not { } book ||
                (reloading && ReferenceEquals(owner,PlayerStore.Instance))) return;
            if (book.TryGetValue(number,out var line) && line.dialogFuncId==key)
                book.Remove(number);
        }
        if (connected) Disconnect(Repairs.Phone,ServiceKey);
        connected=false;
        latestRepairCall=null;
    }

    // Both PhoneUIManager.IsPhoneBookShown and PhoneBookUIManager.OpenUI
    // ask this question. Supply a display-only answer for received cards.
    // Never fabricate a call, alter dialedBefore, or click a contact.
    [HarmonyPatch(typeof(StorePhoneClient), nameof(StorePhoneClient.ShownInPhoneBook))]
    private static class KitchenContacts
    {
        internal static void Postfix(StorePhoneClient __instance, ref bool __result)
        {
            if (__result || !ready || __instance.phoneState != StorePhoneClient.PhoneState.Regular ||
                __instance.dialogFuncId != ServiceKey) return;
            var store = owner;
            if (store == null || !ReferenceEquals(store, PlayerStore.Instance)) return;
            __result = ServiceAvailable(store) && ReferenceEquals(store.PhoneClientDict[Repairs.Phone], __instance)
                && (Flag(Delivered) || store.ModData().ContainsKey(PaperReceipt(PostcardId)));
        }
    }
}
#endif
