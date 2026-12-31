using System.Globalization;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const int SpiceUses = 5;
    private const string SpiceLeftTag = ModEntry.Id + ".spice_left.v1";
    private const string SpicePriceTag = ModEntry.Id + ".spice_price.v1";

    // Deliberately opt in. Native drugs, reactor products and disinfectant
    // retain their one-use rules. Oils use the liquid transfer path.
    private static bool IsSpicePack(string id) => id is SaltId or PotassiumSaltId or
        "cooking_white_sugar" or "cooking_sweet_leaf" or "cooking_flavor_orange" or
        "cooking_flavor_apple" or "cooking_flavor_banana" or
        "cooking_vinegar" or "cooking_pod_syrup" or "cooking_bitter_powder" or
        "cooking_hot_grain_powder" or "cooking_umami_powder" or "cooking_soy" or
        "cooking_sour_spice" or "cooking_sweet_salt" or "cooking_fish_sauce" or "cooking_pepper_mix";

    private static int SpiceLeft(GameItem item) =>
        !IsSpicePack(item.identifier) ? 1 :
        item.IsTag(SpiceLeftTag) ? item.ReadTagInt(SpiceLeftTag) :
        item.IsTag(PartTag) ? 1 : SpiceUses;

    private static decimal SpicePrice(GameItem item) =>
        item.IsTag(SpicePriceTag) && long.TryParse(item.ReadTagString(SpicePriceTag),
            NumberStyles.None, CultureInfo.InvariantCulture, out long price) ? price : BaseCost(item);

    private static decimal SeasoningCost(GameItem item) =>
        IsSpicePack(item.identifier) ? SpicePrice(item) / SpiceUses : BaseCost(item);

    private static GameItem InitSpicePack(GameItem item)
    {
        if (!IsSpicePack(item.identifier)) return item;
        item.SetStack(1);
        item.onLoaded += loaded =>
        {
            if (loaded.IsTag(SpiceLeftTag) && SpiceLeft(loaded) is > 0 and <= SpiceUses)
                RefreshSpiceValue(loaded, SpicePrice(loaded), SpiceLeft(loaded));
        };
        return item;
    }

    private static void RefreshSpiceValue(GameItem item, decimal price, int left)
    {
        // Native appraisal is integer-valued. Cooking uses the original price
        // above so that, e.g., a 9-credit bottle yields five exact 1.8 shares.
        long value = (long)(price * left / SpiceUses);
        item.SetValue(value);
        item.unitBaseValue = value;
    }

    private static void MarkSpice(GameItem item, decimal price, int left)
    {
        item.ModifyTag(SpicePriceTag, t => t.Enable().SetString(price.ToString(CultureInfo.InvariantCulture)), false);
        item.ModifyTag(SpiceLeftTag, t => t.Enable().SetInt(left), false);
        RefreshSpiceValue(item, price, left);
#if COOKING_WALL
        if (item.parentInventory is GameGridInventory stock && jarRefresh.TryGetValue(stock, out var refresh)) refresh();
#endif
    }

    private static bool PlaceSpice(GameItem pack, GameGridInventory storage, int part)
    {
        int left = SpiceLeft(pack);
        if (left is <= 0 or > SpiceUses || pack.unitCount < 1 ||
            pack.contentWindow != null || pack.examineWindow != null || ItemPinHelper.IsPinned(pack) ||
            pack.parentInventory?.IsRemoveLocked() == true) return false;
        if (left == 1 && pack.unitCount == 1)
            return MoveIntoPan(pack, storage, part);

        // Pan saves require one physical child and a unique identity per slot.
        // Charge the source only after the native inventory accepts that child.
        decimal price = SpicePrice(pack);
#pragma warning disable CS0618
        var dose = pack.CloneLinked().SetUnitCount(1);
#pragma warning restore CS0618
        MarkSpice(dose, price, 1);
        if (!MoveIntoPan(dose, storage, part))
        {
            dose.Destroy();
            return false;
        }

        // Older stacks, if present, use the opened unit first.
        if (left == 1)
        {
            pack.SetUnitCount(pack.unitCount - 1);
            left = SpiceUses + 1;
        }
        MarkSpice(pack, price, left - 1);
        return true;
    }
}
