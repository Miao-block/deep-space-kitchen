#if COOKING_WALL
using ProbablyStolenCooking.Core;
#if COOKING_DINER
using ProbablyStolenCooking.Dining;
#endif

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private readonly struct VisitorDay
    {
        internal readonly int[] Diners;
        internal readonly int Trader;
        private readonly StoryOrder?[]? orders;
        internal readonly LotteryChapter Lottery;
        internal readonly SupperVisit Supper;
        internal readonly bool Plain;
        internal StoryOrder? StoryAt(int seat)=>orders!=null&&seat>=0&&seat<orders.Length?orders[seat]:null;
        internal VisitorDay(int[] diners,int trader,StoryOrder?[]? stories=null,LotteryChapter lottery=LotteryChapter.None,SupperVisit supper=SupperVisit.None,bool plain=false)
        {Diners=diners;Trader=trader;orders=stories;Lottery=lottery;Supper=supper;Plain=plain;}
    }

#if COOKING_DINER
    // Tier 1 diners: accept ANY edible cooked dish (no strict main-tag/taste/container gates)
    private static readonly int[] tier1Seats = SeatsWhere(m => m.AnyEdible);
    // Tier 2 lower diners: specialized main ingredient, taste, container, and dietary orders
    private static readonly int[] flexibleSeats = SeatsWhere(m => m.Flexible);
    private static readonly int[] soupSeats = SeatsWhere(m => m.Soup || (m.Regular && !m.Upper && !m.AnyEdible));
    private static readonly int[] tier2Seats = SeatsWhere(m => m.Regular && !m.Upper && !m.AnyEdible);
    // Tier 3 upper diners: all high-budget upper-district diners
    private static readonly int[] tier3UpperSeats = SeatsWhere(m => m.Upper && !m.Tasting && !m.Bulk && m.Drink?.Charter != true);
    private static readonly int banquetSeat=1+Array.FindIndex(Meal.All,m=>m.Id=="banquet_taster");
    private static readonly int voiceSeat=1+Array.FindIndex(Meal.All,m=>m.Id=="voice_actor");
    private static readonly int[] crewSeats=SeatsWhere(m=>m.Bulk&&!m.Upper);
    private static readonly int[] charitySeats=SeatsWhere(m=>m.Bulk&&m.Upper);

    // Never convert a guaranteed walk-in or an existing special order.
    // The resulting seat is non-flexible before a returning story is drawn.
    private static void TryBulk(uint seed,int day,int[] seats)
    {
        if(!Meal.BulkEnabled||Roll(seed,day,Draw.GroupMeal,7)!=0)return;
        for(int i=seats.Length-1;i>=0;i--)
        {
            if(i==0&&seats.Length>1)return;
            var guest=Meal.All[seats[i]-1];
            if(guest.LocalWish!=null||guest.Drink!=null||guest.Id is "mine" or "shift" or "porter" or "lottery")continue;
            var pool=guest.UpperWalkIn?charitySeats:guest.Flexible?crewSeats:null;
            if(pool==null||pool.Length==0)continue;
            seats[i]=pool[Roll(seed,day,Draw.GroupBuyer,pool.Length)];
            return;
        }
    }
    private static bool TastingsEnabled=>true;

    // Keep the supplier result and floor draw. At most one ordinary seat can
    // turn into a tasting. First walk-ins, specialty tickets and bookings stay.
    private static void TryTasting(uint seed,int day,int manifest,int[] diners,StoryOrder?[]? stories)
    {
        if(!TastingsEnabled||Roll(seed,day,Draw.Tasting,5)!=0)return;
        for(int i=diners.Length-1;i>=0;i--)
        {
            if(i==0&&diners.Length>1||stories?[i]!=null)continue;
            var original=Meal.All[diners[i]-1];
            if(original.LocalWish!=null||original.Drink!=null||original.Id is "mine" or "shift" or "porter" or "lottery")continue;
            if(original.UpperWalkIn)
            {
                if(manifest>=0&&Routes[manifest%Routes.Length].Key=="banquet")continue;
                diners[i]=banquetSeat;
                return;
            }
            if(!original.Flexible)continue;
            diners[i]=voiceSeat;
            return;
        }
    }
    private static bool CanArrange(PlayerStore store) => ArrangeAt(store,Math.Max(1,StoreStation.GetDayCounter()),
        WallPreview.KitchenTier(store),WallPreview.DisplayedChefTier(store),WallPreview.Reputation(store));

    private static bool ArrangeAt(PlayerStore store,int day,int tier,int display,int rep)
    {
        var data=store.ModData();
        // A promise already stored by an older build is honoured once. New
        // references need a paid friendship and a fresh, qualifying sample.
        if(CharterRule.Inherited(data))
            return tier>=3&&display>=3&&store.IsPropertyPaid&&rep>=80;
        if(!CharterRule.Eligible(tier,store.IsPropertyPaid,display,rep)||
            ReadReservations(store) is not { } book||!HasReferral(store,book,day))return false;
        return CharterRule.EffectiveDay(data,day)==0||InvitationValid(store,book,day,day);
    }

    private static string? Appointment(PlayerStore store, int day, int careerTier, int certTier, int reputation, bool preview = false) =>
        CharterRule.Appointment(store.ModData(),day,ArrangeAt(store,day,careerTier,certTier,reputation),preview:preview);

    private static int[] SeatsWhere(Func<Meal, bool> pred) =>
        Enumerable.Range(1, Meal.All.Length).Where(i => Meal.All[i-1].InRotation && pred(Meal.All[i - 1])).ToArray();

