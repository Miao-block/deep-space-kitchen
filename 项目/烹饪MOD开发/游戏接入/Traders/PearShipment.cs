#if COOKING_WALL
using System.Runtime.CompilerServices;
using HarmonyLib;
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Only these two consignments carry a date. The sign distinguishes ripe
    // from chilled fruit without changing the food id or its recipe value.
    internal static class PearShipment
    {
        internal const string Fruit = "cooking_sour_pear";
        private const string Arrival = ModEntry.Id + ".pear.arrival.v1";
        private const string Night = ModEntry.Id + ".pear.cold.v1";
        private const int Fresh = 0, Ripe = 1, Juice = 2;
        private static readonly ConditionalWeakTable<GameItem,WeakReference<StoreClient>> offers = new();

        internal static int Stamp(string id, string route, int batch, int day) =>
            id != Fruit ? 0 : (route,batch) switch
            {
                ("import",0) => day,
                ("banquet",1) => -day,
                _ => 0
            };

        internal static void Mark(GameItem item, StoreClient seller, int stamp)
        {
            if (stamp == 0 || item.identifier != Fruit || item.unitCount != 1 || item.IsTag(Arrival)) return;
            item.ModifyTag(Arrival, tag => tag.Enable().SetInt(stamp), false);
            if (stamp < 0) offers.Add(item,new WeakReference<StoreClient>(seller));
            Restore(item);
        }

        // A credit earned at the evening check starts the following day.
        // Looking at a pear or reopening the shop cannot move its arrival date.
        internal static int Stage(GameItem item, int day)
        {
            if (item.identifier != Fruit || !item.IsTag(Arrival)) return -1;
            int stamp = item.ReadTagInt(Arrival);
            if (stamp == 0 || stamp == int.MinValue || item.unitCount != 1) return Juice;
            int arrived = Math.Abs(stamp);
            int start = stamp < 0 ? Ripe : Fresh;
            if (day < 0) return start;
            if (day < arrived) return Juice;
            int age = day - arrived;
            if (item.IsTag(Night))
            {
                int chilled = item.ReadTagInt(Night);
                if (chilled >= arrived && chilled < day && chilled - arrived < Juice - start) age--;
            }
            return Math.Min(Juice, start + age);
        }

        internal static bool AllowsCut(GameItem item) => item.identifier != Fruit ||
            Stage(item,WallPreview.PearDay) != Juice;

        internal static void Leave(GameItem item, int day)
        {
            if (item.identifier != Fruit || item.IsTag(Night) || Stage(item,day) is not (Fresh or Ripe) ||
                ReadCut(item) != CutLevel.Whole) return;
            item.ModifyTag(Night, tag => tag.Enable().SetInt(day), false);
        }

        internal static string? Hint(GameItem item)
        {
            if (item.identifier != Fruit) return null;
            int day = WallPreview.PearDay;
            string? line = Stage(item,day) switch
            {
                Fresh => "冷运 · 今明两晚可鲜切",
                Ripe => "熟透 · 今晚可鲜切",
                Juice => "建议压汁 · 已不能鲜切",
                _ => null
            };
            return line != null && item.IsTag(Night) && item.ReadTagInt(Night) < day
                ? line + " · 已冷藏延后一次" : line;
        }

        // The game's quote UI, wholesale total and debit all read this value.
        // Never persist an offer on a saved item, or charge it on a resale.
        internal static void Quote(GameItem item, ref long value)
        {
            if (value <= 0 || !offers.TryGetValue(item,out var offer) || !offer.TryGetTarget(out var seller) ||
                seller.isBusinessComplete || !ReferenceEquals(AtCounter(),seller) || !StockOnTable(item)) return;
            value = Math.Max(1L,(long)Math.Round(value * .7m));
        }

        // Both the original and its drag ghost use the native modifier list.
        // Only live, marked fruit needs a refresh at a change of day.
        private static readonly List<WeakReference<GameItemElement>> chilled = new();

        internal static void Restore(GameItem item)
        {
            if (item.identifier != Fruit || !item.IsTag(Arrival)) return;
            // MayStack requires a positive answer from both objects.
            item.mayStackItemFunc = null;
            var previous = item.getItemSpriteModifierForItemFunc;
            if (previous?.Target is Badge) return;
            item.getItemSpriteModifierForItemFunc = new Badge(previous).Read;
            if (item is GameItemElement view && item.ReadTagInt(Arrival) > 0)
                chilled.Add(new WeakReference<GameItemElement>(view));
        }

        private sealed class Badge
        {
            private readonly Func<GameItem,List<ItemSpriteModifier>>? previous;
            internal Badge(Func<GameItem,List<ItemSpriteModifier>>? previous) => this.previous = previous;

            internal List<ItemSpriteModifier> Read(GameItem item)
            {
                var layers = previous?.Invoke(item);
                var result = layers == null ? new List<ItemSpriteModifier>(1) : new List<ItemSpriteModifier>(layers);
                int stage = Stage(item,WallPreview.PearDay);
                if (stage < 0 || CustomUIManager.Instance is not { } ui || ui == null) return result;
                string key = stage == Fresh ? "cooking_pear_cold" : "cooking_pear_ripe";
                var sprite = ui.GetModSprite(ModEntry.Id,key,true);
                if (sprite != null && sprite.rect.width == 7 && sprite.rect.height == 7)
                    result.Add(new ItemSpriteModifier(sprite,Vector2.zero,0,false,0,false,Color.white));
                return result;
            }
        }

        internal static void Refresh()
        {
            int day = WallPreview.PearDay;
            if (day < 0) return;
            for (int i = chilled.Count - 1; i >= 0; i--)
            {
                if (chilled[i].TryGetTarget(out var item) && !item.IsDestroyed())
                {
                    if (Stage(item,day) == Fresh) continue;
                    item.HandleInnateModSprite();
                }
                chilled.RemoveAt(i);
            }
        }
    }
}

[HarmonyPatch(typeof(GameItem),nameof(GameItem.GetNegociatedValue))]
internal static class PearQuote
{
    private static void Postfix(GameItem __instance, ref long __result) =>
        CookingGameplay.PearShipment.Quote(__instance,ref __result);
}

[HarmonyPatch(typeof(StoreEventManager),nameof(StoreEventManager.OnDayStart))]
internal static class PearDayStart
{
    private static void Postfix() => CookingGameplay.PearShipment.Refresh();
}
#endif
