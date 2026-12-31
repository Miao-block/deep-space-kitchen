#if COOKING_DINER
using HarmonyLib;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string WorkerId = ModEntry.Id + ".retired_worker";

#if COOKING_WALL
    private const string GuestPrefix = ModEntry.Id + ".guest.";
    private static readonly Dictionary<string, Meal> Meals = DinnerRoster();

    internal static string? CameraDinerKey(StoreClient client)
    {
        if(!Worker(client)) return null;
        if(AskedForUsual(client)) return "usual_request";
        if(visits.TryGetValue(client,out var visit)&&visit.Lottery?.Ticket.First==true)return "lower";
        return Meals.TryGetValue(client.identifier,out var meal) && meal.Upper ? "upper" : "lower";
    }

    // Native tablet asks for acceptance, refusal and a refresh key repeatedly.
    // Never cache a price, day check, pin or eligibility decision.
    private sealed class DinerSnapshot
    {
        internal string? Raw, Overnight;
        internal FinishedPortion? Portion;
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameItem,DinerSnapshot> dinerSnapshots = new();
    private static FinishedPortion? DishOnCounter(GameItem item)
    {
        if (item.identifier == BowlId) return TryReadSoup(item, out var soup) ? soup.Portion : null;
        bool drink = IsDrinkBottle(item);
        string raw = item.ReadTagString(drink ? DrinkSeal : FinishedTag);
        if (string.IsNullOrEmpty(raw)) { dinerSnapshots.Remove(item); return null; }
        var entry = dinerSnapshots.GetValue(item, _ => new DinerSnapshot());
        string? product = drink ? null : OvernightProduct(item);
        if (entry.Raw != raw || entry.Overnight != product)
        {
            entry.Portion = drink ? ReadDrinkBottle(item) : ReadServing(item);
            entry.Raw = raw;
            entry.Overnight = product;
        }
        return entry.Portion;
    }

    internal static long? SoldDrinkVolume(GameItem? item) =>
        item!=null && IsDrinkBottle(item) && DishOnCounter(item) is {IsDrink:true} cup
            ? cup.WaterMicroliters + cup.OilMicroliters : null;

    internal static string? SoldDrinkLot(GameItem item)=>DishOnCounter(item)?.Contents.Material.ServingLot;

    internal static PuddingCut? SoldDessertCut(GameItem? item)=>
        item?.identifier==PlatedFoodId?DishOnCounter(item)?.DessertCut:null;

    internal static decimal SoldSolidCredit(GameItem? item)=>
        item!=null&&IsFinishedFood(item)&&DishOnCounter(item) is { } dish?dish.SolidAmount:1m;

    // Only a confirmed positive receipt may use the remaining credit. Scope it
    // to this native visit, so a second customer and a new batch start fresh.
    internal static void CreditDrink(StoreClient client,int score,long volume,string? lot)
    {
        if(volume<=0)return;
        if(string.IsNullOrEmpty(lot))
        {
            WallPreview.RecordDrink(PlayerStore.Instance,score,volume);
            return;
        }
        var credited=VisitFor(client).DrinkCredits??=new(StringComparer.Ordinal);
        if(!credited.TryGetValue(lot!,out var batch))
            credited[lot!]=batch=new WallPreview.DrinkCredit();
        WallPreview.RecordDrinkShare(PlayerStore.Instance,score,volume,batch);
    }
#elif COOKING_PLAYTEST
    private static WeakReference<GameItem>? rejectedSample;
    private static float nextSampleTime;
    internal static void DinerSample()
    {
        var shop = EmporiumEntry.Instance;
        if (shop == null || shop.backInvinvElement == null || shop.invElement == null ||
            UnityEngine.Time.realtimeSinceStartup < nextSampleTime) return;
        if (ModHelper.GetModDataBool(ModEntry.Id, "diner_sample_034", false)) return;
        nextSampleTime = UnityEngine.Time.realtimeSinceStartup + 0.75f;
        bool salty = !ModHelper.GetModDataBool(ModEntry.Id, "diner_salty_034", false);
        string key = salty ? "diner_salty_034" : "diner_sample_034";
        var plates = shop.GetBackInvItems().Where(i => i.identifier == PlatedFoodId).ToArray();
        if (plates.Length > 0)
        {
            if (salty || plates.Length != 1 || rejectedSample==null || !rejectedSample.TryGetTarget(out var rejected) || !ReferenceEquals(plates[0], rejected) ||
                ItemPinHelper.IsPinned(plates[0]) || !MoveItem(plates[0], shop.invElement)) return;
            rejectedSample = null;
        }
        var pan = new Pan(PanKind.Wok);
        var brick = PantryFoods["cooking_meat_brick"];
        var salt = Seasonings[SaltId];
        for (int i = 0; i < (salty ? 1 : 3); i++)
            pan.AddIngredient(brick.Name, CutLevel.Quartered, tags: brick.Tags, tastes: brick.Tastes,
                cost: brick.Value, calories: brick.Calories, maturity: 100);
        for (int i = 0; i < (salty ? 2 : 1); i++)
            pan.AddSeasoning(salt.Name, tastes: salt.Tastes, cost: salt.Value);
        var serving = pan.FinishScored(salty ? "重盐肉砖" : "三份合成肉砖", 1).Single();
        var item = ModHelper.SpawnItem(PlatedFoodId);
        if (item == null) return;
        WriteServing(item, serving, false, StoreStation.GetDayCounter());
        ModHelper.SetItemOwnerShip(item, true);
        if (!MoveItem(item, shop.backInvinvElement))
        {
            item.Destroy();
            return;
        }
        ModHelper.SetModDataBool(ModEntry.Id, key, true);
        if (salty) rejectedSample = new WeakReference<GameItem>(item);
        var preview = LineWorker.Preview(ReadServing(item), false, 0, 0);
        log?.Log($"[COOKING_DINER] sample={preview.Status} value={serving.Value} kcal={serving.Calories}");
    }

#endif

    internal static void LogDinerSale(StoreClient client,GameItem item) =>
        log?.Log($"[COOKING_DINER_SOLD] day={StoreStation.GetDayCounter()} diner={client.identifier} item={item.identifier}");

    internal static void LogServingSale(GameItem item, bool diner) => TraceServingSale(item, diner);
    static partial void TraceServingSale(GameItem item, bool diner);

    internal static void AddDiner(StoreClientManager manager)
    {
#if COOKING_WALL
        if (manager.clientStack.Any(Worker)) return;
        var plan=ForOpening(manager);
        var diners=plan.Diners;
        bool scheduled=true;
#if COOKING_PLAYTEST
        int preview = TakePreview(ref nextDiner, -1);
        if (preview >= 0) { diners = new[] { preview }; scheduled=false; }
#endif
        if(scheduled&&QueuedPlan(PlayerStore.Instance,manager,Math.Max(1,StoreStation.GetDayCounter())).HasValue)return;
        for (int i=0;i<diners.Length;i++)
            if(scheduled)QueueFromPlan(manager,plan,i);
            else QueueDiner(manager,diners[i]);
        if(scheduled&&PlayerStore.HasInstance&&WallPreview.KitchenTier(PlayerStore.Instance)>0)
            QueueReservations(manager,PlayerStore.Instance,diners.Length);
        if(scheduled&&manager.clientStack.Any(Worker)&&arrivals.TryGetValue(manager,out var record))
            record.Queued=true;
#else
        QueueDiner(manager, 0);
#endif
    }

#if COOKING_WALL
    private static void QueueFromPlan(StoreClientManager manager,VisitorDay plan,int seat)=>
        QueueOrder(manager,plan.Diners[seat],seat,Array.IndexOf(plan.Diners,plan.Diners[seat])==seat,plan.StoryAt(seat),
            plan.Diners[seat]==lotterySeat?plan.Lottery:LotteryChapter.None,
            seat==plan.Diners.Length-1?plan.Supper:SupperVisit.None,plan.Plain);
#endif
    private static void QueueDiner(StoreClientManager manager,int slot,int seat=-1,bool first=false)=>
        QueueOrder(manager,slot,seat,first,null,LotteryChapter.None);

    private static void QueueOrder(StoreClientManager manager,int slot,int seat,bool first,StoryOrder? story,LotteryChapter lottery,SupperVisit supper=SupperVisit.None,bool plain=false)
    {
#if COOKING_WALL
        if (slot != 0)
        {
            Meal meal = Meal.All[slot - 1];
            if(!meal.InRotation)return;
            var store = PlayerStore.Instance;
            int day = Math.Max(1,StoreStation.GetDayCounter());
            if(story!=null&&(story.Role!=meal.Id||story.Day!=day||story.Seat!=seat||store==null))story=null;
            if(meal.Father&&story==null||meal.Supper&&supper==SupperVisit.None)return;
            if (meal.Drink?.Charter==true && (store==null ||
                CharterRule.Appointment(store.ModData(),day,CanArrange(store))!=meal.Id ||
                manager.clientStack.Any(c=>c.identifier==GuestPrefix+meal.Id))) return;
            bool offer = meal.Id==CharterRule.Sponsor && store!=null && CanArrange(store) &&
                CharterRule.Available(store.ModData(), day);
            bool upper=meal.Upper&&lottery!=LotteryChapter.First;
            var guest = upper ? StoreClientList.CreateUpperLowerVisitor() : StoreClientList.CreateSpacerClientFood();
            guest.identifier = GuestPrefix + meal.Id;
            ModHelper.SetClientSource(guest, ModEntry.Id);
            guest.displayName = meal.Name;
            guest.clientBuyingTagList.Clear();
            guest.clientBuyingIdList.Clear();
            if (meal.WantsBowl) guest.clientBuyingIdList.Add(BowlId);
            if (!meal.WantsBowl && meal.Drink?.Only!=true && meal.AcceptsContainer(false)) guest.clientBuyingIdList.Add(PlatedFoodId);
            if (!meal.WantsBowl && meal.Drink?.Only!=true && meal.AcceptsContainer(true)) guest.clientBuyingIdList.Add(PackagedFoodId);
            if (meal.Drink!=null)
                guest.clientBuyingIdList.AddRange(new[] { DrinkCupId, DrinkBottleId, "mini_bottle",
                    "small_bottled_water", "bottled_water", "large_bottled_water" });
            guest.mainDialogue = new Dialogue();
            int nativeBudget = guest.GetBudget();
            int tunedBudget = meal.Drink?.Charter==true ? Math.Clamp(nativeBudget*5,3000,5000) : upper
                ? Math.Clamp((int)Math.Round(nativeBudget * 1.65), 520, 1450)
                : meal.AnyEdible
                    ? Math.Clamp((int)Math.Round(nativeBudget * 1.75), 185, 340)
                    : Math.Clamp((int)Math.Round(nativeBudget * 1.95), 260, 480);
            guest.useClientBudget = true;
            if(lottery!=LotteryChapter.Return)guest.OverrideBudget(tunedBudget);
            string order = offer ? $"水果、乳制品各占主料至少四分之一。{CharterRule.SampleScore}分以上的我给果园主捎一杯，他肯为这一口包船过来。分量随你，照我的预算来。" : meal.LineFor(story);
            var visit=VisitFor(guest);
            if(lottery!=LotteryChapter.None)
            {
                if(store==null||!OpenLottery(guest,store,visit,day,seat,lottery))return;
            }
            else if(meal.Retirement)
            {
                if(store==null||!OpenRetirement(guest,visit,store,day,seat))return;
            }
            else if(supper!=SupperVisit.None)
            {
                if(store==null||!OpenSupper(visit,store,day,seat,supper))return;
            }
            else if(store!=null&&meal.Bulk)
            {
                if(plain&&meal.Id==BulkOrder.Charity)BeginPlain(guest,visit,store,day,seat);
                else BeginBulk(guest,meal,visit,store,day,seat);
                if(meal.Id==BulkOrder.Charity)visit.BanquetRun=store.runID;
            }
            else if(store!=null&&story!=null)BeginStory(visit,store,story);
            else if(store!=null)
            {
                visit.Queued=true;
                BeginDinerVisit(guest,meal,store,day,seat,first);
            }
            if(story==null&&!meal.Bulk&&visit.Lottery==null&&visit.Supper==null&&!meal.Retirement)BeginCourses(guest,meal,visit);
            if(store!=null)BeginTable(guest,meal,visit,store);
            if (!meal.Retirement&&guest.clientBuyingIdList.Contains(DrinkBottleId) && !guest.clientBuyingIdList.Contains(EarthColaId))
                guest.clientBuyingIdList.Add(EarthColaId);
            string? request=story?.Greeting??ReturnRequest(visit);
            if(visit.Courses is { } courses)
            {
                request=courses.Ask;
                order=courses.Suggestion+"。吃多少算多少，按铃就结。";
            }
            if (visit.Menu is { } menu)
            {
                request=MenuGreeting(menu);
                order=menu.Request;
            }
            if(visit.Table is { } dinner)
            {
                request=dinner.Guest.Request;
                order=SpokenOrder(dinner);
            }
            guest.mainDialogue.SetText(meal.Name,request ?? meal.Greeting).NextDialogue().SetText(meal.Name,order);
            // Keep the factory's dialogue objects and native end actions.
            guest.acceptDealDialogue?.SetText(meal.Name,meal.Tasting?meal.SampleReply:story?.Request??meal.Done);
            guest.repeatDialogue=new Dialogue().SetText(meal.Name,visit.Table!=null?order:
                story?.Request??visit.Menu?.Request ?? request ?? (offer || meal.Multiple ? order : meal.Greeting));
            if(visit.Lottery is { } account)LotteryDialogue(guest,account.Ticket);
            if(visit.Supper is { } table)SupperDialogue(guest,visit,table);
            if(meal.Retirement)RetirementDialogue(guest);
            if(visit.Plain!=null)PlainDialogue(guest,visit);
            string? lastReaction=null;
            guest.onItemAddedToWeighted += item =>
            {
                if(visit.Plain!=null)
                {
                    PlainReaction(guest,visit,item,ref lastReaction);
                    return;
                }
                if (guest.isBusinessComplete || !ReferenceEquals(AtCounter(),guest) || !IsDinerProduct(item) ||
                    ItemPinHelper.IsPinned(item) || DishOnCounter(item) is not { } dish) return;
                if(visit.Story!=null||meal.Supper||meal.Retirement)return; // Weighing is not a paid story beat.
                bool poor=!meal.Soup && dish.Score<meal.Minimum;
                bool eligible=CanServe(guest,item,out var why);
                bool rejectedMenu=visit.Menu is {Settled:false} && !eligible;
                if (visit.Table==null && !meal.Bulk && !meal.Overnight && !meal.Tasting && !rejectedMenu && !poor && !eligible) return;
                string line=visit.Table is { } orderTable?TableReaction(orderTable,item,eligible,why):
                    visit.Lottery is { } bill?LotteryReaction(bill,eligible,why):
                    meal.Bulk ? BulkPreview(guest,item)??"" :
                    meal.Tasting ? (eligible?meal.SampleResponse(dish):why.Contains("还差")&&!why.EndsWith(" 分")?meal.Substitute+" "+why:why) :
                    meal.Overnight ? (eligible ? meal.Formed : why) :
                    visit.Courses is { } current ? CourseReaction(meal,current,item,dish) :
                    rejectedMenu ? MenuResponse(visit.Menu!.Choice,false) : meal.Soup ? (meal.Id=="iron_smelter" ? "铁味够，汤也清。" : "铁粉正好，没有盐味。") : meal.Reaction(dish,guest.GetBudget());
                if (line=="" || lastReaction==line || DialogUIManager.Instance==null) return;
                var reply=new Dialogue().SetText(guest.displayName,line);
                if (DialogUIManager.Instance.StartDialogue(reply,false)) lastReaction=line;
            };
            if(visit.Lottery!=null)GuestPortraits.TryUseVisit(guest,"lottery",lottery==LotteryChapter.First?"first":"return");
            else if(meal.Id=="banquet_taster")SetKitchenPortrait(guest,"banquet");
            else if (!GuestPortraits.TryUse(guest, meal.Id) && (meal.Regular || meal.WantsBowl || meal.Overnight))
                SetKitchenPortrait(guest, meal.Id);
            try { manager.TryAddClient(guest, true); }
            finally
            {
                if(store!=null && !manager.clientStack.Contains(guest))ReleaseMenuOrder(store,visit,false);
            }
            log?.Log($"[COOKING_DINER] {meal.Id} queued={manager.clientStack.Contains(guest)} budget={guest.GetBudget()}");
            return;
        }
#endif
        var client = StoreClientList.CreateSpacerClientFood();
        client.identifier = WorkerId;
        ModHelper.SetClientSource(client, ModEntry.Id);
        client.displayName = "退休流水线工人";
        client.clientBuyingTagList.Clear();
        client.clientBuyingIdList.Clear();
        client.clientBuyingIdList.Add(PlatedFoodId);
        client.mainDialogue = new Dialogue();
        client.OverrideBudget(Math.Clamp((int)Math.Round(client.GetBudget() * 1.85), 240, 420));
        client.mainDialogue.SetText(client.displayName, LineWorker.Greeting)
            .NextDialogue().SetText(client.displayName, "拿盘子装，咸鲜口，少放辣。我碰不得奶。");
        manager.TryAddClient(client, true);
        log?.Log($"[COOKING_DINER] queued={manager.clientStack.Contains(client)} budget={client.GetBudget()}");
    }

    internal static bool Worker(StoreClient? client) =>
        client != null && client.sourceModId == ModEntry.Id && (client.identifier == WorkerId
#if COOKING_WALL
        || (client.identifier != null && Meals.ContainsKey(client.identifier))
#endif
        );

    internal static bool IsDinerProduct(GameItem item) => IsFinishedFood(item)
#if COOKING_WALL
        || (item.identifier == BowlId ? TryReadSoup(item, out _) : IsDrinkBottle(item))
#endif
        ;

    internal static int? SoldScore(GameItem item) =>
#if COOKING_WALL
        DishOnCounter(item)?.Score;
#else
        ReadServing(item)?.Score;
#endif

#if COOKING_WALL
    internal static void OnDinerArrival(StoreClient guest)
    {
        GreetLottery(guest);
        if(visits.TryGetValue(guest,out var visit)&&!visit.Greeted)
        {
            visit.Greeted=true;
            StoryGreeted(guest,visit);
            GreetSupper(visit);
            if(visit.Bulk?.Role==BulkOrder.Charity)GreetCharity(guest,visit,false);
        }
        if (guest.identifier==GuestPrefix+CharterRule.Visitor && PlayerStore.HasInstance)
            CharterRule.Visit(PlayerStore.Instance.ModData(), Math.Max(1, StoreStation.GetDayCounter()));
    }

    private sealed class CounterVisit
    {
        internal readonly HashSet<int> Paid = new();
        internal Dictionary<string,WallPreview.DrinkCredit>? DrinkCredits;
        internal int Plates, Drinks;
        internal bool Queued;
        internal WeakReference<PlayerStore>? Owner;
        internal int Day, Seat;
        internal string? Person;
        internal RecipeTaste? Previous;
        internal MenuSelection? Menu;
        internal MealCourses? Courses;
        internal DinnerTable? Table;
        internal StoryOrder? Story;
        internal BulkOrder? Bulk;
        internal string? BanquetRun;
        internal PlainTable? Plain;
        internal LotteryAccount? Lottery;
        internal SupperTable? Supper;
        internal RetirementOrder? Retirement;
        internal SpiritSale? Paying;
        internal bool Greeted,Departed;
        internal bool AllPreferred=true;
        internal bool RememberedToday, Recognized;
    }
    // A new customer object starts a fresh order, including a return visit
    // with the same blueprint identifier. No references to sold items.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StoreClient,CounterVisit> visits = new();
    private static CounterVisit VisitFor(StoreClient client) => visits.GetValue(client,_=>new CounterVisit());

    internal static RecipeTaste? SoldRecipe(StoreClient client,GameItem item)
    {
        if (!IsFinishedFood(item) || !Meals.TryGetValue(client.identifier,out var meal) ||
            DishOnCounter(item) is not {IsDrink:false,SolidAmount:>0} dish) return null;
        if(visits.TryGetValue(client,out var visit)&&visit.Story is { } story)return PersonalDish(story,dish);
        if (visit?.Menu is {Settled:false,Recipe:{ } ordered})
            return RecipeTaste.Read(dish,ordered.Main);
        return RecipeTaste.Read(dish,meal.Main,meal.Taste);
    }

    private static bool TryPaidRow(PlayerStore store,StoreClient client,GameItem item,int ledgerStart)
    {
        // Match this transaction, not a previous sale of the same SKU or a
        // drag out of the trade area. The native tracker also logs failed moves.
        var ledger=store.soldItemsTracker;
        var sold=EmporiumEntry.Instance?.soldElement;
        if (ledger==null || ledgerStart<0 || ledgerStart>=ledger.Count ||
            sold==null || !ReferenceEquals(item.parentInventory,sold) || !sold.childItems.Contains(item)) return false;
        for (int i=ledgerStart; i<ledger.Count; i++)
        {
            var row=ledger[i];
            if (row.itemUniqueId==item.uniqueId && row.itemId==item.identifier &&
                row.clientId==client.identifier && row.soldPrice>0) return true;
        }
        return false;
    }

    internal static bool OnDinerTransaction(StoreClient client,GameItem item,int score,int ledgerStart,RecipeTaste? recipe)
    {
        if (!PlayerStore.HasInstance) return false;
        var store=PlayerStore.Instance;
        if (!TryPaidRow(store,client,item,ledgerStart)) return false;
        var visit=VisitFor(client);
        if(visit.Courses!=null&&(visit.Courses.Closed||!CurrentMeal(visit,store)))return false;
        if((visit.Story!=null||visit.Supper!=null)&&(visit.Departed||!CurrentMeal(visit,store)))return false;
        if(visit.Lottery!=null||visit.Retirement!=null||visit.Plain!=null)return false; // confirmed against the native receipt below
        if(visit.Bulk is { } boxes)return BulkPaid(client,visit,boxes,item);
        if (!visit.Paid.Add(item.uniqueId)) return false;
        if (!Worker(client) || !Meals.TryGetValue(client.identifier,out var meal)) return true;
        if(visit.Table?.ReservationCurrent!=null)return true;
        if (recipe!=null) RememberMeal(client,meal,store,visit,recipe,score,item.uniqueId);
        if(visit.Table==null&&(visit.Person!=null||meal.Tasting||meal.Id==CharterRule.Sponsor))
            DiningProof(store,client,visit,item,score,meal.Tasting||meal.Id==CharterRule.Sponsor&&score>=CharterRule.SampleScore);
        if (visit.Courses==null&&visit.Story==null&&meal.Multiple)
        {
            if (IsDrinkBottle(item)) visit.Drinks++; else visit.Plates++;
            int remaining=meal.Plates+meal.Drinks-visit.Plates-visit.Drinks;
            string line=remaining>0
                ? $"再捎{remaining}份。"+(meal.Plates>0 ? "菜和饮料换着拿也行。" : meal.Drink!.Request+"。")
                : "这趟要的齐了。还有合适的，我可以再带些。";
            client.repeatDialogue?.SetText(meal.Name,line);
            client.acceptDealDialogue?.SetText(meal.Name,line);
        }
        if (client.identifier!=GuestPrefix+CharterRule.Sponsor) return true;
        int day=Math.Max(1,StoreStation.GetDayCounter());
        if (CharterRule.Introduce(store.ModData(),day,CanArrange(store),CharterRule.Sponsor,score))
        {
            const string thanks="这杯我给果园主留着。他明天起会来找你，记得把高级厨师证摆出来。";
            client.acceptDealDialogue?.SetText(client.displayName,thanks);
            client.repeatDialogue=new Dialogue().SetText(client.displayName,thanks);
        }
        return true;
    }
#endif

    // The customer keeps their remaining native wallet after a partial sale.
    // Only the base game's settlement or the counter bell ends a visit.
    internal static string DinerSubtitle(StoreClient client)
    {
#if COOKING_WALL
        if(TableFor(client) is { } table)return table.Status;
        if (Meals.TryGetValue(client.identifier, out var meal))
        {
            if (meal.Id==CharterRule.Sponsor && PlayerStore.HasInstance)
            {
                var store=PlayerStore.Instance;
                int day=Math.Max(1,StoreStation.GetDayCounter());
                if (CharterRule.Pending(store.ModData())==day) return "已引荐果园主 · "+meal.Request;
                if (CanArrange(store) && CharterRule.Available(store.ModData(),day))
                    return meal.Request+$" · ≥{CharterRule.SampleScore}分可引荐";
            }
            if (!client.isBusinessComplete && visits.TryGetValue(client,out var personal))
            {
                if(personal.Lottery is { } account)return LotterySubtitle(account,client.GetBudget());
                if(meal.Retirement)return (personal.Drinks==0?RetirementOrder.Request:"已取酒 1/1")+$" · 余 {client.GetBudget()}₵";
                if(meal.Supper)return (personal.Supper?.Chapter==SupperVisit.Ordinary?"熟菜≥50分":LastSupper.Order)+
                    " · "+LastSupper.Wallet(client.GetBudget());
                if(personal.Plain is { } party)return party.Progress(client.GetBudget());
                if(personal.Bulk is { } bulk)return BulkSubtitle(meal,bulk,client.GetBudget());
                if(meal.Tasting&&personal.Paid.Count>0)return meal.Done;
                if(personal.Story is { } story)return StorySubtitle(personal,meal,story,client.GetBudget());
                if (personal.Menu is { Settled:false } menu) return menu.Request;
                if (ReturnRequest(personal) is { } usual) return usual;
                if (personal.Courses is {Closed:false} courses)return courses.Subtitle(client.GetBudget());
            }
            if (meal.Multiple && !client.isBusinessComplete)
            {
                var v=VisitFor(client);
                return meal.Progress(v.Plates,v.Drinks)+$" · 余 {client.GetBudget()} · "+meal.Request;
            }
            return client.isBusinessComplete ? meal.Done : meal.Request;
        }
#endif
        return client.isBusinessComplete ? "这一顿吃饱了。" : LineWorker.Request;
    }

    internal static bool AlreadySold(StoreClient client,GameItem item)
    {
        if(IsSoldMeal(item))return true;
#if COOKING_WALL
        if(visits.TryGetValue(client,out var visit)&&visit.Paid.Contains(item.uniqueId))return true;
#endif
        return false;
    }

    // Keep the short rule result stable for order logic and callbacks. The
    // counter and the item detail can use the same specific correction.
    internal static string VisibleRefusal(StoreClient client,GameItem item,string reason)
    {
#if COOKING_WALL
        if(Meals.TryGetValue(client.identifier,out var meal) && !meal.Bulk &&
            (reason is "肉还没熟透" or "火候还差点" or "实在吃不下" or "实在吃不下（<50分）" ||
             reason==meal.Main+"不足") && IsFinishedFood(item) && DishOnCounter(item) is { } dish)
            return meal.RefusalHint(dish,reason);
#endif
        return reason;
    }

#if COOKING_WALL
    internal static string? SampleLine(StoreClient client,GameItem item) =>
        Meals.TryGetValue(client.identifier,out var meal)&&meal.Tasting&&DishOnCounter(item) is { } dish
            ?meal.SampleResponse(dish):null;
#endif

    internal static bool CanServe(StoreClient client, GameItem item, out string reason)
    {
        reason = "不感兴趣";
#if COOKING_WALL
        if(client==null || item==null)return false;
        if(CupFruit(item) is { } fruit)
        {
            Meals.TryGetValue(client.identifier,out var request);
            string check=CupFruitRefusal(fruit,request);
            if(check.Length!=0){reason=check;return false;}
        }
        if(PlainGuest(client))
        {
            reason=PlainRefusal(client,item,out _);
            return reason=="";
        }
        if(Retiring(client)&&item?.identifier=="wine_bottle")reason=RetirementOrder.BrokenSeal;
#endif
        if (EmporiumEntry.Instance == null || client.isBusinessComplete || !ReferenceEquals(client, AtCounter()) || item == null || ItemPinHelper.IsPinned(item) ||
            !IsDinerProduct(item) || item.unitCount != 1) return false;
        if(AlreadySold(client,item)){reason="已结账";return false;}
#if COOKING_WALL
        if (Meals.TryGetValue(client.identifier, out var meal))
        {
            if (client.useClientBudget && client.GetBudget()<=0) { reason="预算已用完"; return false; }
            visits.TryGetValue(client,out var visit);
            if(visit?.Table is { } table)reason=TableItemReason(table,item);
            else if(visit?.Lottery!=null)reason=LotteryItem(client,visit,item,out _);
            else if(LotteryTag(client))reason=LotteryConflict;
            else if(meal.Retirement)reason=RetirementRefusal(client,visit,item,out _);
            else if(meal.Supper)reason=SupperRefusal(client,meal,visit,item);
            else if(meal.Bulk)reason=BulkRefusal(client,meal,visit,item);
            else if(visit?.Story is { } story)reason=StoryRefusal(visit,story,item,out _);
            else if(meal.Tasting)
            {
                if(IsSoldMeal(item))reason="已结账";
                else if(visit?.Paid.Count>0)reason="已试过这道菜";
                else if(!IsFinishedFood(item))reason="请装盘或打包";
                else reason=meal.Refusal(DishOnCounter(item),item.identifier==PackagedFoodId,true);
                if(reason==""&&client.useClientBudget&&item.GetNegociatedValue()>client.GetBudget())reason="预算不够";
            }
            else if (meal.Overnight)
            {
                if (IsSoldMeal(item))
                    reason = "已结账";
                else if (meal.WantsBowl)
                {
                    bool bowl = TryReadSoup(item,out var held);
                    reason = meal.OvernightRefusal(bowl, bowl && held.IsJelly, bowl ? held.VolumeUl : 0);
                }
                else
                {
                    bool plate = item.identifier == PlatedFoodId;
                    reason = meal.OvernightRefusal(plate, plate && OvernightProduct(item) == ColdRecipe.Pudding &&
                        ReadProcessableMeal(item) is { } dish && ColdRecipe.Recipe(dish) == ColdRecipe.Pudding);
                }
            }
            else if(visit?.Courses is { } courses)
                reason=!PlayerStore.HasInstance||!CurrentMeal(visit,PlayerStore.Instance)?"本次点餐已结束":
                    CourseRefusal(meal,courses,item,DishOnCounter(item),out _);
            else if (item.identifier == BowlId && TryReadSoup(item,out var soup))
                reason = meal.SoupRefusal(soup.VolumeUl,soup.OreWaterUl,soup.DustUnits,soup.AddedSaltUnits,soup.Risky);
            else reason = meal.Refusal(DishOnCounter(item), item.identifier == PackagedFoodId,
                item.ReadTagInt(MadeDayTag) == StoreStation.GetDayCounter(),
                    item.IsTag(MadeDayTag)?StoreStation.GetDayCounter()-item.ReadTagInt(MadeDayTag):0);
            return reason.Length == 0;
        }
#endif
        // Eligibility only. The tablet calculates its own offer and handles multi-dish totals within budget.
        var preview = LineWorker.Preview(ReadServing(item), item.identifier == PackagedFoodId, 0, 0);
        reason = preview.Status switch
        {
            Decision.Danger => "有毒或过敏",
            Decision.Foreign => "混入异物",
            Decision.WrongMain => "肉砖不足",
            Decision.WrongTaste => "口味不合",
            Decision.WrongContainer => "请装盘",
            Decision.Missing => "没有料理",
            _ => reason
        };
        return preview.Status == Decision.FullPrice;
    }
}

