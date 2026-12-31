using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string PasteRemaining = ModEntry.Id + ".paste_remaining";
    private const string PasteId = "cooking_space_paste";
    private const int PasteCapacity = 6;

    private static GameItem MakeStolenPaste()
    {
        var bucket = MakeTool("cooking_stolen_paste", "失窃太空营养膏桶",
            "拖到锅上挤一份，或使用桶取出一份。包装上的失物招领电话已经刮掉了。");
        SetPasteLeft(bucket, PasteCapacity);
        // Keep the native theft state on the original container. A serving is
        // ordinary paste, not a new stolen transaction or a second stolen bucket.
        StolenHelper.InitStolenItem(bucket, 0);
        bucket.onLoaded += RefreshPasteLabel;
        bucket.canActivateSlotItemFunc = (_, _, _) => CanUsePaste(bucket);
        bucket.mayActivateSlotItemFunc = (_, _, _) => CanUsePaste(bucket);
        bucket.onActivateSlotItemFunc = (_, _, _) => DispensePaste(bucket, null);
        return bucket;
    }

    private static void RefreshPasteLabel(GameItem bucket) =>
        bucket.SetName($"失窃太空营养膏桶 · {bucket.ReadTagInt(PasteRemaining)}/{PasteCapacity}");

    private static void SetPasteLeft(GameItem bucket, int count)
    {
        bucket.ModifyTag(PasteRemaining, tag => tag.Enable().SetInt(count), false);
        bucket.SetValue(PantryFoods[PasteId].Value * count);
        RefreshPasteLabel(bucket);
    }

    private static bool CanUsePaste(GameItem bucket) =>
        bucket.identifier == "cooking_stolen_paste" && bucket.unitCount == 1 &&
        bucket.ReadTagInt(PasteRemaining) is > 0 and <= PasteCapacity &&
        GeneralHelper.IsItemEffectivelyOwned(bucket) && !ItemPinHelper.IsPinned(bucket);

    static partial void TracePaste(GameItem bucket, GameItem portion, int before, GameItem? wok);

    private static bool DispensePaste(GameItem bucket, GameItem? wok)
    {
        if (!CanUsePaste(bucket)) return false;
        int count = bucket.ReadTagInt(PasteRemaining);
        var portion = ModHelper.SpawnItem(PasteId);
        if (portion == null) return false;
        if (wok == null)
        {
            if (!TryPlaceKitItem(portion)) return false;
        }
        else
        {
            ModHelper.SetItemOwnerShip(portion, true);
            if (!TryDrop(wok, portion))
            {
                portion.Destroy();
                return false;
            }
        }
        SetPasteLeft(bucket, count - 1);
        TracePaste(bucket, portion, count, wok);
        return true;
    }
}
