using System;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string PlateRackId = "cooking_plate_rack";
    internal const string PlateChipId = "cooking_plate_chip";
    private const string PlateRackCountTag = ModEntry.Id + ".plate_rack_count.v1";
    internal const int PlateRackMax = 20;
    private const long PlateRackBaseValue = 35L;
    private const long PlateUnitValue = 2L;

    internal static int GetPlateRackCount(GameItem rack) =>
        rack == null ? 0 : Math.Clamp(rack.ReadTagInt(PlateRackCountTag), 0, PlateRackMax);

    internal static void SetPlateRackCount(GameItem rack, int count)
    {
        if (rack == null) return;
        int clamped = Math.Clamp(count, 0, PlateRackMax);
        rack.ModifyTag(PlateRackCountTag, tag => tag.Enable().SetInt(clamped), false);
        rack.SetName(clamped > 0 ? $"盘子架（{clamped}/{PlateRackMax}）" : "盘子架（空）");
        rack.unitValue = PlateRackBaseValue + clamped * PlateUnitValue;
        // A rotated modern rack also looks 2x3. Use the unrotated saved shape.
        string key = rack.shape.width == 2 && rack.shape.height == 3
            ? "cooking_legacy_plate_rack" : PlateRackId;
        string sprite = key + "_n" + clamped;
        if (!(ModLoader.Mods?.Find(m => m.Manifest.ID == ModEntry.Id)?.Sprites.TryGetValue(sprite, out var icon) == true && icon != null))
            sprite = key;
        if (rack.spritePath != sprite || !rack.useSpriteFromMod)
        {
            rack.SetSprite(ModEntry.Id, sprite);
            rack.useSpriteFromMod = true;
        }
        rack.Validate();
    }

    private static GameItem MakePlateChip()
    {
        var chip = ItemDirectory.CreateEmptyItem(PlateChipId);
        chip.SetSpriteAndShapeFromMod(ModEntry.Id, PlateChipId);
        chip.SetName("3D打印芯片（×3 空盘）").SetValue(45);
        chip.shortDescription = "放入 3D 打印机芯片槽，消耗 1 份 3D 打印材料，一次打印 3 只 2×2 空盘。";
        chip.EnableTag("PRINTER_CHIP_TAG");
        MachineProgressHelper.SetSingleAdditionalRequiredItem(chip, "printer_plastic", 1);
        MachineProgressHelper.InitProgressSourceItem(chip, 16, PlateId, useDefaultTooltip: true, 3);
        AudioHelper.InitSmallModule(chip);
        return chip;
    }

    private static GameItem MakePlateRack()
    {
        var rack = ItemDirectory.CreateEmptyItem(PlateRackId);
        rack.SetSprite(ModEntry.Id, PlateRackId);
        rack.useSpriteFromMod = true;
        rack.SetShape(new GridShapeBuilder().SetDataFill(3, 2));
        rack.shortDescription = $"专用空盘收纳架，最多合并收纳 {PlateRackMax} 只空盘。\n拖空盘合并收纳；点击释放 1 只；拖到熟锅上可直接装盘。";
        rack.flavorText = "参考废料客的压缩整理思路改制的厨房立式盘架，省去大堆空盘占格子的烦恼。";
        rack.SetStack(1);
        SetPlateRackCount(rack, 0);

        rack.onLoaded += loaded => SetPlateRackCount(loaded, GetPlateRackCount(loaded));

        // Drag empty plate (or another loaded rack) onto this rack to merge
        rack.mayItemTargetThisFunc = (carried, targetRack) => CanMergeIntoPlateRack(carried, targetRack);
        rack.canItemTargetThisFunc = rack.mayItemTargetThisFunc;
        rack.onItemTargetThisFunc = (carried, targetRack) => TryMergeIntoPlateRack(carried, targetRack);

        // Drag loaded rack directly onto a ready wok to plate 1 serving using 1 stored plate
        rack.mayThisTargetItemFunc = (sourceRack, target) => CanPlateFromRack(sourceRack, target);
        rack.canThisTargetItemFunc = rack.mayThisTargetItemFunc;
        rack.onThisTargetItemFunc = (sourceRack, target) => TryPlateFromRack(sourceRack, target);

        // Activate / click rack to dispense 1 empty plate
        rack.canActivateSlotItemFunc = (curItem, _, _) =>
            GeneralHelper.IsItemEffectivelyOwned(curItem) && GetPlateRackCount(curItem) > 0;
        rack.mayActivateSlotItemFunc = rack.canActivateSlotItemFunc;
        rack.onActivateSlotItemFunc = (curItem, curInv, _) => DispensePlateFromRack(curItem, curInv);

        return rack;
    }

    private static bool CanMergeIntoPlateRack(GameItem carried, GameItem rack)
    {
        if (carried == null || rack == null || ReferenceEquals(carried, rack) ||
            KitchenDropTargets.Pinned(rack) || !KitchenDropTargets.CanTake(carried)) return false;
        if (!GeneralHelper.IsItemEffectivelyOwned(carried) || !GeneralHelper.IsItemEffectivelyOwned(rack)) return false;
        int count = GetPlateRackCount(rack);
        if (count >= PlateRackMax) return false;
        if (carried.identifier == PlateId && carried.unitCount == 1) return true;
        if (carried.identifier == PlateRackId && GetPlateRackCount(carried) > 0) return true;
        return false;
    }

    private static void TryMergeIntoPlateRack(GameItem carried, GameItem rack)
    {
        if (!CanMergeIntoPlateRack(carried, rack)) return;
        int count = GetPlateRackCount(rack);
        if (carried.identifier == PlateId)
        {
            if (carried.parentInventory == null || !carried.parentInventory.Expel(carried)) return;
            carried.Destroy();
            SetPlateRackCount(rack, count + 1);
            PlayRackSound(merge: true);
            return;
        }
        if (carried.identifier == PlateRackId)
        {
            int fromCount = GetPlateRackCount(carried);
            int move = Math.Min(fromCount, PlateRackMax - count);
            if (move <= 0) return;
            SetPlateRackCount(carried, fromCount - move);
            SetPlateRackCount(rack, count + move);
            PlayRackSound(merge: true);
        }
    }

    private static void DispensePlateFromRack(GameItem rack, GameInventory? preferred)
    {
        int count = GetPlateRackCount(rack);
        if (count <= 0 || !GeneralHelper.IsItemEffectivelyOwned(rack)) return;
        var plate = ModHelper.SpawnItem(PlateId);
        if (plate == null) return;
        ModHelper.SetItemOwnerShip(plate, true);
        var shop = EmporiumEntry.Instance;
        bool placed = (preferred != null && !ReferenceEquals(preferred, shop?.frontInvinvElement) && MoveItem(plate, preferred))
            || (shop?.invElement != null && MoveItem(plate, shop.invElement))
            || (shop?.backInvinvElement != null && MoveItem(plate, shop.backInvinvElement));
        if (!placed)
        {
            if (plate.parentInventory == null) plate.Destroy();
            EmporiumAudioPlayer.Instance?.audioNegativeTwoBeep?.Play();
            return;
        }
        SetPlateRackCount(rack, count - 1);
        PlayRackSound(merge: false);
    }

    internal static bool IsPlateSource(GameItem item) => item.identifier is PlateId or PlateRackId;

    private static bool CanPlateFromRack(GameItem rack, GameItem target)
    {
        if (rack == null || rack.identifier != PlateRackId || rack.unitCount != 1 || target == null ||
            !IsWok(target) || rack.parentInventory == null || rack.parentInventory.IsRemoveLocked() ||
            ItemPinHelper.IsPinned(rack) || !rack.MayRemove() || rack.MaxNumRemove() < 1) return false;
        target=Basket(target)??target;
        if (GetPlateRackCount(rack) <= 0 || KitchenDropTargets.LockedPan(target)) return false;
        if (!GeneralHelper.IsItemEffectivelyOwned(rack) || !GeneralHelper.IsItemEffectivelyOwned(target)) return false;
        if (!woks.TryGetValue(target, out var binding) || binding.Unreadable || binding.Pan.IsCovered) return false;
        return binding.Servings.Count > 0 || binding.Pan.CanFinish;
    }

    private static void TryPlateFromRack(GameItem rack, GameItem wok) =>
        TryFinish(wok, false, rack, out _);

    private static void PlayRackSound(bool merge)
    {
        var audio = EmporiumAudioPlayer.Instance;
        if (audio == null) return;
        if (merge && audio.ratchet != null) audio.ratchet.Play();
        else if (audio.audioLampClick != null) audio.audioLampClick.Play();
    }
}