#if COOKING_WALL
// A candidate in the morning queue may never enter. Only observe a successful
// native greeting at the window. The camera bubble owns no dialogue or actions.
[HarmonyPatch(typeof(DialogUIManager), nameof(DialogUIManager.StartDialogue), new[] {typeof(Dialogue),typeof(bool)})]
internal static class CustomerCameraGreeting
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StoreClient,object> greeted = new();
    private static void Postfix(Dialogue __0,bool __result)
    {
        if (!__result || __0==null || !PlayerStore.HasInstance) return;
        var guest=CookingGameplay.AtCounter();
        if (guest==null || guest.sourceModId!=ModEntry.Id || !ReferenceEquals(guest.mainDialogue,__0) ||
            greeted.TryGetValue(guest,out _)) return;
        string? key=guest.identifier?.StartsWith(ModEntry.Id+".supplier.",StringComparison.Ordinal)==true ? "merchant"
            : CookingGameplay.CameraDinerKey(guest);
        if (key==null) return;
        greeted.Add(guest,new object());
        CookingGameplay.OnDinerArrival(guest);
        WallPreview.CameraEvent(key);
    }
}
#endif

[HarmonyPatch(typeof(StoreClient), nameof(StoreClient.IsClientBuyingThisItem), new[] {typeof(GameItem),typeof(bool)})]
internal static class DinerInterest
{
    private static void Postfix(StoreClient __instance, GameItem __0, ref bool __result)
    {
        if (CookingGameplay.Worker(__instance))
            __result = CookingGameplay.CanServe(__instance, __0, out _);
    }
}

