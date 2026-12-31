#if COOKING_WALL
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    internal const string UpgradeKitchen1 = "COOKING_KITCHEN_I";
    internal const string UpgradeKitchen2 = "COOKING_KITCHEN_II";
    internal const string UpgradeKitchen3 = "COOKING_KITCHEN_III";
    internal const string ChefScenarioId = ModEntry.Id + ".chef";

    internal const string RetiredChefId = "retired_chef";
    private const string RetiredChefDueKey = PrefixKey + "retired_chef_due";
    private const string RetiredChefLastDayKey = PrefixKey + "retired_chef_last_day";
    private const string PendingGrantKey = PrefixKey + "pending_grants";
    private const string GrantedTierKey = PrefixKey + "granted_tier";
    private const int RetiredChefWeekday = 6; // Saturday (Mon-Fri are used by vanilla retired vendors)

    private static bool careerRegistered;
    private static bool upgradesRegistered;
    private static bool deliveringGrants;

    internal static void RegisterKitchenCareer()
    {
        if (careerRegistered) return;
        careerRegistered = true;
        RegisterBarista();

        if (!OutOfStockSignHelper.Merchants.Any(m => m.id == RetiredChefId))
        {
            OutOfStockSignHelper.Merchants.Add(new OutOfStockSignHelper.Merchant
            {
                id = RetiredChefId,
                weekday = RetiredChefWeekday,
                name = () => "退休厨师",
                isUnlocked = () => PlayerStore.HasInstance && KitchenTier(PlayerStore.Instance) >= 1
            });
        }

        ModHelper.AddStartingScenario(
            ModEntry.Id,
            id: ChefScenarioId,
            title: () => "深空厨师",
            description: () =>
                "跟导师学做买卖之前，你在下层区餐馆掌过勺。你盘下了这间带失修后厨的当铺，随身带着全套初级厨具、基础油盐和厨师手册，准备一边收当一边靠热饭招揽食客。",
            startWith: new Func<string>[]
            {
                () => "开局即解锁后厨与初级厨师证（已摆进展示柜）",
                () => "随身携带《深空厨师手册》、原版食品灯牌、厨师储藏柜（17×10）与盘子架（含 4 只空盘）",
                () => "自带 3D 打印机 + 空盘打印芯片（1 材料印 3 盘）+ 2 份打印材料",
                () => "全套 I 级厨具（平底锅、原版厨刀、备菜板、炒勺）与基础油盐食材；现金 -150₵、周房租 +40₵"
            },
            onStart: OnChefScenarioStart,
            iconKey: ModEntry.Id + ":cooking_wok",
            tag: () => "深空厨房",
            tagTone: StartingScenario.TagTone.Positive,
            skipIntro: false,
            comingSoon: false);

        RegisterKitchenTestStart();
        if (PlayerStore.HasInstance) EnsureKitchenNetworkUpgradesRegistered();
    }

    // Vanilla NetworkUpgrade.RegisterModUpgrade checks PlayerStore.Instance != null instead of
    // PlayerStore.HasInstance, which constructs PlayerStore during ModLoader startup and throws NRE.
    // Defer registering Wild's Network upgrades until a live PlayerStore exists.
    internal static void EnsureKitchenNetworkUpgradesRegistered()
    {
        if (upgradesRegistered || !PlayerStore.HasInstance) return;
        upgradesRegistered = true;

        ModHelper.AddNetworkUpgrade(
            ModEntry.Id,
            UpgradeKitchen1,
            cost: 200,
            subtitle: "Kitchen",
            title: () => "开启后厨与初级厨师证",
            description: () =>
                "解锁当铺后厨入口、维修站联络方式，并立即送来《深空厨师手册》、初级厨师证（I级）、原版食品灯牌及新手下厨起手包（平底锅、空盘、油盐与淀粉根）。\n"
                + "次日起，退休厨师将每周六上门供应各级厨具与常用调料；原版食品拾荒者、小偷与专属食材商也会同步并入供货池。\n"
                + "（将厨师证摆进展示柜即可招揽对应档位的点餐食客，收起则停接点餐。）",
            onUnlock: () => OnKitchenTierUnlocked(1),
            tab: "",
            iconKey: ModEntry.Id + ":cooking_frying_pan",
            prerequisites: null,
            cooldownDays: 0,
            subtitleLabel: () => "深空厨房",
            alreadyBought: () => "后厨与初级厨师证已开通。",
            recommended: true);

    }

    internal static void UnregisterKitchenCareer()
    {
        if (!careerRegistered) return;
        careerRegistered = false;
        upgradesRegistered = false;
        ModHelper.RemoveNetworkUpgrades(ModEntry.Id);
        ModHelper.RemoveStartingScenarios(ModEntry.Id);
        OutOfStockSignHelper.Merchants.RemoveAll(m => m.id == RetiredChefId || m.id == RetiredBaristaId);
    }

    private static void OnChefScenarioStart()
    {
        var store = PlayerStore.Instance;
        var shop = EmporiumEntry.Instance;
        if (store == null || shop == null) return;

        EnsureKitchenNetworkUpgradesRegistered();
        NetworkUpgrade.AddMissingAfterLoad();
        if (store.networkUpgrade != null && store.networkUpgrade.TryGetValue(UpgradeKitchen1, out var u1))
        {
            u1.state = 2;
        }

        // Vanilla-aligned specialist career balance (matches Farmer start)
        store.playerCash = Math.Max(0, store.playerCash - 150);
        store.startingRent += 40;
        store.rentValue = store.startingRent;

        var data = store.ModData();
        data[PermitKey] = ((int)Permit.Both).ToString();
        data[GrantedTierKey] = "1";
        data[RetiredChefDueKey] = "2";
        ModHelper.SetModDataBool(ModEntry.Id, Delivered, true);
        ModHelper.SetModDataBool(ModEntry.Id, Met, true);
        data[PaperReceipt(LicenseId)] = "1";

        // Put Tier 1 Chef Permit directly in display case (like vanilla Gunsmith's permit_gun_1)
        var overflow = new List<string>();
        var cert = SpawnGrant(ChefCert1Id);
        if (cert == null) overflow.Add(ChefCert1Id);
        if (cert != null)
        {
            ModHelper.SetItemOwnerShip(cert, true);
            bool placed = (shop.showcaseElement != null && CookingGameplay.RoomMove(cert, shop.showcaseElement))
                || (shop.invElement != null && CookingGameplay.RoomMove(cert, shop.invElement));
            if (!placed)
            {
                cert.Destroy();
                overflow.Add(ChefCert1Id);
            }
        }

        // Give a shabby Chef Storage Bay (matching vanilla Gunsmith's shabby storage_bay_gun)
        var bay = SpawnGrant(CookingGameplay.ChefStorageBayId);
        if (bay == null) overflow.Add(CookingGameplay.ChefStorageBayId);
        if (bay != null)
        {
            ItemFeatureHelper.SetShabby(bay);
            ModHelper.SetItemOwnerShip(bay, true);
            bool bayPlaced = (shop.invElement != null && CookingGameplay.RoomMove(bay, shop.invElement))
                || (shop.backInvinvElement != null && CookingGameplay.RoomMove(bay, shop.backInvinvElement));
            if (!bayPlaced)
            {
                bay.Destroy();
                overflow.Add(CookingGameplay.ChefStorageBayId);
            }
        }

        // Give a shabby 3D printer (preloaded with 100 energy, like vanilla Retired Gunsmith)
        var printer = ItemFeatureHelper.SetShabby(PreBuiltItemHelper.CreatePrinter());
        GraphUtils.TryAcceptAll(printer, PreBuiltItemHelper.EnergyCredit(100));
        ModHelper.SetItemOwnerShip(printer, true);
        if (!((shop.invElement != null && CookingGameplay.RoomMove(printer, shop.invElement))
            || (shop.backInvinvElement != null && CookingGameplay.RoomMove(printer, shop.backInvinvElement))))
        {
            printer.Destroy();
        }

        // Give a Plate Rack preloaded with 4 empty plates
        var rack = SpawnGrant(CookingGameplay.PlateRackId);
        if (rack == null) overflow.Add(CookingGameplay.PlateRackId);
        if (rack != null)
        {
            CookingGameplay.SetPlateRackCount(rack, 4);
            ModHelper.SetItemOwnerShip(rack, true);
            if (!((shop.invElement != null && CookingGameplay.RoomMove(rack, shop.invElement))
                || (shop.backInvinvElement != null && CookingGameplay.RoomMove(rack, shop.backInvinvElement))))
            {
                rack.Destroy();
                overflow.Add(CookingGameplay.PlateRackId);
            }
        }

        string[] starterIds =
        {
            ChefManualId,
            "sign_food",
            CardId,
            CookingGameplay.PlateChipId,
            "printer_plastic",
            "printer_plastic",
            CookingGameplay.FryingPanId,
            "kitchen_knife",
            CookingGameplay.BoardId,
            CookingGameplay.SpatulaId,
            CookingGameplay.BasicPantryPackId,
            "cooking_starch_root",
            "cooking_starch_root",
            "cooking_meat_brick"
        };

        foreach (var id in starterIds)
        {
            if (id == "sign_food" && shop.HaveItem("sign_food")) continue;
            var item = SpawnGrant(id);
            if (item == null) { overflow.Add(id); continue; }
            ModHelper.SetItemOwnerShip(item, true);
            bool placed = (shop.invElement != null && CookingGameplay.RoomMove(item, shop.invElement))
                || (shop.backInvinvElement != null && CookingGameplay.RoomMove(item, shop.backInvinvElement));
            if (!placed)
            {
                item.Destroy();
                overflow.Add(id);
            }
        }

        if (overflow.Count > 0) EnqueueCareerGrants(store, overflow);
        Debug.Log($"[COOKING_CAREER] started Chef scenario overflow={overflow.Count}");
    }

    internal static int KitchenTier(PlayerStore? store)
    {
        if (store == null) return 0;
        var data = store.ModData();
        int earned = data.TryGetValue(GrantedTierKey, out var saved) &&
            int.TryParse(saved, out int value) && value is >= 1 and <= 3 ? value : 0;
        if (earned == 3) return 3;
        var map = store.networkUpgrade;
        if (map != null)
        {
            if (map.TryGetValue(UpgradeKitchen3, out var u3) && u3.IsUnlocked()) return 3;
            if (map.TryGetValue(UpgradeKitchen2, out var u2) && u2.IsUnlocked()) return 2;
            if (earned >= 1) return earned;
            if (map.TryGetValue(UpgradeKitchen1, out var u1) && u1.IsUnlocked()) return 1;
        }
        // Backward compatibility: older 0.4.34 test saves that already bought the legacy guild permit
        // keep access automatically without losing items.
        if (earned >= 1) return earned;
        if (Permits(store) == Permit.Both) return 1;
        return 0;
    }

    internal static bool IsKitchenUnlocked(PlayerStore? store) => KitchenTier(store) >= 1;

    internal static int DisplayedChefTier(PlayerStore? store)
    {
        int tier = KitchenTier(store);
        if (tier <= 0 || store == null || !ReferenceEquals(store, PlayerStore.Instance) ||
            EmporiumEntry.Instance?.showcaseElement == null)
            return 0;
        if (tier >= 3 && ShowcaseHelper.IsShowcaseContainItemById(ChefCert3Id)) return 3;
        if (tier >= 2 && ShowcaseHelper.IsShowcaseContainItemById(ChefCert2Id)) return 2;
        if (ShowcaseHelper.IsShowcaseContainItemById(ChefCert1Id) ||
            ShowcaseHelper.IsShowcaseContainItemById(LicenseId))
            return 1;
        return 0;
    }

    internal static bool IsFoodSignDisplayed(PlayerStore? store) =>
        store != null && ReferenceEquals(store, PlayerStore.Instance) &&
        EmporiumEntry.Instance?.showcaseElement != null &&
        ShowcaseHelper.IsShowcaseContainItemById("sign_food");

    internal static bool HasFixtureTierAccess(PlayerStore? store, Fixture part)
    {
        int tier = KitchenTier(store);
        return part switch
        {
            Fixture.Worktop or Fixture.Hood or Fixture.Monitor or Fixture.Camera => tier >= 1,
            Fixture.Shelf or Fixture.Fridge or Fixture.Oven => tier >= 2,
            Fixture.SecondStove or Fixture.Sensor1 or Fixture.Sensor2 => tier >= 3,
            _ => false
        };
    }

    private static void SyncLegacyKitchenUnlock(PlayerStore store)
    {
        if (KitchenTier(store) >= 1) return;
        bool hadLegacyActivity = Permits(store) == Permit.Both
            || wall.Installed != Fixture.None
            || recovery?.HasKitchenContents(PrefixKey, CookingGameplay.StoveId) == true;
        if (!hadLegacyActivity) return;
        if (store.networkUpgrade != null && store.networkUpgrade.TryGetValue(UpgradeKitchen1, out var u1))
        {
            u1.state = 2;
            if (!store.ModData().ContainsKey(GrantedTierKey))
            {
                EnqueueCareerGrants(store, new[] { ChefManualId, ChefCert1Id });
                store.ModData()[GrantedTierKey] = "1";
            }
            Debug.Log("[COOKING_CAREER] migrated legacy kitchen save to Tier 1");
        }
    }

    private static void OnKitchenTierUnlocked(int tier)
    {
        var store = PlayerStore.Instance;
        if (store == null) return;
        var data = store.ModData();
        int prevGranted = 0;
        if (data.TryGetValue(GrantedTierKey, out var raw)) int.TryParse(raw, out prevGranted);

        int nextDay = Math.Max(1, StoreStation.GetDayCounter()) + 1;
        data[RetiredChefDueKey] = nextDay.ToString();

        var items = new List<string>();
        if (tier >= 1 && prevGranted < 1)
        {
            // Mark legacy permit flag so camera gift and legacy checks stay consistent.
            data[PermitKey] = ((int)Permit.Both).ToString();
            items.Add(ChefManualId);
            items.Add(ChefCert1Id);
            items.Add(CardId);
            items.Add(CookingGameplay.FryingPanId);
            items.Add(CookingGameplay.PlateId);
            items.Add(CookingGameplay.PlateId);
            items.Add(CookingGameplay.SaltId);
            items.Add(CookingGameplay.OilId);
            items.Add("cooking_starch_root");
            items.Add("cooking_starch_root");
            if (EmporiumEntry.Instance != null && !EmporiumEntry.Instance.HaveItem("sign_food"))
                items.Add("sign_food");
            ModHelper.SetModDataBool(ModEntry.Id, Delivered, true);
            ModHelper.SetModDataBool(ModEntry.Id, Met, true);
            data[PaperReceipt(LicenseId)] = "1";
        }
        if (tier >= 2 && prevGranted < 2)
        {
            items.Add(ChefCert2Id);
            if (EmporiumEntry.Instance == null || !EmporiumEntry.Instance.HaveItem(CookingGameplay.PackagerId))
                items.Add(CookingGameplay.PackagerId);
            store.ModData()[PrefixKey + "tier2.packager.v1"] = "1";
        }
        if (tier >= 3 && prevGranted < 3)
        {
            items.Add(ChefCert3Id);
        }

        if (tier > prevGranted) data[GrantedTierKey] = tier.ToString();
        if (items.Count > 0) EnqueueCareerGrants(store, items);

        if (!ready && !failed && !awaitingInventory && ReferenceEquals(store, owner))
        {
            // A normal career has no room until this purchase. The inventory
            // already exists when a player buys the network upgrade in store.
            Load();
            CompleteLoad();
        }
        else if (ready && ReferenceEquals(store, owner))
        {
            RegisterPhone(store);
            DeliverPendingCareerItems(store);
            dirty = true;
        }
        Debug.Log($"[COOKING_CAREER] unlocked tier={tier} nextRetiredChefDay={nextDay} queued={items.Count}");
    }

    private static void EnqueueCareerGrants(PlayerStore store, IEnumerable<string> ids)
    {
        var list = ReadPendingGrants(store);
        list.AddRange(ids);
        WritePendingGrants(store, list);
    }

    private static List<string> ReadPendingGrants(PlayerStore store)
    {
        if (!store.ModData().TryGetValue(PendingGrantKey, out var raw) || string.IsNullOrWhiteSpace(raw))
            return new List<string>();
        return raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static void WritePendingGrants(PlayerStore store, List<string> list)
    {
        if (list.Count == 0) store.ModData().Remove(PendingGrantKey);
        else store.ModData()[PendingGrantKey] = string.Join(",", list);
    }

    private static GameItem? SpawnGrant(string id)
    {
        // Native SpawnItem may return a placeholder with identifier "0".
        // Missing factories leave the grant pending, never a placeholder item.
        try
        {
            if (DirectoryMaster.GetFactory<GameItem>(id) == null) return null;
            var item = ModHelper.SpawnItem(id);
            if (item != null && item.identifier == id) return item;
            item?.Destroy();
        }
        catch (Exception error) { Debug.LogWarning($"[COOKING_CAREER] grant {id}: {error.Message}"); }
        return null;
    }

    internal static void DeliverPendingCareerItems(PlayerStore store)
    {
        if (deliveringGrants || awaitingInventory || (failed && ReferenceEquals(owner,store))) return;
        deliveringGrants = true;
        try { DeliverCareerQueue(store); }
        finally { deliveringGrants = false; }
    }

    private static void AcknowledgeGrant(PlayerStore store, string id)
    {
        // Native callbacks can append rewards. Remove one occurrence from the live queue.
        var current = ReadPendingGrants(store);
        if (current.Remove(id)) WritePendingGrants(store, current);
    }

    private static void DeliverCareerQueue(PlayerStore store)
    {
        DeliverTestBoxes(store);
        const string BackfillPackagerKey = PrefixKey + "tier2.packager.v1";
        if (KitchenTier(store) >= 2 && !store.ModData().ContainsKey(BackfillPackagerKey))
        {
            store.ModData()[BackfillPackagerKey] = "1";
            if (EmporiumEntry.Instance == null || !EmporiumEntry.Instance.HaveItem(CookingGameplay.PackagerId))
                EnqueueCareerGrants(store, new[] { CookingGameplay.PackagerId });
        }
        var pending = ReadPendingGrants(store);
        if (pending.Count == 0) return;
        var shop = EmporiumEntry.Instance;
        if (shop == null) return;

        // Older saves can contain one manual request per phone call. Only this grant is single-copy.
        bool manualHandled = pending.Contains(ChefManualId) && shop.HaveItem(ChefManualId);
        foreach (var id in pending)
        {
            if (id == ChefManualId)
            {
                if (manualHandled) { AcknowledgeGrant(store, id); continue; }
                manualHandled = true;
            }
            var item = SpawnGrant(id);
            if (item == null) continue;
            try
            {
                if (id == CookingGameplay.ChefStorageBayId) ItemFeatureHelper.SetShabby(item);
                if (id == CookingGameplay.PlateRackId) CookingGameplay.SetPlateRackCount(item, 4);
                ModHelper.SetItemOwnerShip(item, true);
                if (shop.backInvinvElement != null) CookingGameplay.RoomMove(item, shop.backInvinvElement);
                if (item.parentInventory == null && shop.invElement != null) CookingGameplay.RoomMove(item, shop.invElement);
                if (item.parentInventory == null && bench?.Grid != null) CookingGameplay.RoomMove(item, bench.Grid);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[COOKING_CAREER] interrupted grant {id}: {error.Message}");
                return;
            }
            finally
            {
                // UncheckedAccept has hooks both before and after attaching the item.
                // Only native ownership settles a grant, even when a hook throws.
                if (item.parentInventory != null) AcknowledgeGrant(store, id);
                else item.Destroy();
            }
        }
    }

    internal static void AddRetiredChefVisit(StoreClientManager manager, PlayerStore store)
    {
        int tier = KitchenTier(store);
        if (tier < 1) return;
        if (manager.clientStack.Any(c => c.identifier == RetiredChefId)) return;

        int day = Math.Max(1, StoreStation.GetDayCounter());
        var data = store.ModData();
        int lastDay = 0;
        if (data.TryGetValue(RetiredChefLastDayKey, out var lastRaw)) int.TryParse(lastRaw, out lastDay);
        if (lastDay == day) return;

        int dueDay = 0;
        if (data.TryGetValue(RetiredChefDueKey, out var dueRaw)) int.TryParse(dueRaw, out dueDay);
        bool firstVisitDue = dueDay > 0 && day >= dueDay;
        bool weeklyVisit = day % 7 == RetiredChefWeekday && !OutOfStockSignHelper.IsTurnedAway(RetiredChefId);
        if (!firstVisitDue && !weeklyVisit) return;

        const string name = "退休厨师";
        var client = new StoreClient
        {
            identifier = RetiredChefId,
            displayName = name,
            spriteName = SpriteDict.GetRandomChefSpriteName(),
            clientFaction = StoreClient.FACTION_LOWER,
            nonShootable = true,
            clientIntent = StoreClient.ClientIntent.SELL,
            cooldown = 0
        };
        ModHelper.SetClientSource(client, ModEntry.Id);
        StoreClientFactionSetup.InitLowerLevelCitizen(client);
        // Match vanilla retired specialist suppliers (retired_gunsmith / retired_aquafarmer / retired_chemist):
        // use supplier merchant markup ("premiumBuy15") rather than SetWholesale.
        client.clientItemFeatureBuying.Add("premiumBuy15");
        // Use the same localized greeting and trading responses as retired specialists.
        bool stocked = false;
        var expectedStore = store;
        client.mainDialogue.SetText(client.displayName, LocHelper.GetLocalizedDialogue("dialog_retired_generic_1")).SetEndAction(() =>
        {
            if (stocked || !PlayerStore.HasInstance || !ReferenceEquals(expectedStore, PlayerStore.Instance) ||
                !ReferenceEquals(CookingGameplay.AtCounter(), client))
                return;
            stocked = true;
            data[RetiredChefLastDayKey] = day.ToString();
            if (firstVisitDue) data.Remove(RetiredChefDueKey);
            StockRetiredChefTable(expectedStore, KitchenTier(expectedStore));
            client.OnIntroduced();
        });

        client.AddBasicDialog();
        client.CompleteClientCreation();
        manager.TryAddClient(client, true);
        Debug.Log($"[COOKING_CHEF] queued retired_chef day={day} tier={tier} due={firstVisitDue} weekly={weeklyVisit}");
    }

    private static void StockRetiredChefTable(PlayerStore store, int tier)
    {
        var stock = new List<string>
        {
            // Tier 1 cookware, Chef Storage Bay, Plate Rack, 3D Plate Chip, vanilla knife & core staples
            CookingGameplay.ChefStorageBayId,
            CookingGameplay.PlateRackId,
            CookingGameplay.CupRackId,
            CookingGameplay.BottleRackId,
            CookingGameplay.PlateChipId,
            CookingGameplay.JuicerId,
            CookingGameplay.MixerId, CookingGameplay.MincerId, CookingGameplay.TemperId,
            CookingGameplay.DrinkChipId,
            CookingGameplay.DrinkCupId,
            CookingGameplay.DrinkBottleId,
            "printer_plastic",
            "printer_plastic",
            CookingGameplay.FryingPanId,
            CookingGameplay.PlateId,
            CookingGameplay.PlateId,
            "kitchen_knife",
            CookingGameplay.BoardId,
            CookingGameplay.SpatulaId,
            CookingGameplay.BasicPantryPackId,
            "cooking_starch_root",
            "cooking_meat_brick"
        };

        // Offer dough tools before the miscellaneous stock.
        // A full countertop otherwise makes the last entries permanently unavailable.
        var dough = new List<string> { "cooking_dough_basin","cooking_dough_roller",
            "cooking_dough_scraper","cooking_dough_film", PreparationRules.FlourId,"wine_yeast" };
        if (tier>=2)dough.AddRange(new[] {CookingGameplay.SteamerId,CookingGameplay.LidId,
            "cooking_dough_bench","cooking_dough_wheat_flour"});
        if (tier>=3)dough.Add("cooking_dough_kneader");
        if (EmporiumEntry.Instance != null && !EmporiumEntry.Instance.HaveItem(DoughManualId))
            dough.Insert(0, DoughManualId);
        stock.InsertRange(0,dough);
        stock.InsertRange(0,new[]{CookingGameplay.ColdTrayId,CookingGameplay.PreserveJarId,"wine_bottle","cooking_hydro_apple"});
        stock.InsertRange(0,new[]{CookingGameplay.GrillId,CookingGameplay.BrushId,CookingGameplay.SkewerId,
            CookingGameplay.SkewerId,"cooking_soy"});
        if (EmporiumEntry.Instance != null && !EmporiumEntry.Instance.HaveItem(ChefManualId))
            stock.Add(ChefManualId);

        if (tier >= 2)
        {
            stock.Add("kitchen_cleaver");
            stock.Add(CookingGameplay.WokId);
            stock.Add(CookingGameplay.StewPotId);
            stock.Add(CookingGameplay.LidId);
            stock.Add(CookingGameplay.BowlId);
            stock.Add(CookingGameplay.LadleId);
            stock.Add(CookingGameplay.PackagerId);
            stock.Add(CookingGameplay.TrashModuleId);
            stock.Add(CookingGameplay.FinePantryPackId);
            stock.Add("cooking_potassium_salt");
        }

        if (tier >= 3)
        {
            stock.Add(CookingGameplay.BoilingPotId);
            stock.Add(CookingGameplay.FinePantryPackId);
            stock.Add("cooking_crystal_honey_ant");
            stock.Add("cooking_star_truffle");
        }

        foreach (var id in stock)
        {
            var item = ModHelper.SpawnItem(id);
            if (item == null) continue;
            if (!store.TryAddDirectSellingItemToTable(item, false, false, false, 0) && item.parentInventory == null)
                item.Destroy();
        }
    }
}

