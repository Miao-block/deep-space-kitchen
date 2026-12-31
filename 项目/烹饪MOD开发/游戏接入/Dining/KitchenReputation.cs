#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string ReputationKey = PrefixKey + "chef.reputation.v1";
    private const string OpeningDayKey = ReputationKey + ".day";
    private const string OpeningPointsKey = ReputationKey + ".opening";
    private const string DessertQuarterKey = ReputationKey + ".puddingQuarter";
    private const string SolidShareKey = ReputationKey + ".solidShare";
    private const string StandingKey = PrefixKey+"chef.standing.v2";

    private sealed class StandingView
    {
        internal string? Source;
        internal ChefStanding? Value;
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlayerStore,StandingView>
        standingViews=new();

    // The tooltip and appointment predicates are read-only. Never return the
    // cached object to Open or Settle, which are allowed to mutate their copy.
    private static ChefStanding? ViewStanding(PlayerStore store)
    {
        if(!store.ModData().TryGetValue(StandingKey,out var raw))return ReadStanding(store);
        var cache=standingViews.GetValue(store,_=>new StandingView());
        if(cache.Source==raw)return cache.Value;
        cache.Value=ReadStanding(store);
        cache.Source=raw;
        return cache.Value;
    }

    // Forecasting is read only. Migrate an actual v1 record on the first real
    // opening, retaining earned points, the old morning snapshot and receipts.
    private static ChefStanding? ReadStanding(PlayerStore store)
    {
        var data=store.ModData();
        if (data.TryGetValue(StandingKey,out var saved))
        {
            try
            {
                var value=JsonConvert.DeserializeObject<ChefStanding>(saved);
                return value is {Day:>0,Units:>=-400 and <=4000,OpeningUnits:>=-400 and <=4000,
                    CreditUnits:>=0 and <=287,Receipts:not null} ? value : null;
            }
            catch (JsonException) { return null; }
        }
        var state=new ChefStanding();
        if(!data.TryGetValue(ReputationKey,out var raw))return state;
        if(!int.TryParse(raw,out int old)||old is <0 or >100)return null;
        state.Units=state.OpeningUnits=old*ChefStanding.Scale;
        if (data.TryGetValue(OpeningDayKey,out var d)&&int.TryParse(d,out int day)&&day>0&&
            data.TryGetValue(OpeningPointsKey,out var p)&&int.TryParse(p,out int opening)&&opening is >=0 and <=100)
        {
            state.Open(day);
            state.OpeningUnits=opening*ChefStanding.Scale;
        }
        return state;
    }

    private static void StoreStanding(PlayerStore store,ChefStanding state) =>
        store.ModData()[StandingKey]=JsonConvert.SerializeObject(state);

    internal static void OpenKitchenDay(PlayerStore store,int day)
    {
        if (ReadStanding(store) is not { } state || state.Day>=day)return;
        state.Open(day);
        StoreStanding(store,state);
    }

    internal static int Reputation(PlayerStore store) => ViewStanding(store)?.Points??ChefStanding.Initial;
    internal static decimal ReputationExact(PlayerStore store) =>
        (ViewStanding(store)?.Units??ChefStanding.Initial*ChefStanding.Scale)/(decimal)ChefStanding.Scale;

    // Snapshot before the first sale. Forecasting alone must never write to a save.
    internal static int OpeningReputation(PlayerStore store, int day)
    {
        var state=ViewStanding(store)??new ChefStanding();
        return state.Day==day?state.OpeningPoints:state.Points;
    }

    internal static decimal OpeningExact(PlayerStore store,int day)
    {
        var state=ViewStanding(store)??new ChefStanding();
        return (state.Day==day?state.OpeningUnits:state.Units)/(decimal)ChefStanding.Scale;
    }

    // The native client instance owns the visit. Reusing a role or selling a
    // second plate is never a reason to award another review to the same table.
    private sealed class ReviewVisit
    {
        internal string? Id;
        internal string? Run;
        internal int Day;
        internal decimal Fraction;
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StoreClient,ReviewVisit> tableReviews=new();

    private static void ReviewDish(PlayerStore store,int score,double fraction,DrinkCredit? batch,long share,bool dessert,decimal? solid)
    {
        int day = Math.Max(1, StoreStation.GetDayCounter());
        var guest=store.currentClientInstance?.GetClientBlueprint();
        if(guest==null||ReadStanding(store) is not { } state||state.Day>day)return;
        var review=tableReviews.GetValue(guest,_=>new ReviewVisit());
        if(review.Day!=day||review.Run!=store.runID)
        {
            review.Day=day;
            review.Run=store.runID;
            review.Id=null;
            review.Fraction=0;
        }
        if(review.Id!=null)return;
        var ledger=store.soldItemsTracker;
        if(ledger==null||ledger.Count==0)return;
        var receipt=ledger[ledger.Count-1];
        if(receipt.clientId!=guest.identifier||receipt.soldPrice<=0)return;
        var data = store.ModData();
        int change=score>=100?1:-1;
        // Accumulate fractions from confirmed bottles in this visit. Floor only
        // once per batch, even if a tiny bottle is sold first.
        if (change > 0 && batch!=null)
        {
            long weighted=batch.ReviewRemainder+share;
            change=(int)(weighted/PromotionDrinkVolume);
            batch.ReviewRemainder=weighted%PromotionDrinkVolume;
        }
        else if(change>0&&dessert)
        {
            // Keep only the unpaid part of a point. Cuts may be recombined
            // across batches, sold out of order, or sold on different days.
            int rest=data.TryGetValue(DessertQuarterKey,out var raw)&&int.TryParse(raw,out int r)&&r is >0 and <4?r:0;
            int quarters=rest+(int)(fraction*4);
            change=quarters/4;
            if(quarters%4==0)data.Remove(DessertQuarterKey);
            else data[DessertQuarterKey]=(quarters%4).ToString();
        }
        else if(change>0&&solid is decimal amount&&amount<1m)
        {
            // One remainder per shop. Round only decimal splitting noise.
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            decimal rest=data.TryGetValue(SolidShareKey,out var text)&&decimal.TryParse(text,
                System.Globalization.NumberStyles.Number,culture,out decimal saved)&&saved is >0 and <1?saved:0;
            decimal total=decimal.Round(rest+amount,20);
            change=(int)total;
            if(total==change)data.Remove(SolidShareKey);
            else data[SolidShareKey]=(total-change).ToString(culture);
        }
        else if(change>0)
        {
            review.Fraction+=Math.Clamp((decimal)fraction,0,1);
            if(review.Fraction<1)return;
        }
        if(change==0)return;
        string key=guest.identifier+"."+receipt.itemUniqueId;
        state.Settle(day,key,change>0);
        StoreStanding(store,state);
        review.Id=key;
    }

    // Whole seats plus one fractional chance, expressed in hundredths of a percent.
    internal static int ExpectedSeats(int reputation) => ChefStanding.ExpectedSeats(reputation);
}
#endif