[HarmonyPatch(typeof(NegociationUIManager), "RefreshClientHeader")]
internal static class DinerHeader
{
    private static void Postfix(StoreClient __0, NegotiationTabletFrame ___frame)
    {
        if (!CookingGameplay.Worker(__0)) return;
        // Match the native two-line layout. The game otherwise centers names without an attraction subtitle.
        WildNetworkUI.SetRect(___frame.clientName.rectTransform, 48, 70, 530, 26);
#if COOKING_WALL
        ___frame.clientSubtitle.text = CookingGameplay.LotteryHeader(__0);
#else
        ___frame.clientSubtitle.text = CookingGameplay.DinerSubtitle(__0);
#endif
        ___frame.clientSubtitle.gameObject.SetActive(true);
    }
}

// Native tablet builds the visible row and its refresh key through this static helper.
[HarmonyPatch(typeof(NegociationUIManager), "GetRefusalLabel")]
internal static class DinerRowReason
{
    private static void Postfix(StoreClient __0, GameItem __1, ref string __result)
    {
        if(__0==null||__1==null)return;
#if COOKING_WALL
        if(CookingGameplay.LotteryRow(__0,__1) is {Length:>0} lottery){__result=lottery;return;}
        if(CookingGameplay.PlainGuest(__0))
        {
            if(!ItemPinHelper.IsPinned(__1))__result=CookingGameplay.PlainPreview(__0,__1);
            return;
        }
        if(CookingGameplay.Retiring(__0)&&CookingGameplay.RetirementPreview(__0,__1) is {Length:>0} issue)
        {__result=issue;return;}
        if(CookingGameplay.IsSupperGuest(__0)&&CookingGameplay.SupperPreview(__0,__1) is {Length:>0} refusal)
        {__result=refusal;return;}
        if(CookingGameplay.BulkPreview(__0,__1) is {Length:>0} skipped)
        {__result=skipped;return;}
#endif
        if (string.IsNullOrEmpty(__result) || !CookingGameplay.Worker(__0) ||
            !ReferenceEquals(__0, CookingGameplay.AtCounter()) || __0.isBusinessComplete ||
            __1 == null || ItemPinHelper.IsPinned(__1) || !CookingGameplay.IsDinerProduct(__1)) return;
        if (!CookingGameplay.CanServe(__0, __1, out var reason))
            __result = CookingGameplay.VisibleRefusal(__0,__1,reason);
    }
}

