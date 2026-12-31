namespace ProbablyStolenCooking.Integration;

// Fictional station recipe. The native waste item stays intact. Only the
// kitchen tracks how many servings can still be drawn from that one item.
internal static partial class CookingGameplay
{
    private const string WasteSample = ModEntry.Id + ".waste_sample.v1";
    private const int WasteDoses = 32;
    private const string WasteLeft = ModEntry.Id + ".waste_left.v1";
    private const string WasteId = "nuclear_waste";
    private const string PotassiumSaltId = "cooking_potassium_salt";
    private const string RadioSaltId = "cooking_radioactive_salt";
    private const string HotSaltId = "cooking_volatile_salt";

    private static GameItem MakeReactorSeasoning(string id, SeasoningDefinition data)
    {
        if (id == PotassiumSaltId)
            return MakeFood(id, data.Name, "咸中带苦。可直接调味，也可整包拖到盛有废料的碗上。", id, data.Value);

        // The old black-market seasoning already tasted bitter. Preserve it as
        // the potassium variant and use a separate ID for the incident variant.
        var item = ItemDirectory.CreateEmptyItem(id);
        item.SetName(data.Name).SetSpriteAndShapeFromMod(ModEntry.Id, id).SetValue(data.Value);
        void Label(GameItem salt)
        {
            salt.shortDescription = id == HotSaltId
                ? "食盐版。咸味，轻度违法。协会的事故登记表跟这包盐一起发。"
                : "钾盐版。咸味、苦味，轻度违法。免填事故登记表。";
            ContrabandHelper.InitContrabandItem(salt, 1);
        }
        Label(item);
        item.onLoaded += Label;
        return item;
    }

    private static int DosesRemaining(GameItem item) =>
        item.IsTag(WasteLeft) ? item.ReadTagInt(WasteLeft) : WasteDoses;

    private static bool AvailableForMixing(GameItem item) =>
        GeneralHelper.IsItemEffectivelyOwned(item) && !ItemPinHelper.IsPinned(item) &&
        item.parentInventory is { } inv && !inv.IsRemoveLocked() && inv.childItems.Contains(item) &&
        item.MayRemove() && item.MaxNumRemove() >= 1;

    private static bool CanMixInBowl(GameItem input, GameItem bowl)
    {
        if (bowl.identifier != BowlId || bowl.unitCount != 1 || !AvailableForMixing(bowl) ||
            !AvailableForMixing(input)) return false;
        if (input.identifier == WasteId)
            return input.unitCount == 1 && DosesRemaining(input) is > 0 and <= WasteDoses && EmptyBowl(bowl);
        return input.identifier is SaltId or PotassiumSaltId && input.unitCount > 0 && SpiceLeft(input) == SpiceUses &&
            bowl.IsTag(WasteSample) && !bowl.IsTag(WaterHelper.LIQUID_CONTAINER_TAG);
    }

    static partial void TraceSample(GameItem drum, GameItem bowl, int before, int after);
    static partial void TraceMix(GameItem input, GameItem bowl, int before, GameItem product);

    private static bool MixInBowl(GameItem input, GameItem bowl)
    {
        if (!CanMixInBowl(input, bowl)) return false;
        if (input.identifier == WasteId)
        {
            int left = DosesRemaining(input) - 1;
            // WaterHelper.TransferLiquid and the pot both check this flag.
            // Reserve an empty bowl without inventing any liquid component.
            bowl.DisableTag(WaterHelper.LIQUID_CONTAINER_TAG, false);
            bowl.ModifyTag(WasteSample, t => t.Enable().SetInt(left), false);
            input.ModifyTag(WasteLeft, t => t.Enable().SetInt(left), false);
            RefreshBowl(bowl);
            TraceSample(input, bowl, left + 1, left);
            log?.Log($"[CookingBowl] sampled remaining={left}");
            return true;
        }

        var shop = EmporiumEntry.Instance;
        if (shop == null) return false;
        var product = ModHelper.SpawnItem(input.identifier == SaltId ? HotSaltId : RadioSaltId);
        if (product == null) return false;
        ModHelper.SetItemOwnerShip(product, true);
        // Require an empty slot, not a stack merge. A rejected removal can
        // then unwind just this one output without touching another item.
#if COOKING_WALL
        bool placed = WallPreview.ReceivingInKitchen
            ? WallPreview.ReceiveKitItem(product)
            : MoveItem(product, shop.backInvinvElement);
#else
        bool placed = MoveItem(product, shop.backInvinvElement);
#endif
        if (!placed && !MoveItem(product, shop.invElement))
        {
            product.Destroy();
            log?.Log("[CookingBowl] no space; both ingredients kept");
            return false;
        }
        int before = input.unitCount;
        if (input.unitCount > 1)
            input.SetUnitCount(input.unitCount - 1);
        else
        {
            if (input.parentInventory?.Expel(input) != true)
            {
                DiscardOutputs(new() { product });
                return false;
            }
            input.Destroy();
        }
        ReleaseWasteBowl(bowl);
        TraceMix(input, bowl, before, product);
        log?.Log($"[CookingBowl] mixed={product.identifier}");
        return true;
    }