[HarmonyPatch(typeof(WildNetworkUI), nameof(WildNetworkUI.Open))]
internal static class KitchenNetworkEnsureOpenPatch
{
    private static void Prefix()
    {
        WallPreview.EnsureKitchenNetworkUpgradesRegistered();
    }
}

/// <summary>
/// Expands vanilla Scavenger Food Seller and Thief Food Seller loot pools (including visits
/// attracted by the vanilla Food Neon Sign "sign_food") with tiered Deep Space Kitchen
/// ingredients and seasonings once the Kitchen career is unlocked.
/// </summary>
[HarmonyPatch(typeof(StoreClientListSupplier))]
internal static class VanillaFoodPoolExpansionPatch
{
    private static readonly string[] ScavTier1 =
    {
        "cooking_starch_root", "cooking_meat_brick", "cooking_synthetic_flour",
        "cooking_vat_egg", "cooking_dry_noodle", "cooking_snack_bean",
        CookingGameplay.BasicPantryPackId
    };

    private static readonly string[] ScavTier2 =
    {
        "cooking_sugar_pod", "cooking_hot_grain", "cooking_meat_fungus",
        "cooking_red_tomato", "cooking_space_yogurt", "cooking_pepper_mix",
        "cooking_bean_curd", "cooking_rice_cake", CookingGameplay.FinePantryPackId
    };