[HarmonyPatch(typeof(NegociationUIManager), nameof(NegociationUIManager.GetNotBuyingReason))]
internal static class DinerReason
{
    private static void Postfix(GameItem __0, ref string __result)
    {
        var client = CookingGameplay.AtCounter();
        if (client != null && CookingGameplay.Worker(client) && __0 != null && !ItemPinHelper.IsPinned(__0) &&
            !CookingGameplay.CanServe(client, __0, out var reason))
            __result = CookingGameplay.VisibleRefusal(client,__0,reason);
    }
}

[HarmonyPatch(typeof(PlayerStore), nameof(PlayerStore.SellItem), new[] {typeof(GameItem)})]
internal static class DinerSale
{
    // Persist only across this native SellItem call. Once a bowl has landed
    // in the sold tray its liquid can no longer be read as a sale candidate.
    private struct Offer
    {
        internal StoreClient? Client;
        internal int? Score;
        internal int LedgerStart;
#if COOKING_WALL
        internal RecipeTaste? Recipe;
        internal long? SoupVolumeUl;
        internal long? DrinkVolumeUl;
        internal string? DrinkLot;
        internal PuddingCut? DessertCut;
        internal decimal SolidCredit;
        internal string? Sample;
        internal (Course Options,FinishedPortion? Food) Sale;
        internal string? Fish;
        internal bool? Story;
        internal FishCakeMatch? Supper;
        internal CookingGameplay.LotteryDeal? Lottery;
        internal CookingGameplay.SpiritSale? Spirit;
        internal CookingGameplay.PlainSale? Banquet;
#endif
    }
    private static bool Prefix(GameItem __0,out Offer __state)
    {
        var client=CookingGameplay.AtCounter();
        __state=default;
#if COOKING_WALL
        // A direct native sale must never bypass the table's single account.
        if(CookingGameplay.TableFor(client)!=null||CookingGameplay.HeldForDinner(__0))return false;
        if(!CookingGameplay.PermitLottery(client,__0,out __state.Lottery))return false;
        if(client!=null && (__state.DrinkVolumeUl=CookingGameplay.SoldDrinkVolume(__0)).HasValue)
            __state.DrinkLot=CookingGameplay.SoldDrinkLot(__0);
        if(client!=null)
        {
            __state.DessertCut=CookingGameplay.SoldDessertCut(__0);
            __state.SolidCredit=CookingGameplay.SoldSolidCredit(__0);
        }
        if(client!=null&&CookingGameplay.PlainGuest(client))
        {
            __state.Banquet=CookingGameplay.QuotePlain(client,__0);
            if(__state.Banquet==null)return false;
            __state.Client=client;
            __state.Score=CookingGameplay.SoldScore(__0);
            __state.LedgerStart=PlayerStore.Instance.soldItemsTracker.Count;
            return true;
        }
        if(client!=null&&CookingGameplay.Retiring(client))
        {
            __state.Spirit=CookingGameplay.QuoteSpirit(client,__0);
            if(__state.Spirit==null)return false;
            __state.Client=client;
            __state.Score=CookingGameplay.SoldScore(__0);
            __state.LedgerStart=PlayerStore.Instance.soldItemsTracker.Count;
            return true;
        }
        if(client!=null&&CookingGameplay.IsSupperGuest(client)&&(__0==null||!CookingGameplay.CanServe(client,__0,out _)))return false;
        if(__state.Lottery is { } deal)
        {
            __state.Client=deal.Guest;
            __state.Score=CookingGameplay.SoldScore(__0);
            __state.LedgerStart=deal.Store.soldItemsTracker.Count;
            return true;
        }
#endif
        if(client==null||__0==null||!CookingGameplay.IsDinerProduct(__0))return true;
        if(CookingGameplay.Worker(client))
        {
            if(CookingGameplay.AlreadySold(client,__0))return false;
            if(!CookingGameplay.CanServe(client,__0,out _))return true;
#if COOKING_WALL
            __state.Recipe=CookingGameplay.SoldRecipe(client,__0);
            __state.Sale=CookingGameplay.CourseSale(client,__0);
            __state.Fish=CookingGameplay.FishCakeLine(client,__0);
            __state.Sample=CookingGameplay.SampleLine(client,__0);
            __state.Story=CookingGameplay.StoryChoice(client,__0);
            __state.Supper=CookingGameplay.SupperChoice(client,__0);
#endif
        }
#if COOKING_WALL
        else if(EmporiumEntry.Instance==null||!EmporiumEntry.Instance.GetBackInvItems().Contains(__0))return true;
#else
        else return true;
#endif
        __state.Client=client;
#if COOKING_WALL
        if (__0.identifier == CookingGameplay.BowlId && CookingGameplay.TryReadSoup(__0,out var soup))
        {
            // Once the bowl is in the sold tray it cannot be sampled again.
            __state.Score = soup.Portion.Score;
            if (!soup.IsJelly) __state.SoupVolumeUl = soup.VolumeUl;
        }
        else __state.Score=__state.Sale.Food?.Score??CookingGameplay.SoldScore(__0);
#else
        __state.Score=CookingGameplay.SoldScore(__0);
#endif
        __state.LedgerStart=PlayerStore.Instance.soldItemsTracker?.Count??-1;
        return true;
    }
#if COOKING_WALL
    private static Exception? Finalizer(Offer __state,Exception? __exception)
    {
        CookingGameplay.ClearPlain(__state.Banquet);
        CookingGameplay.ClearSpirit(__state.Spirit);
        return CookingGameplay.ReleaseLottery(__state.Lottery,__exception);
    }
#endif

