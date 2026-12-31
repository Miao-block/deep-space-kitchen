#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string CardId = "cooking_repair_card";
    private const string VisitorId = ModEntry.Id + ".kitchen_mechanic";
    private const string Met = "repair_card.met.v1";
    private const string Delivered = "repair_card.delivered.v1";

    internal static void RegisterRepairCard(ModItemDirectory directory)
    {
        RegisterGuildPapers(directory);
        directory.Add(CardId, () =>
        {
            var card = ItemDirectory.CreateEmptyItem(CardId);
            card.SetName("厨具维修工的名片").SetSpriteAndShapeFromMod(ModEntry.Id, CardId).SetValue(0);
            card.shortDescription = "下城区维修站，打开名片查看本店维修电话。";
            card.flavorText = "背面用铅笔写着一行小字：上门费已算在报价里。";
            card.SetGameItemType("DOCUMENT");
            card.EnableTag("IMPORTANT_TAG", false);
            AudioHelper.InitCartonCard(card);
            card.canActivateSlotItemFunc = (_,_,_) => true;
            card.mayActivateSlotItemFunc = (_,_,_) => true;
            card.onActivateSlotItemFunc = (_,_,_) => OpenRepairCard();
            return card;
        });
    }

    private static void OpenRepairCard()
    {
        if (ModHelper.IsPaperOpen(ModEntry.Id, CardId)) return;
        if (PaperBookRegistry.Find(ModEntry.Id, CardId) == null)
        {
            var data = ContactCard(CardId, Service, Repairs.Phone, false);
            ModHelper.RegisterPaperBook(ModEntry.Id, data);
        }
        ModHelper.OpenPaper(ModEntry.Id, CardId);
    }

    private static PaperBookData ContactCard(string id, string title, long phone, bool guild)
    {
        var book = StationPaper(id, title, card: true);
        var slots = book.pages[0].slots;
        string number = phone > 0 ? phone.ToString() : "线路占用";
        slots["name"] = title + "　" + number;
        slots["role"] = guild ? "厨师协会转交　·　补领手册" : "厨具维修工　·　报价含上门费";
        slots["contact"] = guild
#if COOKING_DISABLE_GRAIN_EXCHANGE
            ? "来电可补领《深空厨师手册》。\n厨具和调料找退休厨师。"
#else
            ? "发芽麦粒自然发酵，可寄换高度粮食酒。\n后柜台只放一瓶纯麦原酒，背包留 1×2 格。"
#endif
            : "台面　排风　监测屏　墙架\n冰箱　烤箱　灶台传感器";
        return book;
    }

    internal static void CloseRepairCard()
    {
        CloseGuildPapers();
        if (ModHelper.IsPaperOpen(ModEntry.Id, CardId)) ModHelper.ClosePaper(ModEntry.Id, CardId);
        PaperBookRegistry.Unregister(PaperBookRegistry.FullId(ModEntry.Id, CardId));
        PaperAssetCatalogFallbackPatch.Release();
    }

    private static bool ServiceAvailable(PlayerStore? store) => ready && connected && store != null &&
        ReferenceEquals(store, owner) && store.PhoneClientDict.TryGetValue(Repairs.Phone, out var number)
        && number.dialogFuncId == ServiceKey;

    private static bool Flag(string key) => ModHelper.GetModDataBool(ModEntry.Id, key, false);
    private static void Deliver(PlayerStore store)
    {
        if (Flag(Delivered) || !ServiceAvailable(store)) return;
        var counter = EmporiumEntry.Instance?.backInvinvElement;
        if (counter == null) return;
        var card = ModHelper.SpawnItem(CardId);
        if (card == null) return;
        ModHelper.SetItemOwnerShip(card, true);
        // The game's supplier-card reward destroys unplaced items. Check capacity first.
        if (counter.TryFindOneValidInventorySlot(card) == null)
        {
            card.Destroy();
            return;
        }
        store.AddDirectToWeightedTable(card, true);
        if (!counter.childItems.Contains(card)) return;
        ModHelper.SetModDataBool(ModEntry.Id, Delivered, true);
        UnityEngine.Debug.Log("[COOKING_REPAIR] card delivered");
    }

    internal static void AddRepairVisit(StoreClientManager manager)
    {
        var store = PlayerStore.Instance;
        if (!ready || !ReferenceEquals(store, owner) || store == null) return;
        if (!IsKitchenUnlocked(store)) return;
        AddGuildVisit(manager, store);
        if (Flag(Met))
        {
            Deliver(store);
            return;
        }
        if (!ServiceAvailable(store) || Flag(Delivered)) return;
        const string name = "厨具维修工";
        var client = new StoreClient {
            identifier = VisitorId, displayName = name, clientIntent = StoreClient.ClientIntent.DIALOGUE,
            clientFaction = StoreClient.FACTION_LOWER, spriteName = SpriteDict.GetRandomEngSpriteName(),
            cooldown = 0
        };
        ModHelper.SetClientSource(client, ModEntry.Id);
        bool finished = false;
        client.mainDialogue.SetText(name, "你好，我是王尔德介绍过来的维修工。听说你刚接手了这间带后厨的铺子？")
            .NextDialogue().SetText(name, "台面坏的那半边我能补，头顶的通风口也能改成抽油烟机。开久了，总得给油烟留条出路。")
            .NextDialogue().SetText(name, $"什么时候想修，直接打名片上的电话 {Repairs.Phone} 就行。名片放你柜台上了。")
            .SetEndAction(() =>
            {
                if (finished || !ReferenceEquals(store, PlayerStore.Instance)
                    || !ReferenceEquals(store.currentClientInstance?.GetClientBlueprint(), client)) return;
                finished = true;
                try
                {
                    if (ServiceAvailable(store))
                    {
                        ModHelper.SetModDataBool(ModEntry.Id, Met, true);
                        Deliver(store);
                    }
                }
                finally
                {
                    DialogUIManager.Instance.CurrentClientLeave(0.3f);
                }
            });
        client.CompleteClientCreation(false);
        manager.TryAddClient(client, true);
        UnityEngine.Debug.Log($"[COOKING_REPAIR] queued={manager.clientStack.Contains(client)}");
    }
}
#endif

