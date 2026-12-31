#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string EarthColaId = "cooking_earth_cola";
    private const string EarthColaName = "Earth™ 可乐";
    private const string FactoryRing = ModEntry.Id + ".cola_ring.v1";
    private const string FactoryOrigin = ModEntry.Id + ".factory_origin.v1";
    private const string ColaHint = "原厂封环完好。整瓶回流后，重新封口也不能当原装货交付。";
    private const long ColaUl = 500000, SugarUl = 49500, CaffeineUl = 500;

    // Keep the formula in the liquid ledger. The country of origin and the
    // breakaway ring belong only to this object, never to the drink batch.
    private static GameItem MakeEarthCola()
    {
        var batch = new DrinkBatch { Capacity = ColaUl };
        if (!batch.Receive(new Dictionary<string,long>
        {
            ["water"] = ColaUl - SugarUl - CaffeineUl, ["sugar"] = SugarUl, ["caffeine"] = CaffeineUl
        },20)) throw new InvalidOperationException("Earth cola recipe unavailable");
        var serving = batch.Fill(ColaUl,EarthColaName)!.CaptureState();
        serving.Value = 236;
        var item = MakeTool(EarthColaId,EarthColaName,ColaHint).SetStack(1);
        item.ModifyTag(FactoryOrigin,t => t.Enable().SetString(EarthColaId),false);
        item.EnableTag(FactoryRing,false);
        WriteDrinkSeal(item,new DrinkSealState
        {
            Day = StoreStation.GetDayCounter(), EmptyName = "饮料瓶", EmptyValue = BottlePrice,
            EmptyDescription = "", Serving = serving
        });
        item.onLoaded += loaded =>
        {
            if (ReadSeal(loaded) is { } seal && ReadDrinkBottle(loaded) is { } drink)
                SyncDrinkProduct(loaded,seal,drink);
            else loaded.shortDescription = "封装记录不全，无法验作原装可乐。";
        };
        return item;
    }

    internal static bool TryVerifyEarthCola(GameItem? item, out string why)
    {
        if (item == null || item.identifier != EarthColaId || item.unitCount != 1 ||
            item is GameItemElement view && view.IsDestroyed() ||
            item.parentInventory != null && ReferenceEquals(item.parentInventory,EmporiumEntry.Instance?.soldElement))
            why = "需要一瓶 Earth™ 原装可乐。";
        else if (!item.IsTag(FactoryOrigin) || item.ReadTagString(FactoryOrigin) != EarthColaId ||
            EarthIngredients.Variety(item.identifier) != EarthColaName)
            why = "瓶上的地球产地标记不符。";
        else if (!item.IsTag(FactoryRing) || item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) || !IsDrinkBottle(item))
            why = "原厂封环已断，重新封口也不算。";
        else if (ReadDrinkBottle(item) is not { IsDrink:true, IsConsumed:false, IsEmpty:false } drink)
            why = "原瓶的封装记录不全。";
        else if (drink.WaterMicroliters + drink.OilMicroliters != ColaUl || WaterHelper.GetLiquidParts(item).Any(n => n != 0))
            why = "需要原装满瓶 500 mL，不能补液。";
        else if (drink.OilMicroliters != 0 || drink.SolidAmount != 0 || drink.LooseItems.Count != 0 ||
            drink.NativeSolutes.Count != 2 || drink.NativeSolutes.GetValueOrDefault("sugar") != SugarUl ||
            drink.NativeSolutes.GetValueOrDefault("caffeine") != CaffeineUl ||
            drink.Contents.Material.ForeignTrace || drink.Effects.Count != 0)
            why = "瓶内成分不符合原厂配方。";
        else
        {
            why = "";
            return true;
        }
        return false;
    }

    private static void RefreshEarthCola(GameItem item)
    {
        bool original = TryVerifyEarthCola(item,out _);
        var sprite = ModLoader.Mods?.Find(m => m.Manifest.ID == ModEntry.Id)?.Sprites;
        string key = original && sprite?.TryGetValue(EarthColaId,out var icon) == true &&
            icon != null && icon.rect.width == 16 && icon.rect.height == 32 ? EarthColaId :
            DrinkBottleId + "_v141";
        BottleSprite(item,key);
    }

    internal sealed partial class BeverageMachine
    {
        // The original seal stays untouched until the normal empty bottle is
        // actually in the same port and the staged batch has been committed.
        private string OpenEarthCola(GameSlotInventory slot, GameItem original, DrinkBatch next)
        {
            if (!TryVerifyEarthCola(original,out string why)) return why;
            if (!Accessible(original,slot) || slot.IsInsertLocked()) return "进液口已锁，原瓶保留。";
            if (ReadDrinkBottle(original) is not { } drink || !next.AddServing(drink))
                return "请留出 500 mL 容量，整瓶回流。";
            var empty = ModHelper.SpawnItem(DrinkBottleId);
            if (empty == null) return "无法退还空瓶，原瓶保留。";
            bool committed = false;
            try
            {
                ModHelper.SetItemOwnerShip(empty,true);
                ejecting = empty;
                if (empty.identifier != DrinkBottleId || !CanUseDrinkPort(empty,false) ||
                    WaterHelper.GetFreeCapacity(empty) != ColaUl || slot.mayInventoryAddItemFunc?.Invoke(empty,slot) == false ||
                    !Accessible(original,slot) || !ReferenceEquals(slot.childItem,original) || !slot.Expel(original))
                    return "进液口无法退瓶，原瓶保留。";
                if (!MoveItem(empty,slot) || !ReferenceEquals(slot.childItem,empty))
                    return "进液口无法退瓶，原瓶保留。";
                Commit(next);
                committed = true;
            }
            finally
            {
                ejecting = null;
                if (!committed)
                {
                    empty.parentInventory?.Expel(empty);
                    empty.Destroy();
                    if (original.parentInventory == null && !slot.UncheckedAccept(original))
                        throw new InvalidOperationException("Cannot restore unopened cola");
                }
            }
            original.DisableTag(FactoryRing,false);
            original.DisableTag(DrinkSeal,false);
            original.Destroy();
            return "整瓶回流 500 mL，进液口已退还普通空瓶。";
        }
    }
}
#endif
