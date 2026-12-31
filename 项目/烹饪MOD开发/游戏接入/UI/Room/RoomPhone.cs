#if COOKING_WALL
using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string Service = "下城区维修站";
    private const string ServiceKey = PrefixKey + "service";
    private static bool connected;

    private static void RegisterPhone(PlayerStore store)
    {
        jacksonOffer=null;
        connected=false;
        CloseRepairCard();
        latestRepairCall = null;
        PhoneClientList.DialogFuncs.Remove(GuildPhoneKey);
        var book = store.PhoneClientDict;
        bool redial = false;
        int number = 0;
        // Only retire our own lines. Preserve another mod's entry even at an old number.
        foreach (var pair in book.Where(p => p.Value.dialogFuncId is ServiceKey or GuildPhoneKey).ToArray())
        {
            redial |= pair.Value.dialedBefore;
            if (pair.Value.dialogFuncId == ServiceKey && pair.Key is >= 10000 and <= 99999)
                number = (int)pair.Key;
            book.Remove(pair.Key);
        }
        if (number == 0)
            for (int i = 0; i < 90000; i++)
            {
                int candidate = 10000 + (Repairs.FirstNumber - 10000 + i) % 90000;
                if (!book.ContainsKey(candidate)) { number = candidate; break; }
            }
        Repairs.Phone = number;
        if (!IsKitchenUnlocked(store) || number == 0) return;
        PhoneClientList.DialogFuncs[ServiceKey] = Call;
        book[Repairs.Phone] = new StorePhoneClient {
            phoneClientType = StorePhoneClient.PhoneClientType.Supplier,
            displayName = Service, locID = ServiceKey, dialogFuncId = ServiceKey,
            phoneState = StorePhoneClient.PhoneState.Regular,
            dialedBefore = redial
        };
        connected = true;
    }

    [HarmonyPatch(typeof(StorePhoneClient), nameof(StorePhoneClient.GetLocalizedDisplayName))]
    private static class PhoneName
    {
        private static bool Prefix(StorePhoneClient __instance, ref string __result)
        {
            if (__instance.dialogFuncId != ServiceKey) return true;
            __result = Service;
            return false;
        }
    }

    // The room opens to the left. Native SetShape retains each local column, so translate
    // only the existing top-level footprints once, in the paid construction transaction.
    private static bool TryExpandWorktop(Bay worktop, PlayerStore store, int cost, Fixture next)
    {
        var grid = worktop.Grid;
        var old = grid.inventoryShape;
        if (old.width != 14 || old.height != 9) return false;
        var moves = new List<(GameItem Item, GridShape Before, GridShape After)>();
        foreach (var item in grid.childItems)
        {
            if (item == null || !ReferenceEquals(item.parentInventory, grid)) return false;
            var before = item.modifiedShape;
            if (before == null || !before.FullyIntersects(old, (cell, floor) => cell != 1 || floor == 0))
                return false;
            var after = new GridShapeBuilder(before).SetPosition(before.minX + 14, before.minY).Build();
            if (moves.Any(m => m.After.Intersects(after, null))) return false;
            moves.Add((item, before, after));
        }

        var data = store.ModData();
        const string key = PrefixKey + "installed";
        bool hadKey = data.TryGetValue(key, out var previous);
        int cash = store.GetCash();
        try
        {
            foreach (var move in moves) move.Item.modifiedShape = move.After;
            grid.SetShape(28, 9);
            worktop.Window.Validate();
            data[key] = ((int)next).ToString();
            store.ModCash(-cost, false);
            return true;
        }
        catch (Exception error)
        {
            foreach (var move in moves) move.Item.modifiedShape = move.Before;
            if (hadKey) data[key] = previous!; else data.Remove(key);
            // Restore the native cash snapshot without invoking a failing debit hook again.
            // Both supported hosts implement ModCash(delta, false) as playerCash += delta.
            store.playerCash = cash;
            // SetShape installs the old mask before invoking render callbacks.
            try { grid.SetShape(14, 9); worktop.Window.Validate(); }
            catch (Exception redraw) { dirty = true; Debug.LogWarning($"[CookingWall] worktop redraw: {redraw.Message}"); }
            Debug.LogWarning($"[CookingWall] worktop expansion cancelled: {error.Message}");
            return false;
        }
    }

    private static string Purchase(Fixture part, bool salvage)
    {
        var store = owner!;
        if (wall.Has(part)) return "这项已经修好了。";
        if (!HasFixtureTierAccess(store, part)) return "当前厨师证等级不足，请先通过厨师协会晋升考核。";
        if (part == Fixture.SecondStove) return "二号灶芯得去杰克逊博士的商店买。";
        if (!wall.Supports(part)) return "需要先装好对应的前置灶台和监测屏。";
        if (!Repairs.CanBuy(wall, part, store.GetCash(), out int cost, salvage)) return "你的信用点不够，未扣款。";
        bool noRoom = false;
        bool ok = wall.TryInstall(part, next =>
        {
            if (part == Fixture.Worktop) return TryExpandWorktop(bench!, store, cost, next);
            int cash = store.GetCash();
            var data = store.ModData();
            const string key = PrefixKey + RoomBays.Installed;
            bool hadKey = data.TryGetValue(key, out var previous);
            bool committed = false;
            GameItem? metal = null;
            try
            {
                if (salvage)
                {
                    metal = SpawnGrant("scrap_metal");
                    if (metal == null) return false;
                    ModHelper.SetItemOwnerShip(metal, true);
                    noRoom = bench!.Grid.TryFindOneValidInventorySlot(metal) == null;
                    if (noRoom) return false;
                }
                // Pay before exposing the reward. A native debit hook may throw
                // after mutating the balance, even with notifications disabled.
                if (cost > 0) store.ModCash(-cost, false);
                data[key] = ((int)next).ToString();
                if (metal != null && !CookingGameplay.PlaceSalvage(metal, bench!.Grid)) return false;
                committed = true;
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[CookingWall] {part} construction cancelled: {error.Message}");
                return false;
            }
            finally
            {
                if (!committed)
                {
                    store.playerCash = cash;
                    if (hadKey) data[key] = previous!; else data.Remove(key);
                    metal?.Destroy();
                }
            }
        });
        if (!ok) return noRoom ? "厨房工作台空位不够放废金属，本次未扣款。" : "施工未完成，本次未扣款。";
        dirty = true;
        if (part == Fixture.Oven) return "烤箱装在冰箱预留位下方。开门放食物，关门开烤。电池用你库存里的，想指定哪块就把它拖到炉门上。";
        return salvage ? "旧机器已经拆完了，墙架也装好，废金属留在工作台上了。" : "已经施工完毕，转到后厨就能直接用了。";
    }
}

internal static partial class CookingGameplay
{
    internal static bool PlaceSalvage(GameItem item, GameInventory target) => MoveItem(item, target);
}
#endif