    private static void Postfix(Offer __state,GameItem __0)
    {
        if (__state.Client==null || EmporiumEntry.Instance==null || EmporiumEntry.Instance.GetBackInvItems().Contains(__0)) return;
        bool diner = CookingGameplay.Worker(__state.Client);
#if COOKING_WALL
        bool alreadyMatched=CookingGameplay.PaidForUsual(__state.Client);
        if(__state.Banquet is { } banquet)
        {
            if(!CookingGameplay.SoldPlain(banquet,__0,__state.LedgerStart))return;
        }
        else if(__state.Spirit is { } spirit)
        {
            if(!CookingGameplay.SoldSpirit(spirit,__0,__state.LedgerStart))return;
        }
        else if(__state.Lottery is { } wager)
        {
            if(!CookingGameplay.ConfirmLottery(__state.Client,__0,wager,__state.LedgerStart))return;
        }
        else if (!__state.Score.HasValue || !CookingGameplay.OnDinerTransaction(__state.Client,__0,__state.Score.Value,__state.LedgerStart,__state.Recipe)) return;
        if(__state.Story is bool preferred)CookingGameplay.StoryPaid(__state.Client,preferred);
        if(__state.Supper is { } match)CookingGameplay.SupperPaid(__state.Client,match);
        CookingGameplay.CoursePaid(__state.Client,__state.Sale);
        if(__state.Fish is { } line)CookingGameplay.FishCakePaid(__state.Client,line);
        if(__state.Sample is { } reply)
        {
            __state.Client.acceptDealDialogue?.SetText(__state.Client.displayName,reply);
            __state.Client.repeatDialogue?.SetText(__state.Client.displayName,reply);
        }
#endif
        if (diner) CookingGameplay.LogDinerSale(__state.Client, __0);
        CookingGameplay.LogServingSale(__0, diner);
#if COOKING_WALL
        if (__state.Score is int score)
        {
            if (__state.SoupVolumeUl is long volume)
                WallPreview.RecordSoup(PlayerStore.Instance, score, volume);
            else if (__state.DrinkVolumeUl is long drink)
                CookingGameplay.CreditDrink(__state.Client,score,drink,__state.DrinkLot);
            else if (__state.DessertCut is {} cut)
                WallPreview.RecordDessert(PlayerStore.Instance,score,cut);
            else WallPreview.RecordSolid(PlayerStore.Instance,score,__state.SolidCredit);
        }
        WallPreview.CameraEvent(!alreadyMatched && CookingGameplay.PaidForUsual(__state.Client)?"usual_paid":"sold");
#endif
    }
}
#endif
