#if COOKING_DINER && COOKING_WALL
using HarmonyLib;
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string LotteryId=GuestPrefix+"lottery", Winner="lotteryWinnerMinor";
    private const string LotteryKey=StoryPrefix+"lottery", WinnerDay=LotteryKey+".native";
    private const string LotteryConflict="这桌账对不上，先别收钱。";
    private const string MovingNote="橙扣捎话：我在上层区安了家。工作服留着呢，下回还来吃你的饭！";
    private static bool LotteryEnabled=>LotterySettlement.Ready;
    private static readonly int lotterySeat=1+Array.FindIndex(Meal.All,m=>m.Id=="lottery");

    // Only the latest visit is needed. A closed, unfinished ticket may be
    // replaced by a new serial on another day. Its receipts stay in the game.
    private sealed class LotteryBook
    {
        public int FirstDay {get;set;}
        public int MovedDay {get;set;}
        public LotteryTicket? Ticket {get;set;}
    }
    private sealed class LotteryTicket
    {
        public string Run {get;set;}="";
        public string Role {get;set;}="";
        public int Day {get;set;}
        public int Seat {get;set;}
        public int Number {get;set;}
        public LotteryChapter Chapter {get;set;}
        public int Opening {get;set;}
        public int Balance {get;set;}
        public bool Closed {get;set;}
        public bool Complete {get;set;}
        public bool Conflict {get;set;}
        public List<LotteryLine> Items {get;set;}=new();
        internal bool First=>Chapter==LotteryChapter.First;
        internal string Mark=>$"{LotteryKey}.{Run}.{Day}.{Role}.{Seat}.{Number}";
    }
    internal record struct LotteryLine(int Id,string Product,LotteryShare Share,int Base,int Extra,int Paid,bool Counts);
    private sealed class LotteryAccount
    {
        internal LotteryBook Book=new();
        internal LotteryTicket Ticket=>Book.Ticket!;
        internal LotteryBanquet Banquet;
        internal string? Raw;
        internal bool Started;
        internal bool Blocked;
        internal bool Fresh(PlayerStore store)=>Ticket.Run==store.runID&&Raw==store.ModData().GetValueOrDefault(LotteryKey);
        internal void Commit(PlayerStore store)
        {
            if(!Fresh(store)){Blocked=true;return;}
            Raw=JsonConvert.SerializeObject(Book);
            store.ModData()[LotteryKey]=Raw;
        }
    }

    private static string LotteryRun(PlayerStore store)=>store.runID;
    private static LotteryBook? LotteryLog(PlayerStore store)
    {
        if(!store.ModData().TryGetValue(LotteryKey,out var raw))return new LotteryBook();
        try
        {
            var book=JsonConvert.DeserializeObject<LotteryBook>(raw,new JsonSerializerSettings{FloatParseHandling=FloatParseHandling.Decimal});
            if(book?.Ticket is {Day:>0,Seat:>=0,Number:>0,Role:LotteryId,Items:not null} ticket&&
                ticket.Run==LotteryRun(store)&&ticket.Chapter is LotteryChapter.First or LotteryChapter.Return&&
                book.FirstDay>=0&&book.MovedDay>=0&&(book.MovedDay==0||book.FirstDay>0&&book.MovedDay>book.FirstDay)&&
                (ticket.First?book.MovedDay==0||ticket.Closed&&ticket.Complete:book.MovedDay>0&&ticket.Day>book.MovedDay))
                return book;
        }
        catch(JsonException){}
        return null;
    }

    internal static void NativeWinnerVisited(StoreClientManager manager,StoreClient guest)
    {
        if(!LotteryEnabled||guest?.identifier!=Winner||!PlayerStore.HasInstance)return;
        var store=PlayerStore.Instance;
        if(ReferenceEquals(store.storeClientManager,manager))store.ModData()[WinnerDay]=StoreStation.GetDayCounter().ToString();
    }
    private static bool WinnerToday(PlayerStore store,int day)=>
        store.storeClientManager?.clientStack?.Any(c=>c?.identifier==Winner)==true||
        store.currentClientInstance?.GetClientBlueprint()?.identifier==Winner||
        store.ModData().GetValueOrDefault(WinnerDay)==day.ToString()||
        store.futurStoreClientIdQueue!=null&&store.futurStoreClientDayQueue!=null&&
        store.futurStoreClientIdQueue.Zip(store.futurStoreClientDayQueue,(id,date)=>id==Winner&&date<=1).Any(x=>x);

    private static string MoveWord(PlayerStore store,int day,bool opening)
    {
        if(!LotteryEnabled||!store.ModData().ContainsKey(LotteryKey))return "";
        var book=LotteryLog(store);
        if(book==null||book.Ticket is {Conflict:true})return LotteryConflict;
        if(book.FirstDay<=0||book.FirstDay>=day||book.Ticket is not {First:true,Closed:true})return "";
        if(book.MovedDay==0&&opening)
        {
            book.MovedDay=day;
            store.ModData()[LotteryKey]=JsonConvert.SerializeObject(book);
            if(StoreUIManager.Instance!=null&&ReputationUIManager.Instance!=null)
                StoreUIManager.Instance.Notify(MovingNote,"default");
        }
        return book.MovedDay==0||book.MovedDay==day?MovingNote:"";
    }

    // Invitations use their own draw. Leave every other appointment, walk-in,
    // visiting trader and returning character in the same position.
    private record struct Invitation(LotteryChapter Chapter,bool BlockOrdinary,int Resume=-1);
    private static Invitation InviteWinner(PlayerStore? store,uint seed,int day,int career,int cert,string? appointment)
    {
        if(!LotteryEnabled||store==null||string.IsNullOrWhiteSpace(store.runID))return default;
        var hold=new Invitation(LotteryChapter.None,true);
        var book=LotteryLog(store);
        if(book==null||book.Ticket is {Conflict:true}||WinnerToday(store,day))return hold;
        if(book.Ticket is {Closed:false} current)
            return current.Day==day?new(current.Chapter,true,current.Seat):hold;
        if(book.Ticket?.Day>=day)return hold;
        if(book.Ticket is {First:false,Complete:true})return default;
        if(appointment!=null||career<2||cert<2)return hold;
        if(book.FirstDay==0)
            return new(Roll(seed,day,Draw.LotteryInvitation,8)==0?LotteryChapter.First:LotteryChapter.None,true);
        if(book.FirstDay>=day||book.MovedDay==0||book.MovedDay>=day||career<3||cert<3||
            !store.IsPropertyPaid||store.GetCash()<LotteryBanquet.Savings)return hold;
        return Roll(seed,day,Draw.LotteryInvitation,4)==0?new(LotteryChapter.Return,true):hold;
    }

    private static string LotteryName(LotteryChapter chapter)=>chapter==LotteryChapter.First?"穿旧工装的客人":"穿新西服的客人";
    private static string LotteryRequest(LotteryChapter chapter)=>chapter==LotteryChapter.First?
        LotteryBanquet.FirstOrder:LotteryBanquet.ReturnOrder;

    private static void LotteryDialogue(StoreClient guest,LotteryTicket ticket)
    {
        bool first=ticket.First;
        string name=guest.displayName=LotteryName(ticket.Chapter);
        var last=guest.mainDialogue.SetText(name,first?"我要些火腿和鸡蛋，一大块上好的炸肉排，配菜全上，再浇上浓浓的汁儿。":
            "我要些火腿和鸡蛋，一大块上好的炸牛排，配菜全上，再浇上浓浓的汁儿。")
            .NextDialogue().SetText("店主","这得花不少钱，先生。")
            .NextDialogue().SetText(name,first?"我知道，另外再来一大杯冰镇啤酒。":
            "我知道，另外再来一大杯地球可乐。")
            .NextDialogue().SetText(first?name:"店主",first?"逗你的！刚中了十万欧，工装都没换就来了。给我做盘好菜吧。":
            "那颗橙扣……是你啊！这回也开玩笑？")
            .NextDialogue().SetText(name,first?"一盘就够，啤酒也免啦。":"这回来真的。火腿换成鸡肉，土豆也要。都得是地球进口的。")
            .NextDialogue().SetText(name,first?LotteryRequest(ticket.Chapter):
            "牛排、鸡肉、鸡蛋和土豆各一份。原生植物油要五毫升。");
        if(!first)last.NextDialogue().SetText(name,"可乐拿原装的，五百毫升。整桌给你三千起。");
        guest.repeatDialogue=new Dialogue().SetText(name,LotteryRequest(ticket.Chapter));
        guest.acceptDealDialogue?.SetText(name,first?"头一笔奖金，花得值！":"这一桌，我说到做到。");
    }

    private static string LotterySubtitle(LotteryAccount account,int wallet)
    {
        var ticket=account.Ticket;
        if(!LotterySettlement.Ready||account.Blocked||ticket.Conflict)return LotteryConflict;
        if(ticket.Complete)return ticket.First?"吃饱了，谢啦！":"地球宴已结清";
        if(ticket.First)return LotteryBanquet.FirstOrder+$" · 余 {wallet}₵";
        return account.Banquet.Food.Missing()+$"\n整席 {account.Banquet.Qualified}/{LotteryBanquet.Floor}₵ · 余 {wallet}₵";
    }

    private static bool VerifyLottery(PlayerStore store,LotteryAccount account)
    {
        var ticket=account.Ticket;
        if(ticket.Conflict||ticket.Opening<=0||ticket.Balance<0||ticket.Balance>ticket.Opening||
            !ticket.First&&ticket.Opening<LotteryBanquet.Floor||ticket.First&&ticket.Items.Count>1)return false;
        var sold=EmporiumEntry.Instance?.soldElement;
        var ledger=store.soldItemsTracker;
        var unique=new HashSet<int>();int left=ticket.Opening;
        LotteryBanquet sum=default;
        foreach(var row in ticket.Items)
        {
            if(!unique.Add(row.Id)||row.Base<=0||row.Paid<row.Base||row.Paid>left||
                row.Extra!=row.Paid-row.Base||!row.Share.Valid()||sold?.childItems==null||
                sold.childItems.Count(i=>i.uniqueId==row.Id)!=1||
                !sold.childItems.Any(i=>i.uniqueId==row.Id&&i.identifier==row.Product&&ReferenceEquals(i.parentInventory,sold))||
                ledger!=null&&(ledger.Count(r=>r.itemUniqueId==row.Id)!=1||
                    !ledger.Any(r=>r.itemUniqueId==row.Id&&r.itemId==row.Product&&r.clientId==ticket.Role&&r.soldPrice==row.Paid)))
                return false;
            if(ticket.First)
            {
                if(!row.Counts||row.Extra!=0||row.Share!=default||row.Product!=PlatedFoodId)return false;
            }
            else
            {
                if(row.Share.Cola?row.Product!=EarthColaId:row.Product!=PlatedFoodId&&row.Product!=PackagedFoodId)return false;
                sum=sum.Add(row.Share,row.Base,out bool counts,out int extra);
                if(row.Counts!=counts||row.Extra!=extra)return false;
            }
            left-=row.Paid;
        }
        account.Banquet=sum;
        return left==ticket.Balance&&ticket.Complete==(ticket.First?ticket.Items.Count==1:sum.Complete);
    }

    private static bool OpenLottery(StoreClient guest,PlayerStore store,CounterVisit visit,int day,int seat,LotteryChapter chapter)
    {
        var book=LotteryLog(store);
        if(!LotteryEnabled||book==null||seat<0||WinnerToday(store,day))return false;
        bool resume=book.Ticket is {Closed:false};
        if(!resume)
        {
            if(book.Ticket?.Day>=day||book.Ticket is {Conflict:true} or {First:false,Complete:true}||
                (chapter==LotteryChapter.First)!=(book.FirstDay==0))return false;
            int amount=chapter==LotteryChapter.First?guest.GetBudget():LotteryBanquet.Wallet;
            book.Ticket=new LotteryTicket{Run=LotteryRun(store),Day=day,Role=guest.identifier,Seat=seat,
                Number=(book.Ticket?.Number??0)+1,Chapter=chapter,Opening=amount,Balance=amount};
        }
        var ticket=book.Ticket!;
        if(ticket.Day!=day||ticket.Seat!=seat||ticket.Chapter!=chapter||ticket.Role!=guest.identifier)return false;
        guest.tag??=new();
        if(!guest.tag.Contains(ticket.Mark))guest.tag.Add(ticket.Mark);
        guest.clientBuyingIdList.Clear();
        guest.clientBuyingIdList.Add(PlatedFoodId);
        if(!ticket.First)guest.clientBuyingIdList.AddRange(new[]{PackagedFoodId,EarthColaId});
        var account=BindLottery(visit,store,book,resume);
        // Never reset a partially paid bill to its opening amount.
        guest.OverrideBudget(Math.Clamp(ticket.Balance,0,Math.Max(0,ticket.Opening)));
        return true;
    }
    private static LotteryAccount BindLottery(CounterVisit visit,PlayerStore store,LotteryBook book,bool resume)
    {
        var ticket=book.Ticket!;
        var account=new LotteryAccount{Book=book,Raw=store.ModData().GetValueOrDefault(LotteryKey),Started=resume};
        visit.Owner=new(store);visit.Day=ticket.Day;visit.Seat=ticket.Seat;visit.Lottery=account;
        if(resume&&!VerifyLottery(store,account))
        {
            account.Blocked=true;
            log?.Log("[COOKING_LOTTERY] "+LotteryConflict);
        }
        return account;
    }

    // A reloaded native buyer must carry the very same visit tag. The generic
    // lottery identifier, the costume and the temporary counter are insufficient.
    private static void GreetLottery(StoreClient guest)
    {
        if(guest.identifier!=LotteryId||!PlayerStore.HasInstance||!ReferenceEquals(AtCounter(),guest))return;
        var store=PlayerStore.Instance;
        var visit=VisitFor(guest);
        if(visit.Lottery==null&&LotteryLog(store) is {Ticket:{Closed:false} saved} book&&
            saved.Day==StoreStation.GetDayCounter()&&guest.tag?.Contains(saved.Mark)==true)
        {
            var restored=BindLottery(visit,store,book,true);
            if(guest.GetBudget()!=saved.Balance)restored.Blocked=true;
        }
        if(visit.Lottery is not { } account||!CurrentMeal(visit,store)||account.Blocked)return;
        if(!account.Fresh(store)||guest.tag?.Contains(account.Ticket.Mark)!=true||guest.GetBudget()!=account.Ticket.Balance)
        {account.Blocked=true;return;}
        foreach(var line in account.Ticket.Items)visit.Paid.Add(line.Id);
        if(!account.Started)
        {
            account.Started=true;
            account.Commit(store);
        }
    }
    private static string? FinishLottery(PlayerStore store,CounterVisit visit)
    {
        if(visit.Departed||visit.Lottery is not {Started:true} account)return null;
        visit.Departed=true;
        if(account.Blocked||!account.Fresh(store))return LotteryConflict;
        var ticket=account.Ticket;
        ticket.Closed=true;
        account.Commit(store);
        if(ticket.Conflict)return LotteryConflict;
        if(ticket.First)return ticket.Complete?"我去上层区看房，搬了家再来！":"我先去兑奖，回头再吃。";
        return ticket.Complete?"下回还坐这儿，来碗家常饭。":"这些按原价收下，整桌留到下回。";
    }
}

[HarmonyPatch(typeof(StoreClientManager),"TrackClientVisit")]
internal static class VisitingWinner
{
    private static void Postfix(StoreClientManager __instance,StoreClient __0)=>
        CookingGameplay.NativeWinnerVisited(__instance,__0);
}
#endif
