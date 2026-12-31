using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string CharcoalId = "cooking_charcoal";
    private const string CharcoalTag = ModEntry.Id + ".charcoal.v1";

    private static GameItem MakeCharcoal()
    {
        var item = MakeTool(CharcoalId, "焦炭", "投入锅中，占一个调料位，增加苦味。");
        item.SetGameItemType(TypeHelper.NOT_FOR_RESALE);
        return item.SetStack(1);
    }

    private static FinishedPortion? ReadCharcoal(GameItem item)
    {
        if (item.identifier != CharcoalId || item.unitCount != 1)
            return null;
        try
        {
            return CharcoalPlan.Read(item.ReadTagString(CharcoalTag));
        }
        catch (Exception error)
        {
            log?.Log($"[COOKING_CHARCOAL_RESTORE_FAILED] {error.Message}");
            return null;
        }
    }

    private static void WriteCharcoal(GameItem item, FinishedPortion charcoal)
    {
        bool restricted = CookedFoodLaw.EvaluatePrototype(charcoal) == CookedFoodLegalStatus.MildViolation;
        if (restricted)
            ContrabandHelper.InitContrabandItem(item, 1);
        item.SetValue(0);
        item.shortDescription = $"由{string.Join("、", charcoal.Sources)}烧制，占一个调料位。" +
            $"苦味 {charcoal.Tastes["苦味"]:0.###} 点。" + (restricted ? "轻度违法。" : "");
        item.ModifyTag(CharcoalTag, tag => tag.Enable().SetString(JsonConvert.SerializeObject(charcoal.CaptureState())), false);
        ModHelper.SetItemOwnerShip(item, true);
    }

    internal static bool TryExtractCharcoal(GameItem wok, IngredientSlot slot, out string message)
    {
        message = "原料还未烧透，或锅内记录已变动。";
        var shop = EmporiumEntry.Instance;
        if (shop == null || !GeneralHelper.IsItemEffectivelyOwned(wok) ||
            !woks.TryGetValue(wok, out var binding) || binding.Unreadable || binding.Servings.Count != 0 ||
            binding.Pan.IsCovered || !binding.Pan.CanExtractCharcoal(slot) || !CheckNativeParts(wok, binding))
            return false;
        var native = binding.Storage.childItems.Single(item => item.ReadTagInt(PartTag) == (int)slot + 1);
        var original = binding.Pan;
        var previousParts = binding.ExpectedParts;
        int previousChoice = binding.PortionChoice;
        GameItem? output = null;
        bool saving = false;
        string errorMessage = "后柜台和背包放不下焦炭，原料留在锅里。";

        bool Store(FinishedPortion charcoal)
        {
            output = ModHelper.SpawnItem(CharcoalId);
            if (output == null)
            {
                errorMessage = "未能生成焦炭，原料留在锅里。";
                return false;
            }
            WriteCharcoal(output, charcoal);
#if COOKING_WALL
            if (WallPreview.TryPlaceOnBench(wok, output)) return true;
#endif
            return MoveItem(output, shop.backInvinvElement) || MoveItem(output, shop.invElement);
        }

        bool Detach()
        {
            errorMessage = "取炭失败，原料留在锅里。";
            bool locked = binding.Storage.overrideLockRemove;
            binding.Storage.overrideLockRemove = false;
            try
            {
                return binding.Storage.Expel(native);
            }
            finally
            {
                binding.Storage.overrideLockRemove = locked;
            }
        }

        void Commit(Pan staged)
        {
            if(!WithRetiredSpices(binding,staged,()=>SaveCharcoal(staged)))
                throw new InvalidOperationException("Charcoal seasoning mismatch.");
        }

        bool SaveCharcoal(Pan staged)
        {
            binding.Pan = staged;
            binding.ExpectedParts = CaptureNativeParts(binding);
            if (!NativePartsMatch(binding, binding.ExpectedParts))
                throw new InvalidOperationException("Charcoal inventory mismatch.");
            saving = true;
            Save(wok, staged);
            return true;
        }

        void Rollback()
        {
            binding.Pan = original;
            binding.ExpectedParts = previousParts;
            binding.PortionChoice = previousChoice;
            if (output != null)
                DiscardOutputs(new List<GameItem> { output });
            if (!binding.Storage.childItems.Contains(native))
                RestoreNativeParts(binding, new List<GameItem> { native });
            if (!binding.Unreadable && CheckNativeParts(wok, binding) && saving)
                Save(wok, original);
        }

        try
        {
            if (!CharcoalPlan.TryExtract(original, slot, Store, Detach, Commit, Rollback))
            {
                message = errorMessage;
                return false;
            }
        }
        catch (Exception error)
        {
            log?.Log($"[COOKING_CHARCOAL_FAILED] {error.Message}");
            message = "取炭中断，请核对锅内原料和背包。";
            return false;
        }
        native.Destroy();
        message = "已取出一份焦炭，可拖入锅内调味。";
        return true;
    }
}