    private static readonly string[] ScavTier3 =
    {
        "cooking_earth_apple", "cooking_star_truffle", CookingGameplay.FinePantryPackId
    };

    private static readonly string[] ThiefTier1 =
    {
        "cooking_meat_brick", "cooking_blood_tofu", "cooking_vat_fillet",
        "cooking_space_paste", CookingGameplay.BasicPantryPackId
    };

    private static readonly string[] ThiefTier2 =
    {
        "cooking_stimulant_pepper", "cooking_dream_moss", "cooking_dream_fruit",
        "cooking_stolen_paste", "cooking_fermented_dream_cap", "cooking_radioactive_salt"
    };

    private static readonly string[] ThiefTier3 =
    {
        "cooking_memory_jelly", "cooking_crystal_honey_ant", CookingGameplay.FinePantryPackId,
        "cooking_star_truffle"
    };

    [HarmonyPatch(nameof(StoreClientListSupplier.AddScavFoodStock))]
    [HarmonyPostfix]
    private static void AppendScavKitchenStock()
    {
        if (!PlayerStore.HasInstance) return;
        int tier = WallPreview.KitchenTier(PlayerStore.Instance);
        if (tier < 1) return;
        AddPoolRolls(ScavTier1, rolls: 3, chance: 55, stolen: false);
        if (tier >= 2) AddPoolRolls(ScavTier2, rolls: 2, chance: 45, stolen: false);
        if (tier >= 3) AddPoolRolls(ScavTier3, rolls: 1, chance: 35, stolen: false);
    }

