#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const int BowlPrice = 4;

    internal sealed class BowlSoup
    {
        internal long VolumeUl { get; }
        internal decimal OreWaterUl { get; }
        internal decimal AddedSaltUnits { get; }
        internal decimal DustUnits { get; }
        internal bool Risky { get; }
        internal bool CanSet { get; }
        internal bool IsJelly { get; }
        internal string ChillHint { get; } = "";
        internal FinishedPortion Portion { get; }
        internal string Label => $"{Portion.Name} {VolumeUl / 1000m:0.###} mL";
        internal string Warning => DustUnits > 0 ? "含金属颗粒，普通食客拒收。" : "";
        internal long Price => checked(Portion.Value + BowlPrice);

        internal BowlSoup(LiquidPortion liquid, bool chilled = false)
        {
            var material = liquid.Contents.Material;
            VolumeUl = liquid.TotalMicroliters;
            OreWaterUl = material.OreWaterUl;
            AddedSaltUnits = material.AddedSaltUnits;
            DustUnits = material.DustUnits;
            // A requested dust dose is identified separately. It never excuses
            // another contaminant, an unsafe residue or a spoiled ingredient.
            Risky = material.ForeignTrace || liquid.Effects.GetValueOrDefault("有毒") > 0 ||
                liquid.Tags.Keys.Any(k => Soup.IsRiskTag(k) ||
                    Pan.IsResidue(k) && (k != "铁锈味" || OreWaterUl <= 0)) ||
                liquid.NativeSolutes.Keys.Any(id => !NativeLiquidProfiles.All.TryGetValue(id, out var p)
                    || p.Category is "危险" or "工业" or "杂物");
            if (!Risky && OreWaterUl == 0 && DustUnits == 0 && Soup.FishMeat(material) > 0 &&
                (material.FishExtract > 0 || material.BoiledFishExtract > 0))
            {
                CanSet = Soup.ThickFishStock(material,VolumeUl);
                IsJelly = chilled && CanSet;
                if (!IsJelly) ChillHint = CanSet ? "鱼汤能冷藏成冻，明早取出。" :
                    material.BoiledFishExtract > 0 ? "鱼汤太稀，回锅收浓后再冷藏。" : "把鱼肉放进汤锅，煮透再盛汤。";
            }
            Portion = Soup.Describe(DustUnits > 0 ? "带颗粒汤" : OreWaterUl > 0 ? "铁味汤" :
                IsJelly ? "隔夜鱼冻" : "清汤", liquid);
        }
    }

    private static bool SoldBowl(GameItem item) =>
        item.parentInventory != null && ReferenceEquals(item.parentInventory, EmporiumEntry.Instance?.soldElement);

    private static bool CanContainSoup(GameItem item) =>
        item != null && item.identifier == BowlId && item.unitCount == 1 &&
        item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && !item.IsTag(WasteSample) &&
        !DoughInBowl(item) && !IsDrinkBottle(item);

    // Cache only the classification, never the item, prepared food or price.
    // The original ledger string is immutable. Compare every native component
    // as equal volumes may have different contents after a refill or rollback.
    private sealed class SoupQuote
    {
        internal string? Ledger;
        internal int[]? Parts;
        internal bool Prepared;

        internal bool Matches(GameItem item, string ledger)
        {
            if (!ReferenceEquals(ledger, Ledger) || Parts == null || Parts.Length != Liquid.Liquids.Count)
                return false;
            for (int i = 0; i < Parts.Length; i++)
                if (Parts[i] != item.ReadTagInt(Liquid.Liquids[i].currentPart)) return false;
            return true;
        }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameItem, SoupQuote> soupQuotes = new();

    // A sale closes delivery but the receipt can still be priced.
    private static bool IsSoupForPricing(GameItem item)
    {
        if (!CanContainSoup(item)) return false;
        var ledger = item.ReadTagString(VesselStateTag);
        if (string.IsNullOrEmpty(ledger)) return false;
        var quote = soupQuotes.GetOrCreateValue(item);
        if (!quote.Matches(item, ledger))
        {
            quote.Prepared = ReadMeasuredSoup(item, out _, out quote.Parts);
            quote.Ledger = ledger;
        }
        return quote.Prepared;
    }

    internal static bool TryReadSoup(GameItem item, out BowlSoup sample)
    {
        sample = null!;
        return CanContainSoup(item) && !SoldBowl(item) && ReadMeasuredSoup(item, out sample, out _);
    }

    // Read a single measured snapshot. Invalid or stale metadata must never
    // qualify a plain refill of the same size for a second delivery.
    private static bool ReadMeasuredSoup(GameItem item, out BowlSoup sample, out int[]? measured)
    {
        sample = null!;
        measured = null;
        try
        {
            var snapshot = new NativeVesselSnapshot(item);
            measured = snapshot.Parts;
            if (snapshot.Volume <= 0 || snapshot.Volume > UtensilRules.BowlMilliliters * 1000L ||
                snapshot.Parts.Any(n => n < 0) || snapshot.Parts.Sum() != snapshot.Volume) return false;
            var state = ReadVessel(item, snapshot);
            if (state?.NativeParts == null || state.Tags.GetValueOrDefault(StarterBroth.Pending)>0 || state.Processing.Any(h => h is "调制" or "榨汁") ||
                state.Material.DrinkWeights.Any(p => p.Value > 0 &&
                    p.Key is not (DrinkBatch.SolventKey or DrinkBatch.WaterKey or DrinkBatch.WaterCostKey))) return false;
            var parts = snapshot.Parts.Select((n,i) => (n,i)).Where(p => p.n > 0)
                .ToDictionary(p => Liquid.Liquids[p.i].identifier, p => (long)p.n);
            if (!parts.Remove(Liquid.LIQUID_WATER)) return false;
            long oil = parts.GetValueOrDefault(Liquid.LIQUID_FAT);
            parts.Remove(Liquid.LIQUID_FAT);
            long water = snapshot.Volume - oil;
            if (!Soup.IsSoup(water, state.Material, state.Tags) ||
                state.Material.OreWaterUl > water + .000001m || state.Material.FoodWaterUl > water + .000001m)
                return false;
            var liquid = new LiquidPortion(water, oil, snapshot.Temperature, snapshot.Temperature,
                state.Tastes, state.Share(1m)) { NativeSolutes = Pan.ValidateSolutes(parts, water) };
            sample = new BowlSoup(liquid, OvernightProduct(item) == FishJelly);
            return true;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or OverflowException
            or Newtonsoft.Json.JsonException)
        {
            return false;
        }
    }

    private static bool CanAddSoupDust(GameItem powder, GameItem bowl) =>
        powder.identifier == MetalDustId && powder.unitCount > 0 && !powder.IsTag(PartTag) &&
        AvailableForMixing(powder) && AvailableForMixing(bowl) && TryReadSoup(bowl, out _);

    private static bool TryAddSoupDust(GameItem powder, GameItem bowl)
    {
        if (!CanAddSoupDust(powder, bowl)) return false;
        var origin = powder.parentInventory;
        var location = bowl.parentInventory;
        int count = powder.unitCount;
        var before = new NativeVesselSnapshot(bowl);
        var state = ReadVessel(bowl, before);
        if (state == null) return false;
        decimal prior = state.Material.DustUnits;
        string original = bowl.ReadTagString(VesselStateTag);
        bool committed = false;
        try
        {
            state.Cost += BaseCost(powder);
            state.Material.DustUnits += 1m;
            state.Material.SourceAmounts["金属粉尘"] = state.Material.SourceAmounts.GetValueOrDefault("金属粉尘") + 1m;
            state.Sources = state.Sources.Append("金属粉尘").Distinct().ToArray();
            SaveVessel(bowl, state);
            if (!TryReadSoup(bowl, out var after) || after.DustUnits != prior + 1m || after.VolumeUl != before.Volume ||
                !ReferenceEquals(origin, powder.parentInventory) || !ReferenceEquals(location, bowl.parentInventory) ||
                powder.unitCount != count || !AvailableForMixing(powder) || !AvailableForMixing(bowl)) return false;
            if (count == 1)
            {
                if (origin == null || !origin.Expel(powder)) return false;
                committed = true;
                powder.Destroy();
            }
            else
            {
                powder.SetUnitCount(count - 1);
                committed = powder.unitCount == count - 1;
            }
            return committed;
        }
        finally
        {
            if (!committed)
            {
                if (powder.unitCount != count && ReferenceEquals(powder.parentInventory, origin))
                    powder.SetUnitCount(count);
                bowl.ModifyTag(VesselStateTag, t => t.Enable().SetString(original), false);
                before.RestoreOvernight(bowl);
                RefreshBowl(bowl);
            }
        }
    }

    private static void BindSoupBowl(GameItem bowl)
    {
        // Registered once at construction, after the native liquid temperature tick.
        bowl.onOneSecondItemFunc += (item, _, _) =>
        {
            if (item.IsTag(OvernightKindTag) && WallPreview.CurrentKitchen && !SoldBowl(item))
                ThawJelly(item, NativeLiquidTemperature(item));
        };
        var may = bowl.mayItemTargetThisFunc;
        var can = bowl.canItemTargetThisFunc;
        var act = bowl.onItemTargetThisFunc;
        bowl.mayItemTargetThisFunc = (src, dst) => src.identifier == MetalDustId ? CanAddSoupDust(src, dst) : may(src,dst);
        bowl.canItemTargetThisFunc = (src, dst) => src.identifier == MetalDustId ? CanAddSoupDust(src, dst) : can(src,dst);
        bowl.onItemTargetThisFunc = (src, dst) =>
        {
            if (src.identifier == MetalDustId) TryAddSoupDust(src, dst);
            else act(src,dst);
        };
    }
}
#endif