    private static void ReleaseWasteBowl(GameItem bowl)
    {
        bowl.DisableTag(WasteSample, false);
        bowl.EnableTag(WaterHelper.LIQUID_CONTAINER_TAG, false);
        RefreshBowl(bowl);
    }

    private static bool CanReturnSample(GameItem bowl, GameItem drum) =>
        drum != null && drum.identifier == WasteId && drum.unitCount == 1 &&
        bowl.identifier == BowlId && bowl.unitCount == 1 && bowl.IsTag(WasteSample) &&
        !bowl.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) &&
        AvailableForMixing(bowl) && AvailableForMixing(drum) &&
        DosesRemaining(drum) is >= 0 and < WasteDoses;

    private static void ReturnSample(GameItem bowl, GameItem drum)
    {
        if (!CanReturnSample(bowl, drum)) return;
        int left = DosesRemaining(drum) + 1;
        drum.ModifyTag(WasteLeft, t => t.Enable().SetInt(left), false);
        ReleaseWasteBowl(bowl);
        TraceSample(drum, bowl, left - 1, left);
        log?.Log($"[CookingBowl] returned remaining={left}");
    }

    private static void BindWasteBowl(GameItem bowl)
    {
        // Compose with the game's existing delegates; regular bowls keep
        // native water, machine and explicit pour interactions.
        var may = bowl.mayItemTargetThisFunc;
        var can = bowl.canItemTargetThisFunc;
        var act = bowl.onItemTargetThisFunc;
        bool Recipe(GameItem source) => source.identifier is WasteId or SaltId or PotassiumSaltId;
        // GameItem.MayTarget/CanTarget veto on any explicit false. If the
        // original target delegate was absent, leave a sender's own action
        // to its own guard (notably WaterHelper and a carried pot). Never
        // invoke the sender twice or turn an inert object into a valid drop.
        bowl.mayItemTargetThisFunc = (source, target) => Recipe(source)
            ? CanMixInBowl(source, target) : !target.IsTag(WasteSample) &&
                (may?.Invoke(source, target) ??
                    (source.mayThisTargetItemFunc != null || source.mayItemTargetItemFunc != null));
        bowl.canItemTargetThisFunc = (source, target) => Recipe(source)
            ? CanMixInBowl(source, target) : !target.IsTag(WasteSample) &&
                (can?.Invoke(source, target) ??
                    (source.canThisTargetItemFunc != null || source.canItemTargetItemFunc != null));
        bowl.onItemTargetThisFunc = (source, target) =>
        {
            if (Recipe(source)) MixInBowl(source, target);
            else if (!target.IsTag(WasteSample)) act?.Invoke(source, target);
        };
        // While occupied the bowl cannot use native pour callbacks. A reverse
        // drag can undo a sample, even if there is no free slot for a product.
        var mayPour = bowl.mayThisTargetItemFunc;
        var canPour = bowl.canThisTargetItemFunc;
        var pour = bowl.onThisTargetItemFunc;
        bowl.mayThisTargetItemFunc = (src, dst) => src.IsTag(WasteSample)
            ? CanReturnSample(src, dst) : mayPour?.InvokeAllReduce(src, dst, InvokeFuncExtensions.BoolReduceOR) == true;
        bowl.canThisTargetItemFunc = (src, dst) => src.IsTag(WasteSample)
            ? CanReturnSample(src, dst) : canPour?.InvokeAllReduce(src, dst, InvokeFuncExtensions.BoolReduceOR) == true;
        bowl.onThisTargetItemFunc = (src, dst) =>
        {
            if (src.IsTag(WasteSample)) ReturnSample(src, dst);
            else pour?.Invoke(src, dst);
        };
        bowl.onLoaded += loaded =>
        {
            if (loaded.IsTag(WasteSample)) loaded.DisableTag(WaterHelper.LIQUID_CONTAINER_TAG, false);
        };
    }
}