    [HarmonyPatch(nameof(StoreClientListSupplier.AddThiefFoodStock))]
    [HarmonyPostfix]
    private static void AppendThiefKitchenStock()
    {
        if (!PlayerStore.HasInstance) return;
        int tier = WallPreview.KitchenTier(PlayerStore.Instance);
        if (tier < 1) return;
        AddPoolRolls(ThiefTier1, rolls: 2, chance: 50, stolen: true);
        if (tier >= 2) AddPoolRolls(ThiefTier2, rolls: 2, chance: 45, stolen: true);
        if (tier >= 3) AddPoolRolls(ThiefTier3, rolls: 1, chance: 35, stolen: true);
    }

    private static void AddPoolRolls(string[] pool, int rolls, int chance, bool stolen)
    {
        var store = PlayerStore.Instance;
        if (store == null || pool.Length == 0) return;
        for (int i = 0; i < rolls; i++)
        {
            if (!RNG.Roll(chance)) continue;
            string id = pool[RNG.GetRandomIntExculsive(0, pool.Length)];
            var item = ModHelper.SpawnItem(id);
            if (item == null) continue;
            if (!store.TryAddDirectSellingItemToTable(item, false, stolen, false, 0) && item.parentInventory == null)
                item.Destroy();
        }
    }
}
#endif
