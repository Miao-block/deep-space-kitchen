#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string MincerId = "cooking_mincer";
    internal const string TrashModuleId = "cooking_trash_module";
    private const int MincerPrice = 115, TrashModulePrice = 85;
    private const int MincerPower = 10;

    private static GameItem MakeMincer()
    {
        var item = MakeTool(MincerId, "绞馅机",
            "装好电池。把食材或成品菜绞成肉馅、菜馅或果泥（成品菜退回空盘）。装入垃圾搅拌模组后，可粉碎杂物与工业废料。").SetValue(MincerPrice);
        item.SetStack(1);
        var mincer = new MincerMachine(item);
        item.SetContentWindow(CookingUi.CreateMincerWindow(item, mincer));
        return item;
    }

    private static GameItem MakeTrashModule()
    {
        var item = MakeTool(TrashModuleId, "垃圾搅拌模组",
            "通用机器模组。装入绞馅机后，允许粉碎金属、线缆、塑料等非食物杂物（产物仍带异物或工业标签）。").SetValue(TrashModulePrice);
        item.SetStack(1);
        item.SetGameItemType(TypeHelper.MODULE);
        ModuleHelper.InitModuleItem(item, "MODULE_TYPE_UNIVERSAL");
        return item;
    }

    internal sealed class MincerMachine
    {
        private readonly GameItem item;
        internal readonly GameSlotInventory[] Inputs;
        internal readonly GameGridInventory OutputGrid;
        internal readonly MachineDrive Drive;
        internal GameSlotInventory Battery => Drive.Battery;
        internal GameGridInventory Modules => Drive.Modules;
        internal int Power => Drive.Power;
        internal string? PowerError => Drive.Problem();
        internal bool HasTrashModule => Modules.childItems.Any(m => m != null && m.identifier == TrashModuleId);
        internal int InputCount => Inputs.Count(s => s.childItem != null && s.childItem.identifier != PlateId);
        internal bool FitsOutput => MachineDrive.FitsOutputs(OutputGrid,InputCount);
        internal string Message = "";
        private bool busy;
        private GameItem? ejecting;

        internal bool Powered => GeneralHelper.IsItemEffectivelyOwned(item) && IsCounter(item);
        internal bool Locked => busy || ItemMouseDragHandler.current?.IsDraggingItem == true;
        internal string? Error => !Powered ? "把机器放在工作台或柜台上" : null;

        internal MincerMachine(GameItem owner)
        {
            item = owner;
            Inputs = Enumerable.Range(0, 6).Select(CreateInputSlot).ToArray();
            OutputGrid = new GameGridInventory(6, 8) { identifier = ModEntry.Id + ".mincer_output" };
            OutputGrid.mayInventoryAddItemFunc = (i, _) => ReferenceEquals(i, ejecting);
            OutputGrid.maxSlotAmountItemFunc = (_, _, _) => 1;
            Drive = new MachineDrive(item, 6, MincerPower);
        }

        private GameSlotInventory CreateInputSlot(int index)
        {
            var slot = new GameSlotInventory(2, 2, false, false) { identifier = ModEntry.Id + ".mincer_in_" + index };
            bool Fits(GameItem incoming)
            {
                if (ReferenceEquals(slot.childItem, incoming)) return true;
                if (slot.childItem != null || ReferenceEquals(item, incoming)) return false;
                if (ReferenceEquals(incoming, ejecting)) return true;
                if (busy || !Powered) return false;
                return CanMince(incoming);
            }
            slot.mayInventoryAddItemFunc = (i, _) => Fits(i);
            slot.maxSlotAddItemFunc = (i, _, _) => Fits(i) ? 1 : 0;
            slot.maxSlotAmountItemFunc = (_, _, _) => 1;
            return slot;
        }

        internal bool CanMince(GameItem i)
        {
            if (i == null || i.identifier is PlateId or DoughPieceKey || i.IsTag(PulpTag)) return false;
            if (IsFinishedFood(i)) return ReadProcessableMeal(i) != null;
            if (i.contentWindow != null || IsPantryPack(i) || IsWok(i) ||
                i.identifier is JuicerId or MixerId or MincerId or GrillId or SkewerId or BrushId or TemperId or PackagerId or StoveId) return false;
            if (IsDrinkBottle(i) || i.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))
                return HasTrashModule && !IsDrinkBottle(i) && WaterHelper.GetCurrentCapacityUL(i) == 0 && i.contentWindow == null;
            if (IsSeasoning(i)) return false;
            if (IsFood(i)) return FreshForKitchen(i);
            return HasTrashModule && i.GetItemSize() <= 16 && LooseTrace(i) != null;
        }

        private static bool Accessible(GameItem i, GameSlotInventory slot) =>
            i.unitCount == 1 && ReferenceEquals(i.parentInventory, slot) && !slot.IsRemoveLocked() &&
            !ItemPinHelper.IsPinned(i) && GeneralHelper.IsItemEffectivelyOwned(i) && i.MayRemove() && i.MaxNumRemove() >= 1;



        private DrinkInput? BuildOutput(GameItem i)
        {
            bool isFinished = IsFinishedFood(i);
            bool isFood = isFinished || (IsFood(i) && !i.IsTag(WaterHelper.LIQUID_CONTAINER_TAG));
            DrinkInput source;
            if (isFood)
            {
                if (BeverageMachine.Portion(i, "food") is not { Amount: > 0 } part) return null;
                source = part;
                source.Yield = 0;
            }
            else
            {
                if (!HasTrashModule) return null;
                source = new DrinkInput
                {
                    Id = PulpId,
                    Name = i.name,
                    Kind = "residue",
                    Amount = 1m,
                    Cost = BaseCost(i),
                    Calories = 0,
                    Tags = new() { ["异物"] = 1m },
                    Tastes = new() { [LooseTrace(i) ?? "异味"] = 1m },
                    Material = new MaterialState()
                };
                if (i.identifier is "wire" or "printer_plastic" or "scrap_metal" or "nuts_metal" or "metal_ingot" or "common_ore" or "rare_ore")
                    source.Tags["工业"] = 1m;
                source.Material.SourceAmounts[i.name] = 1m;
                source.Material.SolidTags = new(source.Tags);
            }

            bool junk = !isFood;
            source.Id = PulpId;
            source.FinishMincing(PulpAppearance.MinceName(source,junk),junk,Drive.Quality);
            return source;
        }

        internal void Act(string action)
        {
            if (Locked || Error != null || action != "start") return;
            busy = true;
            try
            {
                Message = Process();
            }
            catch (Exception e)
            {
                Message = "操作中断，请核对槽位";
                Debug.LogWarning("[Kitchen mincer] " + e.Message);
            }
            finally { busy = false; }
        }

        private string Process()
        {
            if (PowerError is { } error) return error;
            var targets = Inputs
                .Where(s => s.childItem != null && s.childItem.identifier != PlateId)
                .Select(s => (Slot: s, Item: s.childItem!))
                .ToList();
            if (targets.Count == 0) return "请先放入待绞食材";
            if (!FitsOutput) return "出料区空间不足，原料保留";

            var outputs = new List<DrinkInput>();
            foreach (var (slot, target) in targets)
            {
                if (!Accessible(target, slot) || !CanMince(target))
                    return HasTrashModule ? "检查原料与锁定状态" : "杂物需安装垃圾搅拌模组";
                var output = BuildOutput(target);
                if (output == null) return "原料无法绞制";
                outputs.Add(output);
            }

            var spawned = new List<GameItem>();
            var taken = new List<(GameSlotInventory Slot, GameItem Item)>();
            bool done = false;
            try
            {
                foreach (var output in outputs)
                {
                    var pulp = MakeDrinkResidue(output);
                    if (pulp == null) return "无法生成馅料";
                    spawned.Add(pulp);
                    ejecting = pulp;
                    if (!MoveItem(pulp, OutputGrid)) return "出料区已满，原料保留";
                    ejecting = null;
                }
                foreach (var pair in targets)
                {
                    if (!pair.Slot.Expel(pair.Item)) return "原料已变，停止加工";
                    taken.Add(pair);
                    if (pair.Item.identifier == PlatedFoodId)
                    {
                        var empty = ModHelper.SpawnItem(PlateId);
                        if (empty == null) return "无法退盘";
                        spawned.Add(empty);
                        ModHelper.SetItemOwnerShip(empty, true);
                        ejecting = empty;
                        if (!MoveItem(empty, pair.Slot)) return "无法退盘";
                        ejecting = null;
                    }
                }
                if (!Drive.Draw()) return "电量不足，原料已退回";
                done = true;
            }
            finally
            {
                ejecting = null;
                if (!done)
                {
                    foreach (var s in spawned) { s.parentInventory?.Expel(s); s.Destroy(); }
                    foreach (var pair in taken)
                        if (!pair.Slot.UncheckedAccept(pair.Item))
                            throw new InvalidOperationException("Cannot restore mincer ingredient");
                }
            }
            foreach (var pair in taken) pair.Item.Destroy();
            Drive.Completed();
            return $"已绞出 {outputs.Count} 份，请在出料区取走";
        }
    }
}
#endif