#endif

    // Food supplier routes by unlocked kitchen tier:
    // 0 = ration, 1 = import, 2 = salvage, 3 = banquet, 4 = cartel
    private static readonly int[] tier1Supply = { 0, 2 };
    private static readonly int[] tier2Supply = { 0, 2, 1, 4 };
    private static readonly int[] tier3Supply = { 0, 2, 1, 4, 3 };

    private sealed class Arrival
    {
        internal PlayerStore? Store;
        internal int Day;
        internal uint Seed;
        internal int CareerTier, CertTier, Reputation;
        internal bool FoodSign;
        internal string? Appointment;
        internal ColdStock Stock;
        internal VisitorDay Plan;
#if COOKING_DINER
        internal bool Queued;
        internal int UpperChance;
        internal Invitation Invitation;
        internal SupperVisit Supper;
        internal bool Retirement;
#endif
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StoreClientManager, Arrival> arrivals = new();

#if COOKING_DINER
    // A forecast can change until actual diners are queued. Later sales,
    // empty shelves and finished chapters cannot redraw the remaining seats.
    private static VisitorDay? QueuedPlan(PlayerStore? store,StoreClientManager? manager,int day)
    {
        if(store==null||manager==null||!arrivals.TryGetValue(manager,out var record)||!record.Queued||
            !ReferenceEquals(store,record.Store)||record.Day!=day||record.Seed!=VisitSeed(store))return null;
        return record.Plan;
    }
#endif

    private static VisitorDay ForOpening(StoreClientManager manager)
    {
        var store = PlayerStore.Instance;
        if (store == null) return new VisitorDay(Array.Empty<int>(), -1);
        int day = Math.Max(1, StoreStation.GetDayCounter());
        ReviewReservation(store,day);
#if COOKING_DINER
        if(QueuedPlan(store,manager,day) is { } issued)return issued;
#endif
        int careerTier = WallPreview.KitchenTier(store);
        if (careerTier <= 0) return new VisitorDay(Array.Empty<int>(), -1);

        uint seed = VisitSeed(store);
        int certTier = WallPreview.DisplayedChefTier(store);
        bool foodSign = WallPreview.IsFoodSignDisplayed(store);

#if COOKING_DINER
        WallPreview.OpenKitchenDay(store,day);
        MoveWord(store,day,true);
        int reputation = WallPreview.OpeningReputation(store, day);
        string? appointment = Appointment(store, day, careerTier, certTier, reputation);
        var patron=StoryStore(seed,careerTier,certTier);
        var invitation=InviteWinner(patron,seed,day,careerTier,certTier,appointment);
        var supper=SupperInvitation(patron,seed,day);
        bool retirement=RetirementDue(patron,day);
        int upperChance=UpperWindowChance(store,certTier);
#else
        const int reputation = 0;
        const string? appointment = null;
#endif
        var stock = AvailableColdStock(careerTier,certTier);
        var record = arrivals.GetValue(manager, _ => new Arrival());
        if (!ReferenceEquals(store, record.Store) || day != record.Day || seed != record.Seed ||
#if COOKING_DINER
            record.Invitation!=invitation||record.Supper!=supper||record.Retirement!=retirement||record.UpperChance!=upperChance||
            record.Plan.Plain!=PlansPlain(patron,day,careerTier,certTier,record.Plan.Diners)||
#endif
            reputation != record.Reputation || careerTier != record.CareerTier || certTier != record.CertTier || foodSign != record.FoodSign || appointment != record.Appointment || stock != record.Stock)
        {
#if COOKING_DINER
            record.Queued=false;
            record.UpperChance=upperChance;
            record.Invitation=invitation;
            record.Supper=supper;record.Retirement=retirement;
#endif
            record.Plan = PlanWithStock(seed, day, careerTier, certTier, foodSign, reputation, appointment, stock);
            record.Stock = stock;
            record.Appointment = appointment;
            record.Reputation = reputation;
            record.Seed = seed;
            record.Store = store;
            record.Day = day;
            record.CareerTier = careerTier;
            record.CertTier = certTier;
            record.FoodSign = foodSign;
            log?.Log($"[COOKING_VISIT] day={day} career={careerTier} certInWindow={certTier} foodSign={foodSign} reputation={reputation} diners={string.Join(",", record.Plan.Diners)} trader={record.Plan.Trader}");
        }
        return record.Plan;
    }

    // Forecast and the supplier read live events for this day's existing draw.
    // Keep news out of the visitor cache so yesterday's events can't leak in.
    private static EventGood? NewsFor(PlayerStore store,int day,int tier,VisitorDay plan)
    {
        if(plan.Trader<0||tier<=0)return null;
        string seller=Routes[plan.Trader%Routes.Length].Key;
        if(tier<RouteTier(seller)||!NewsGoods.Any(g=>g.Seller==seller))return null;
        if(store.ModData().TryGetValue(SupplyDayKey,out var stamp)&&int.TryParse(stamp,out int sent)&&sent==day)return null;
        try {return ReadEventGoods(store,day,seller);}
        catch(Exception) {return null;}
    }

    private static uint VisitSeed(PlayerStore store)
    {
        unchecked
        {
            if (string.IsNullOrEmpty(store.runID)) return (uint)store.saveSlotId ^ 0xfa20cb75u;
            uint hash = 2166136261u;
            foreach (char ch in store.runID) hash = (hash ^ ch) * 16777619u;
            return hash;
        }
    }

    private enum Draw : uint
    {
        Dine = 1, Supply = 2, Upstairs = 3, Priority = 4,
        LowerGuest = 5, UpperGuest = 6, LocalTrader = 7, UpperTrader = 8, Manifest = 9, MortuaryCargo = 10,
        SecondGuest = 11, ThirdGuest = 12, SecondUpper = 13, ThirdUpper = 14,
        MineReturn = 15, ShiftReturn = 16, Tasting = 17, GroupMeal = 18, GroupBuyer = 19, LotteryInvitation = 20, SupperSeat = 21, SupperNews = 22,
        HomeCooking = 23, HomeGuest = 24,
        FourthGuest = 25, FifthGuest = 26, SixthGuest = 27,
        FourthUpper = 28, FifthUpper = 29, SixthUpper = 30,
        DinnerInvitation=31, DinnerBuyer=32, DinnerSize=33, DinnerBudget=34, PersonalGuest=35,
        ReturnSeat=36, ReturnFriend=37
    }

    private static int Roll(uint seed, int day, Draw stream, int count)
    {
        unchecked
        {
            uint x = seed ^ ((uint)day * 0x9e3779b9u) ^ ((uint)stream * 0x85ebca6bu);
            x = (x ^ (x >> 16)) * 0x7feb352du;
            x = (x ^ (x >> 15)) * 0x846ca68bu;
            x ^= x >> 16;
            return (int)(((ulong)x * (uint)count) >> 32);
        }
    }

    private static bool MortuaryDay(uint seed, int day) =>
        Roll(seed, Math.Max(1, day), Draw.MortuaryCargo, 6) == 0;

    private static bool HasMortuaryShipment() =>
        PlayerStore.HasInstance && WallPreview.KitchenTier(PlayerStore.Instance) >= 2 &&
        MortuaryDay(VisitSeed(PlayerStore.Instance), StoreStation.GetDayCounter());

    private static int DailyIndex(uint seed, int day, Draw stream, int count)
    {
        if (count <= 1) return 0;
        if (count == 2) return Roll(seed, 0, stream, 2) ^ (day & 1);
        if ((day & 1) == 0) return Roll(seed, day, stream, count);
        int a = Roll(seed, day - 1, stream, count), b = Roll(seed, unchecked(day + 1), stream, count);
        int index = Roll(seed, day, stream, count - (a == b ? 1 : 2));
        if (index >= Math.Min(a, b)) index++;
        if (a != b && index >= Math.Max(a, b)) index++;
        return index;
    }

    // A certificate can be hovered many times before opening. Only run the
    // deterministic supply draws here, never the story or appointment logic.
    private static int SupplierManifest(uint seed,int day,int careerTier,int certTier,bool foodSign)
    {
        if(careerTier<=0)return -1;
        int supplyChance = (foodSign || certTier >= 1) ? 9000 : 6500;
        if(Roll(seed,day,Draw.Supply,10000)>=supplyChance)return -1;
        var routes=careerTier>=3?tier3Supply:careerTier>=2?tier2Supply:tier1Supply;
        int route=routes[DailyIndex(seed,day,Draw.LocalTrader,routes.Length)];
        int batch=Roll(seed,day,Draw.Manifest,Routes[route].Loads.Length);
        return route+Routes.Length*batch;
    }

#if COOKING_DINER
    // Gate on a SINGLE luxury good. Net unit value excludes retail mark-up
    // and the contents of a nested container. Relationships only affect odds.
    private static int UpperWindowChance(PlayerStore? store,int certificate)
    {
        if(store==null||certificate<3||!ReferenceEquals(store,PlayerStore.Instance)||
            EmporiumEntry.Instance?.showcaseElement?.childItems is not { } display)return 0;
        foreach(var item in display)
            if(item!=null&&item.unitCount>0&&item.GetGameItemType()?.Contains(TypeHelper.LUXURY_ITEM)==true&&
                item.GetCurrentValue(false,false,true,false,0)>200)
                return Math.Clamp(StoreClientManager.GetUpperLevelClientChance(),0,30);
        return 0;
    }
#endif

    private static VisitorDay PlanForDay(uint seed, int day, int careerTier, int certTier, bool foodSign, int reputation, string? appointment) =>
        PlanWithStock(seed, day, careerTier, certTier, foodSign, reputation, appointment, AvailableColdStock(careerTier,certTier));

    private static VisitorDay PlanWithStock(uint seed, int day, int careerTier, int certTier, bool foodSign, int reputation, string? appointment, ColdStock stock)
    {
        if (careerTier <= 0) return new VisitorDay(Array.Empty<int>(), -1);
#if COOKING_DINER
        int count = certTier>0 ? ChefStanding.Seats(reputation,Roll(seed,day,Draw.Dine,10000)) : 0;
        var diners = count == 0 ? Array.Empty<int>() : new int[count];
        var specialty = stock == ColdStock.None ? soupSeats : soupSeats.Concat(SeatsWhere(m =>
            (m.Id == "jelly_fisher" && (stock & ColdStock.Fish) != 0) ||
            (m.Id == "pudding_commuter" && (stock & ColdStock.Pudding) != 0))).ToArray();
        var storyStore=StoryStore(seed,careerTier,certTier);
        var active=PlayerStore.HasInstance&&PlayerStore.Instance is { } store&&VisitSeed(store)==seed?store:null;
        int chance=careerTier>=3?UpperWindowChance(active,certTier):0;
        var invitation=InviteWinner(storyStore,seed,day,careerTier,certTier,appointment);
        if(storyStore!=null&&FatherPending(storyStore,day))
            specialty=specialty.Append(1+Array.FindIndex(Meal.All,m=>m.Father)).ToArray();
        for (int i = 0; i < count; i++)
        {
            var floor = i switch { 0=>Draw.Upstairs,1=>Draw.SecondUpper,2=>Draw.ThirdUpper,
                3=>Draw.FourthUpper,4=>Draw.FifthUpper,_=>Draw.SixthUpper };
            // One chance per day, never more than one spontaneous upstairs
            // seat. A scheduled or story visitor follows its own conditions.
            int upstairsRoll=Roll(seed,day,floor,10000);
            bool upper=tier3UpperSeats.Length>0&&i==(count<2?0:1)&&
                upstairsRoll<chance*100&&Meal.Upstairs(certTier,count,i,upstairsRoll);
            // Once business supports two meals, reserve one walk-in for ordinary cooking.
            // Preserve the appointment and all remaining specialty draws.
            bool walkIn=certTier>=2 && count>=2 && i==0 && flexibleSeats.Length>0;
            var pool = walkIn ? flexibleSeats : upper ? tier3UpperSeats : certTier >= 2 && careerTier >= 2 ? specialty : certTier >= 2 ? tier2Seats : tier1Seats;
            // Keep the original first visitor and deterministic supplier draws.
            var stream = i switch { 0=>upper ? Draw.UpperGuest : Draw.LowerGuest,1=>Draw.SecondGuest,2=>Draw.ThirdGuest,
                3=>Draw.FourthGuest,4=>Draw.FifthGuest,_=>Draw.SixthGuest };
            int start = DailyIndex(seed, day, stream, pool.Length);
            int regular=ReturnDiner(active,seed,day,reputation,i,pool,start);
            start=regular>=0?regular:PreferMenuVisitor(seed,day,reputation,i,pool,start,diners);
            for (int j = 0; j < pool.Length; j++)
            {
                int slot = pool[(start + j) % pool.Length];
                if (slot==lotterySeat&&invitation.BlockOrdinary||Array.IndexOf(diners, slot, 0, i) >= 0) continue;
                if (i==0&&certTier==1&&Meal.All[slot-1].Drink?.Only==true) continue;
                diners[i] = slot;
                break;
            }
            if (diners[i] == 0) { Array.Resize(ref diners, i); break; }
        }
#else
        var diners = Array.Empty<int>();
#endif
        int manifest=SupplierManifest(seed,day,careerTier,certTier,foodSign);

#if COOKING_DINER
        if(careerTier>=2&&certTier>=2)TryBulk(seed,day,diners);
        var stories=StoryPlans(storyStore,seed,day,diners);
        if(careerTier>=2&&certTier>=2)TryTasting(seed,day,manifest,diners,stories);
        bool plain=PlansPlain(storyStore,day,careerTier,certTier,diners);
        // Guaranteed appointments are additional seats. Ordinary customers and
        // suppliers retain their draw streams, including on days with an invitation.
        if (appointment!=null)
        {
            int seat=1+Array.FindIndex(Meal.All,m=>m.Id==appointment);
            if (seat>0 && !diners.Contains(seat)) diners=diners.Append(seat).ToArray();
        }
        else if(invitation.Chapter!=LotteryChapter.None&&(invitation.Resume<0||invitation.Resume==diners.Length)&&
                (diners.Length!=1||Meal.All[diners[0]-1].Flexible))
            return new VisitorDay(diners.Append(lotterySeat).ToArray(),manifest,stories,invitation.Chapter,plain:plain);
        else if(invitation.Chapter==LotteryChapter.None&&(diners.Length!=1||Meal.All[diners[0]-1].Flexible))
        {
            var supper=SupperInvitation(storyStore,seed,day);
            int seat=supper==SupperVisit.Messenger?messengerSeat:supperSeat;
            if(supper!=SupperVisit.None&&seat>0&&!diners.Contains(seat))
                return new VisitorDay(diners.Append(seat).ToArray(),manifest,stories,supper:supper,plain:plain);
            if(RetirementDue(storyStore,day)&&!diners.Contains(retiringSeat))
                return new VisitorDay(diners.Append(retiringSeat).ToArray(),manifest,stories,plain:plain);
        }
        // A displayed tier II permit still attracts tier I regulars. Substitute
        // only an uncommitted walk-in after all dedicated draws and invitations.
        if(certTier==2 && appointment==null && tier1Seats.Length>0 && Roll(seed,day,Draw.HomeCooking,4)==0)
            for(int i=diners.Length-1;i>=0;i--)
            {
                if(i==0 && diners.Length>1 || stories?[i]!=null)continue;
                var guest=Meal.All[diners[i]-1];
                if(!guest.Flexible || guest.LocalWish!=null || guest.Drink!=null ||
                    guest.Id is "mine" or "shift" or "porter" or "lottery")continue;
                diners[i]=tier1Seats[Roll(seed,day,Draw.HomeGuest,tier1Seats.Length)];
                break;
            }
        return new VisitorDay(diners,manifest,stories,plain:plain);
#else
        return new VisitorDay(diners,manifest);
#endif
    }
}
#endif
