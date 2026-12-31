#if COOKING_SMOKE && COOKING_PLAYTEST
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Session-only references. No look-up by identifier, no rebinding to loaded or stacked items.
    private static readonly Dictionary<int, GameItem> smokeItems = new();
    private static EmporiumEntry? smokeShop;
    private static GameInventory? smokeCounter;
    private static GameInventory? smokeBag;
    private static int smokeStep = 1;
    private static int smokeFrame = -1;
    private static int smokeMeat = -1;
    private static GameSlotInventory? smokeBoardSlot;
    private static GameItem? smokePackage;
    private static bool smokeBusy;
    private static bool smokeStopped;

    private static bool SmokeSession(EmporiumEntry shop) =>
        ReferenceEquals(shop, smokeShop) && ReferenceEquals(shop.backInvinvElement, smokeCounter) &&
        ReferenceEquals(shop.invElement, smokeBag);

    private static void TrackSmokeItem(EmporiumEntry shop, int index, GameItem item)
    {
        if (!SmokeSession(shop))
        {
            smokeItems.Clear();
            smokeShop = shop;
            smokeCounter = shop.backInvinvElement;
            smokeBag = shop.invElement;
            smokeStep = 1;
            smokeMeat = -1;
            smokeBoardSlot = null;
            smokePackage = null;
            smokeStopped = false;
        }
        if (index is not (0 or 1 or 3 or 4 or 5 or 11 or 12 or 13 or 14 or 15 or 17))
            return;
        if (item.parentInventory != null && item.unitCount == 1)
            smokeItems[index] = item;
        log?.Log($"[COOKING_SMOKE_KIT] index={index} id={item.identifier} count={item.unitCount} tracked={smokeItems.ContainsKey(index)}");
    }

    private static bool SmokeClearCell(GameItem item) => item.parentInventory != null &&
        !item.parentInventory.childItems.Any(other => !ReferenceEquals(item, other) &&
            item.modifiedShape.Intersects(other.modifiedShape, (a, b) => a != 0 && b != 0));

    private static bool SmokeLoose(GameItem item) => item.parentInventory != null &&
        (ReferenceEquals(item.parentInventory, smokeCounter) || ReferenceEquals(item.parentInventory, smokeBag)) &&
        item.parentInventory.childItems.Any(x => ReferenceEquals(x, item));

    private static GameItem? SmokeGet(int index, string id)
    {
        if (!smokeItems.TryGetValue(index, out var item) || item.identifier != id || item.unitCount != 1 ||
            item.parentInventory == null || !GeneralHelper.IsItemEffectivelyOwned(item))
            return null;
        return item;
    }

    private static void SmokeLog(string result, string detail) =>
        log?.Log($"[COOKING_SMOKE] step={smokeStep} result={result} {detail}");

    internal static void SmokeStep()
    {
        if (smokeBusy || smokeFrame == Time.frameCount)
            return;
        smokeFrame = Time.frameCount;
        smokeBusy = true;
        try
        {
            var shop = EmporiumEntry.Instance;
            if (shop == null || !SmokeSession(shop))
            {
                SmokeLog("BLOCK", "No current F8 references. Use F8 twice in a new test session.");
                return;
            }
            if (smokeStopped || smokeStep > 18)
            {
                SmokeLog("BLOCK", smokeStopped ? "Stopped after inconsistent state." : "Sequence complete.");
                return;
            }
            if (ChemicalHelper.IsNightSimulationRunning || HeldItem() != null)
            {
                SmokeLog("BLOCK", "Night simulation or held item.");
                return;
            }
            if (smokeStep is 17 or 18)
            {
                // Only the package made by step 16, never an existing item or a customer transaction.
                var product = smokePackage;
                var display = shop.showcaseElement;
                bool returning = smokeStep == 18;
                var destination = returning ? shop.backInvinvElement : display;
                string marker = returning ? "[COOKING_COUNTER]" : "[COOKING_DISPLAY]";
                if (product == null || product.identifier != PackagedFoodId || product.unitCount != 1 ||
                    display == null || destination == null || !GeneralHelper.IsItemEffectivelyOwned(product) ||
                    product.IsGameItemType(TypeHelper.NOT_FOR_RESALE) ||
                    (returning ? !ReferenceEquals(product.parentInventory, display) ||
                        display.childItems.Count != 1 || !ReferenceEquals(display.childItems.Single(), product)
                        : !SmokeLoose(product) || display.childItems.Count != 0))
                {
                    log?.Log($"{marker} BLOCK package or showcase changed");
                    return;
                }
                bool moved = MoveItem(product, destination);
                bool ok = moved && ReferenceEquals(product.parentInventory, destination) &&
                    destination.childItems.Count(i => ReferenceEquals(i, product)) == 1 &&
                    display.childItems.Count == (returning ? 0 : 1) &&
                    SmokeClearCell(product) && GeneralHelper.IsItemEffectivelyOwned(product);
                log?.Log($"{marker} {(ok ? "PASS" : "FAIL")} moved={moved} id={product.identifier} value={product.unitValue}");
                smokeStopped = !ok;
                if (ok) smokeStep++;
                return;
            }
            RunSmokeStep(shop);
        }
        catch (Exception error)
        {
            smokeStopped = true;
            SmokeLog("ERROR", $"{error.GetType().Name} {error.Message}");
        }
        finally { smokeBusy = false; }
    }

    private static void RunSmokeStep(EmporiumEntry shop)
    {
        bool package = smokeStep >= 9;
        int phase = package ? smokeStep - 8 : smokeStep;
        string outputId = package ? PackagedFoodId : PlatedFoodId;
        var stove = SmokeGet(1, StoveId);
        var wok = SmokeGet(package ? 3 : 0, WokId);
        if (stove == null || wok == null || !SmokeLoose(stove) || !stoves.TryGetValue(stove, out var stoveSlot) ||
            !woks.TryGetValue(wok, out var binding) || binding.Unreadable || binding.Servings.Count != 0)
        {
            SmokeLog("BLOCK", "F8 stove or wok missing, unreadable or serving.");
            return;
        }
        var pan = binding.Pan;
        bool mounted = ReferenceEquals(FindMountedWok(stove), wok) &&
            ReferenceEquals(FindInstalledStove(wok), stove);
        // Switching off the tracked stove remains available even if a peripheral is missing.
        if (phase == 6 && mounted)
        {
            bool stopped = SetHeat(wok, HeatLevel.Off);
            if (!stopped || pan.Heat != HeatLevel.Off || stove.ReadTagInt(HeatTag) != 0)
            {
                SmokeLog("FAIL", "Could not stop stove. Check the mounted stove manually.");
                return;
            }
            var single = pan.Ingredients.FirstOrDefault();
            SmokeLog("PASS", $"off tick={secondSequence} bodyC={pan.BodyTemperatureCelsius:F2} meatC={single?.Thermal.TemperatureCelsius:F2} maturity={single?.Thermal.Maturity:F2}");
            smokeStep++;
            return;
        }
        if (phase == 8 && !package)
        {
            if (!mounted || pan.CanFinish || binding.Storage.childItems.Count != 0 ||
                pan.Heat != HeatLevel.Off || stove.ReadTagInt(HeatTag) != 0 ||
                SmokeGet(3, WokId) is not { } spare || !SmokeLoose(spare) ||
                SmokeGet(15, PackagerId) is not { } machine || !SmokeLoose(machine))
            {
                SmokeLog("BLOCK", "Need empty first wok on cold stove, loose second wok and packager.");
                return;
            }
            bool removed = MoveItem(wok, shop.backInvinvElement);
            if (removed && SmokeLoose(wok) && SmokeClearCell(wok) &&
                stoveSlot.childItem == null && FindInstalledStove(wok) == null)
            {
                SmokeLog("PASS", "action=unmount first wok");
                smokeItems.Remove(smokeMeat);
                smokeStep++;
            }
            else
            {
                smokeStopped = removed || !ReferenceEquals(FindMountedWok(stove), wok);
                SmokeLog("FAIL", $"action=unmount stopped={smokeStopped}");
            }
            return;
        }
        var board = SmokeGet(12, BoardId);
        var knife = SmokeGet(11, KnifeId);
        var receiver = package ? SmokeGet(15, PackagerId) : SmokeGet(13, PlateId) ?? SmokeGet(14, PlateId);
        if (board == null || knife == null || receiver == null || !SmokeLoose(board) || !SmokeLoose(knife) || !SmokeLoose(receiver))
        {
            SmokeLog("BLOCK", "Need loose F8 board, knife and receiver. Press F8 for next batch.");
            return;
        }

        GameSlotInventory? machineSlot = null;
        if (package && (!packagers.TryGetValue(receiver, out machineSlot) ||
            !ReferenceEquals(machineSlot.GetParentItem(), receiver) ||
            (phase == 8 ? !IsCounter(receiver) || !ReferenceEquals(machineSlot.childItem, wok) ||
                !ReferenceEquals(wok.parentInventory, machineSlot) || stoveSlot.childItem != null :
                machineSlot.childItem != null)))
        {
            SmokeLog("BLOCK", "Unexpected packager slot or stove state.");
            return;
        }

        GameItem? Meat(int n) => SmokeGet(n, n == 17 ? "cooking_meat_brick" : "small_raw_meat");
        if (phase == 1)
        {
            smokeMeat = -1;
            foreach (int index in new[] { 4, 5, 17 })
                if (Meat(index) is { } food && SmokeLoose(food) && ReadCut(food) == CutLevel.Whole &&
                    CanBoardIngredient(food)) { smokeMeat = index; break; }
        }
        var meat = Meat(smokeMeat);
        if (meat == null)
        {
            SmokeLog("BLOCK", "No single tracked meat. F8 batch three includes a meat brick. Never split a mixed stack.");
            return;
        }

        var slot = phase == 1 ? board.TryFindOneValidInventorySlot(meat)?.inventory as GameSlotInventory :
            smokeBoardSlot;
        if (slot == null || slot.identifier != ModEntry.Id + ".board_slot" || !ReferenceEquals(slot.GetParentItem(), board))
        {
            SmokeLog("BLOCK", "Native board slot unavailable or occupied.");
            return;
        }

        bool inPan = phase >= 4;
        bool onBoard = phase is 2 or 3;
        bool correctMeat = inPan ? binding.Storage.childItems.Count == 1 &&
            ReferenceEquals(binding.Storage.childItems[0], meat) && ReferenceEquals(meat.parentInventory, binding.Storage) &&
            pan.Ingredients.Count == 1 && pan.Ingredients[0].Cut == CutLevel.Quartered :
            pan.Ingredients.Count == 0 && (onBoard ? ReferenceEquals(slot.childItem, meat) &&
                ReferenceEquals(meat.parentInventory, slot) : SmokeLoose(meat));
        if (!correctMeat || (!onBoard && slot.childItem != null) ||
            ReadCut(meat) != (phase <= 2 ? CutLevel.Whole : CutLevel.Quartered) ||
            pan.Seasonings.Count != 0 || pan.LiquidMicroliters != 0 || pan.HasBroth ||
            (!inPan && (pan.CanFinish || pan.Tastes.Count != 0)) || !NativePartsMatch(binding,binding.ExpectedParts) ||
            binding.PortionChoice != 0 || pan.IsCovered ||
            (phase <= 4 ? !SmokeLoose(wok) || stoveSlot.childItem != null : phase != 8 && !mounted) ||
            pan.Heat != HeatLevel.Off || stove.ReadTagInt(HeatTag) != 0)
        {
            SmokeLog("BLOCK", $"Unexpected test state. meat={meat.identifier} slot={meat.parentInventory?.identifier} cut={ReadCut(meat)} solids={pan.Ingredients.Count} mounted={mounted}");
            return;
        }

        var parent = meat.parentInventory;
        var receiverParent = receiver.parentInventory;
        var wokParent = wok.parentInventory;
        var cut = ReadCut(meat);
        var count = binding.Storage.childItems.Count;
        var priorHeat = pan.Heat;
        int priorStoveHeat = stove.ReadTagInt(HeatTag);
        int priorOutputCount = shop.backInvinvElement.childItems.Concat(shop.invElement.childItems)
            .Count(item => item.identifier == outputId);
        string detail = $"meat={meat.identifier} index={smokeMeat}";
        bool acted, verified;
        switch (phase)
        {
            case 1:
                acted = MoveItem(meat, slot);
                verified = ReferenceEquals(slot.childItem,meat) && ReferenceEquals(meat.parentInventory,slot);
                if (acted && verified) smokeBoardSlot = slot;
                detail += " action=board";
                break;
            case 2:
                acted = TryCutIngredient(board, slot);
                verified = ReadCut(meat) == CutLevel.Quartered && ReferenceEquals(slot.childItem,meat);
                detail += $" action=cut level={ReadCut(meat)}";
                break;
            case 3:
                acted = TryDrop(wok,meat);
                verified = slot.childItem == null && ReferenceEquals(meat.parentInventory,binding.Storage) &&
                    binding.Pan.Ingredients.Count == 1 && binding.Pan.Ingredients[0].Cut == CutLevel.Quartered &&
                    NativePartsMatch(binding,binding.ExpectedParts);
                detail += $" action=drop solids={binding.Pan.SolidAmount} cost={binding.Pan.Ingredients.FirstOrDefault()?.Cost}";
                break;
            case 4:
                if (!IsCounter(stove))
                {
                    bool moved = MoveItem(stove, shop.backInvinvElement);
                    SmokeLog(moved && IsCounter(stove) ? "PREP" : "FAIL", "Stove from F8 bag to back counter. Repeat step 4.");
                    return;
                }
                acted = MoveItem(wok,stoveSlot);
                verified = ReferenceEquals(FindInstalledStove(wok),stove) && ReferenceEquals(FindMountedWok(stove),wok);
                detail += " action=mount";
                break;
            case 5:
                acted = SetHeat(wok,HeatLevel.Low);
                verified = pan.Heat == HeatLevel.Low && stove.ReadTagInt(HeatTag) == (int)HeatLevel.Low;
                detail += $" action=low tick={secondSequence} bodyC={pan.BodyTemperatureCelsius:F2} meatC={pan.Ingredients[0].Thermal.TemperatureCelsius:F2}";
                break;
            case 7 when package:
                if (!IsCounter(receiver))
                {
                    bool placed = MoveItem(receiver, shop.backInvinvElement);
                    SmokeLog(placed && IsCounter(receiver) ? "PREP" : "FAIL", "Place packager on counter. Repeat step 15.");
                    return;
                }
                acted = MoveItem(wok, machineSlot);
                verified = stoveSlot.childItem == null && ReferenceEquals(machineSlot!.childItem, wok) &&
                    ReferenceEquals(wok.parentInventory, machineSlot) && NativePartsMatch(binding, binding.ExpectedParts);
                detail += " action=mount-packager";
                break;
            case 7:
            case 8:
                var before = shop.backInvinvElement.childItems.Concat(shop.invElement.childItems).ToArray();
                var ingredient = pan.Ingredients.Single();
                acted = TryFinish(wok,package,receiver,out string message);
                var additions = shop.backInvinvElement.childItems.Concat(shop.invElement.childItems)
                    .Where(item => item.identifier == outputId && !before.Any(old => ReferenceEquals(item,old))).ToArray();
                var serving = additions.Length == 1 ? ReadServing(additions[0]) : null;
                verified = !binding.Pan.CanFinish && binding.Storage.childItems.Count == 0 &&
                    binding.Servings.Count == 0 && serving is { SolidAmount: 1, IsEmpty: false } &&
                    serving.Cost == ingredient.Cost && serving.Calories == ingredient.Calories &&
                    serving.Preparation.Count == 1 && serving.Preparation[0].Cut == CutLevel.Quartered &&
                    SmokeClearCell(additions[0]);
                if (package && serving != null)
                {
                    var product = additions[0];
                    bool food = product.IsGameItemType(TypeHelper.FOOD);
                    bool blocked = product.IsGameItemType(TypeHelper.NOT_FOR_RESALE);
                    int kcal = product.ReadTagInt(FoodItemHelper.CALORIE_VALUE_TAG);
                    var law = CookedFoodLaw.EvaluatePrototype(serving);
                    verified &= food && !blocked && law == CookedFoodLegalStatus.Legal &&
                        serving.WasIrradiated && serving.ProcessingHistory.LastOrDefault() == "辐照包装" &&
                        // GameItem.SetValue writes unitValue. Ordinary food can leave unitBaseValue at zero.
                        kcal == serving.Calories && kcal > 0 && product.unitValue == serving.Value &&
                        SmokeLoose(product) && GeneralHelper.IsItemEffectivelyOwned(product) &&
                        ReferenceEquals(machineSlot!.childItem, wok) && SmokeLoose(receiver);
                    detail += $" food={food} noResale={blocked} law={law} irradiated={serving.WasIrradiated} nativeKcal={kcal} nativeValue={product.unitValue}";
                    if (acted && verified) smokePackage = product;
                }
                detail += $" action={(package ? "package" : "plate")} new={additions.Length} value={serving?.Value} cost={serving?.Cost} kcal={serving?.Calories} message={message}";
                break;
            default:
                SmokeLog("BLOCK", "F8 stove must still hold the original wok.");
                return;
        }
        if (acted && verified)
        {
            SmokeLog("PASS",detail);
            smokeStep++;
            return;
        }
        bool unchanged = !acted && ReferenceEquals(parent,meat.parentInventory) && ReferenceEquals(wokParent,wok.parentInventory) &&
            ReferenceEquals(receiverParent,receiver.parentInventory) && receiver.unitCount == 1 && meat.unitCount == 1 &&
            ReadCut(meat) == cut && binding.Storage.childItems.Count == count && ReferenceEquals(pan,binding.Pan) &&
            priorHeat == pan.Heat && priorStoveHeat == stove.ReadTagInt(HeatTag) &&
            priorOutputCount == shop.backInvinvElement.childItems.Concat(shop.invElement.childItems)
                .Count(item => item.identifier == outputId) &&
            NativePartsMatch(binding,binding.ExpectedParts);
        smokeStopped = !unchanged;
        SmokeLog("FAIL",$"{detail} acted={acted} unchanged={unchanged}");
    }
}
#endif
