#if COOKING_DINER && COOKING_WALL
using System.Reflection.Emit;
using HarmonyLib;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string ShortWallet="钱不够，少选几件或调低价钱。";
    private static bool LotteryTag(StoreClient guest)=>guest.identifier==LotteryId&&
        guest.tag?.Any(t=>t!=null&&t.StartsWith(LotteryKey+".",StringComparison.Ordinal))==true;
    private static string LotteryReaction(LotteryAccount bill,bool accepted,string reason)=>
        !accepted?reason:bill.Ticket.First?"这香味一出来，我就知道没走错店。":
        bill.Banquet.Food.Missing()+"。单样照价收，凑齐了我补足三千。";

    private static string LotteryItem(StoreClient guest,CounterVisit visit,GameItem item,out LotteryShare share)
    {
        share=default;
        var account=visit.Lottery!;
        var ticket=account.Ticket;
        if(visit.Departed||!visit.Greeted||!account.Started||ticket.Closed||
            !PlayerStore.HasInstance||!CurrentMeal(visit,PlayerStore.Instance))return "这单已结束";
        if(!LotterySettlement.Ready||account.Blocked||ticket.Conflict||!account.Fresh(PlayerStore.Instance)||
            guest.tag?.Contains(ticket.Mark)!=true||guest.GetBudget()!=ticket.Balance)return LotteryConflict;
        if(IsSoldMeal(item)||visit.Paid.Contains(item.uniqueId))return "已结账";
        if(ticket.First&&ticket.Complete)return "这一盘就够啦。";
        if(!ticket.First&&item.identifier==EarthColaId)
        {
            if(!TryVerifyEarthCola(item,out var why))return why;
            share=LotteryShare.Bottle;
            return "";
        }
        if(item.identifier!=PlatedFoodId&&(ticket.First||item.identifier!=PackagedFoodId))
            return ticket.First?"来一盘熟菜就行，啤酒是逗你的。":"饮料只要原封地球可乐。";
        if(ReadProcessableMeal(item) is not { } food||food.IsDrink)return "请上熟菜";
        string refusal=Meals[GuestPrefix+"t1_worker"].Refusal(food,item.identifier==PackagedFoodId,true);
        if(refusal!="")return refusal;
        if(food.LooseItems.Count!=0||food.Contents.Material.ForeignTrace)return "混有异物";
        if(CookedFoodLaw.EvaluatePrototype(food)!=CookedFoodLegalStatus.Legal)return "不收违禁品";
        if(food.Preparation.Count==0||food.Preparation.Any(part=>part.Amount>0&&(part.Maturity<100||part.Dough is {Cook:<100})))
            return "这道菜还没熟透。";
        if(ticket.First&&food.Score<LotteryBanquet.FirstScore)return $"这一盘还差 {LotteryBanquet.FirstScore-food.Score} 分";
        if(!ticket.First)share=LotteryShare.Read(food);
        return "";
    }

    private static bool ForSale(GameItem item)=>item!=null&&item.unitCount==1&&!ItemPinHelper.IsPinned(item)&&
        EmporiumEntry.Instance?.backInvinvElement is { } back&&ReferenceEquals(item.parentInventory,back)&&
        back.childItems.Contains(item)&&GeneralHelper.IsItemOwned(item);

    private sealed class LotteryDraft
    {
        internal LotteryBanquet Final;
        internal int Total,Extra;
        internal readonly Dictionary<int,LotteryLine> Rows=new();
    }
    private static LotteryDraft? QuoteLottery(StoreClient guest,CounterVisit visit,IList<GameItem> items,bool strict)
    {
        var account=visit.Lottery!;
        var draft=new LotteryDraft{Final=account.Banquet};
        for(int i=items.Count-1;i>=0;i--)
        {
            var item=items[i];
            if(account.Ticket.First&&draft.Rows.Count>0)break;
            if(!ForSale(item)||draft.Rows.ContainsKey(item.uniqueId)||LotteryItem(guest,visit,item,out var share)!="")
            {
                if(strict)return null;
                continue;
            }
            long raw=item.GetNegociatedValue();
            if(raw<=0||raw>int.MaxValue-LotteryBanquet.Floor-draft.Total)return null;
            bool counts=true;int extra=0;
            if(!account.Ticket.First)draft.Final=draft.Final.Add(share,(int)raw,out counts,out extra);
            int paid=(int)raw+extra;
            draft.Rows.Add(item.uniqueId,new(item.uniqueId,item.identifier,share,(int)raw,extra,paid,counts));
            draft.Total+=paid;
            draft.Extra+=extra;
        }
        return draft;
    }
    private static bool Lucky(StoreClient? buyer,out CounterVisit visit)
    {
        visit=null!;
        if(buyer is not {isBusinessComplete:false,identifier:LotteryId}||
            !visits.TryGetValue(buyer,out var found)||found.Lottery==null)return false;
        visit=found;
        return true;
    }
    internal static void LotteryPrice(List<GameItem> items,ref int price)
    {
        var buyer=AtCounter();
        if(!Lucky(buyer,out var visit)||items.Count==0||items.Any(i=>i==null||
            !ReferenceEquals(i.parentInventory,EmporiumEntry.Instance?.backInvinvElement)))return;
        if(QuoteLottery(buyer!,visit,items,false) is { } draft)price=draft.Total;
    }
    internal static int LotterySingle(GameItem item,int price)
    {
        var buyer=AtCounter();
        return Lucky(buyer,out var visit)&&QuoteLottery(buyer!,visit,new[]{item},true) is { } draft?
            draft.Total:price;
    }
    internal static string? LotteryRow(StoreClient buyer,GameItem item)
    {
        if(!Lucky(buyer,out var visit)||!ReferenceEquals(buyer,AtCounter())||!ForSale(item))return null;
        if(!CanServe(buyer,item,out var error))return error;
        if(QuoteLottery(buyer,visit,EmporiumEntry.Instance.GetBackInvItems(),false) is not { } draft)return null;
        if(!draft.Rows.ContainsKey(item.uniqueId))return "只收一盘";
        return draft.Total>buyer.GetBudget()?ShortWallet:null;
    }
    internal static string LotteryHeader(StoreClient buyer)
    {
        string status=DinerSubtitle(buyer);
        if(!Lucky(buyer,out var visit)||visit.Lottery!.Ticket.First||!ReferenceEquals(AtCounter(),buyer)||
            EmporiumEntry.Instance?.backInvinvElement is not { } back||back.childItems.Count==0)return status;
        var quote=QuoteLottery(buyer,visit,EmporiumEntry.Instance.GetBackInvItems(),false);
        if(quote==null||quote.Total==0)return status;
        if(quote.Total>buyer.GetBudget())return visit.Lottery.Banquet.Food.Missing()+"\n"+ShortWallet;
        return quote.Extra==0?status:visit.Lottery.Banquet.Food.Missing()+
            $"\n本批 {quote.Total-quote.Extra}₵＋补足 {quote.Extra}₵ · 余 {buyer.GetBudget()}₵";
    }
    private static string LotteryPreview(StoreClient buyer,GameItem item)
    {
        if(!Lucky(buyer,out var visit))return "";
        string status=LotteryHeader(buyer);
        if(QuoteLottery(buyer,visit,new[]{item},true) is not { } draft)return status;
        if(draft.Total>buyer.GetBudget())return status+"\n"+ShortWallet;
        var row=draft.Rows[item.uniqueId];
        string price=row.Extra>0?$"{row.Base}₵＋整席补足 {row.Extra}₵":
            row.Counts?"照价收":"另买，不抵整席";
        return status+$"\n单卖 {row.Paid}₵ · "+price;
    }

    [ThreadStatic] private static LotteryDeal? settling;
    [ThreadStatic] private static LotteryBatch? batch;
    internal sealed class LotteryDeal
    {
        internal StoreClient Guest=null!;
        internal PlayerStore Store=null!;
        internal GameItem Item=null!;
        internal LotteryLine Line;
        internal long Cash;
        internal int Wallet;
        internal bool Read,Confirmed;
        internal OperationCanceledException? Changed;
    }
    internal sealed class LotteryBatch
    {
        internal StoreClient Guest=null!;
        internal Dictionary<int,LotteryLine> Rows=null!;
    }
    private static bool StopLottery(StoreClient guest,string reason)
    {
        guest.repeatDialogue?.SetText(guest.displayName,reason);
        if(StoreUIManager.Instance!=null&&ReputationUIManager.Instance!=null)
            StoreUIManager.Instance.Notify(reason,"default");
        return false;
    }

    internal static bool StartLotteryBatch(List<GameItem> items,out LotteryBatch? state)
    {
        state=null;
        var buyer=AtCounter();
        if(batch!=null||settling!=null)return false;
        if(!Lucky(buyer,out var visit))return buyer==null||!LotteryTag(buyer);
        var draft=QuoteLottery(buyer!,visit,items,true);
        if(draft==null||draft.Rows.Count==0)return StopLottery(buyer!,"货变了，请重新确认。");
        if(draft.Total>buyer!.GetBudget())return StopLottery(buyer,ShortWallet);
        state=batch=new LotteryBatch{Guest=buyer,Rows=draft.Rows};
        return true;
    }
    internal static void EndLotteryBatch(LotteryBatch? state)
    {
        if(state!=null&&ReferenceEquals(batch,state))batch=null;
    }

    internal static bool PermitLottery(StoreClient? buyer,GameItem item,out LotteryDeal? deal)
    {
        deal=null;
        if(settling!=null||batch!=null&&!ReferenceEquals(batch.Guest,buyer))return false;
        if(!Lucky(buyer,out var visit))return buyer==null||!LotteryTag(buyer);
        if(!LotterySettlement.Ready)return StopLottery(buyer!,LotteryConflict);
        if(item==null||!CanServe(buyer!,item,out _)||
            QuoteLottery(buyer!,visit,new[]{item},true) is not { } draft)return false;
        var row=draft.Rows[item.uniqueId];
        if(batch!=null&&(!batch.Rows.TryGetValue(row.Id,out var quoted)||quoted.Base!=row.Base||
            quoted.Product!=row.Product||quoted.Share!=row.Share))return false;
        if(row.Paid>buyer!.GetBudget())return StopLottery(buyer,ShortWallet);
        var store=PlayerStore.Instance;
        if(store.soldItemsTracker==null)return StopLottery(buyer,LotteryConflict);
        deal=settling=new LotteryDeal{Guest=buyer,Store=store,Item=item,Cash=store.GetCash(),Wallet=buyer.GetBudget(),Line=row};
        return true;
    }
    internal static Exception? ReleaseLottery(LotteryDeal? deal,Exception? failure)
    {
        if(deal==null||!ReferenceEquals(deal,settling))return failure;
        settling=null;
        // If another patch cancelled the receipt after money moved, retain
        // the saved bill and block all further adjustments until reconciled.
        if(!deal.Confirmed&&PlayerStore.HasInstance&&ReferenceEquals(deal.Store,PlayerStore.Instance)&&
            visits.TryGetValue(deal.Guest,out var visit)&&visit.Lottery is { } account&&
            !account.Ticket.Conflict&&account.Fresh(deal.Store)&&
            (deal.Wallet!=deal.Guest.GetBudget()||deal.Cash!=deal.Store.GetCash()||IsSoldMeal(deal.Item)))
        {
            account.Ticket.Conflict=true;
            account.Commit(deal.Store);
            log?.Log("[COOKING_LOTTERY] "+LotteryConflict);
        }
        // A late inspection can invalidate this one offer. Only consume the
        // exact cancellation issued by this call, never a native exception.
        if(failure==null||!ReferenceEquals(deal.Changed,failure))return failure;
        if(ReferenceEquals(deal.Guest,AtCounter()))StopLottery(deal.Guest,failure.Message);
        return null;
    }

    // Called only at the native cash read, after PerformOnSoldCheck. A second
    // read by logging, sale history or the tablet always sees the base price.
    internal static long SettleLottery(long price,GameItem item)
    {
        var deal=settling;
        if(deal==null)return price;
        var guest=deal.Guest;
        if(deal.Read||!ReferenceEquals(item,deal.Item)||!ReferenceEquals(guest,AtCounter())||
            !ReferenceEquals(deal.Store,PlayerStore.Instance)||deal.Store.GetCash()!=deal.Cash||guest.GetBudget()!=deal.Wallet||
            deal.Line.Base!=price||deal.Line.Product!=item.identifier||deal.Line.Id!=item.uniqueId||
            !ForSale(item)||!Lucky(guest,out var visit)||LotteryItem(guest,visit,item,out var share)!=""||share!=deal.Line.Share)
        {
            // Abort before the first native debit, even when another sale
            // check changed this item after our prefix ran.
            deal.Changed=new OperationCanceledException("货物或价钱变了，请重新确认。");
            throw deal.Changed;
        }
        deal.Read=true;
        return deal.Line.Paid;
    }


    internal static bool ConfirmLottery(StoreClient guest,GameItem item,LotteryDeal deal,int start)
    {
        if(!ReferenceEquals(settling,deal)||!deal.Read||!ReferenceEquals(item,deal.Item)||
            !ReferenceEquals(guest,deal.Guest)||!ReferenceEquals(guest,AtCounter())||!ReferenceEquals(PlayerStore.Instance,deal.Store)||
            !Lucky(guest,out var visit)||visit.Paid.Contains(deal.Line.Id))return false;
        var store=deal.Store;
        var account=visit.Lottery!;
        var ticket=account.Ticket;
        var row=deal.Line;
        var ledger=store.soldItemsTracker;
        if(!account.Fresh(store)||!CurrentMeal(visit,store)||ticket.Closed||ticket.Conflict||
            guest.tag?.Contains(ticket.Mark)!=true||row.Id!=item.uniqueId||row.Product!=item.identifier||
            !TryPaidRow(store,guest,item,start)||ledger.Count!=start+1||ledger[start].soldPrice!=row.Paid||
            guest.GetBudget()!=deal.Wallet-row.Paid||store.GetCash()!=deal.Cash+row.Paid)
        {
            ticket.Conflict=true;
            account.Commit(store);
            log?.Log("[COOKING_LOTTERY] "+LotteryConflict);
            return StopLottery(guest,LotteryConflict);
        }
        visit.Paid.Add(row.Id);
        ticket.Items.Add(row);
        ticket.Balance=guest.GetBudget();
        if(ticket.First)
        {
            ticket.Complete=true;
            account.Book.FirstDay=ticket.Day;
        }
        else
        {
            account.Banquet=account.Banquet.Add(row.Share,row.Base,out _,out _);
            ticket.Complete=account.Banquet.Complete;
        }
        account.Commit(store);
        deal.Confirmed=true;
        string reply=ticket.First?"头一笔奖金，花得值！":ticket.Complete?"这一桌，我说到做到。":
            account.Banquet.Food.Missing()+"，我等得起。";
        guest.acceptDealDialogue?.SetText(guest.displayName,reply);
        guest.repeatDialogue?.SetText(guest.displayName,reply);
        return true;
    }
}

[HarmonyPatch(typeof(NegociationUIManager),"SumNegociatedValue")]
internal static class LotteryTotal
{
    private static void Postfix(List<GameItem> __0,ref int __result)=>CookingGameplay.LotteryPrice(__0,ref __result);
}
[HarmonyPatch(typeof(NegociationUIManager),"GetFinalOfferValue")]
internal static class LotterySinglePrice
{
    private static void Postfix(GameItem __0,ref int __result)=>__result=CookingGameplay.LotterySingle(__0,__result);
}
[HarmonyPatch(typeof(NegociationUIManager),"SellMultiple")]
internal static class LotterySelection
{
    private static bool Prefix(List<GameItem> __0,out CookingGameplay.LotteryBatch? __state)=>
        CookingGameplay.StartLotteryBatch(__0,out __state);
    private static void Finalizer(CookingGameplay.LotteryBatch? __state)=>CookingGameplay.EndLotteryBatch(__state);
}

// The native amount is stored in a local before budget or stock changes.
// Abort at that boundary if a late inspection changed the item or the buyer.
[HarmonyPatch(typeof(PlayerStore),nameof(PlayerStore.SellItem),new[]{typeof(GameItem)})]
internal static class LotterySettlement
{
    internal static bool Ready {get;private set;}
    [HarmonyPriority(Priority.Last)]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        Ready=false;
        var code=instructions.ToList();
        var price=AccessTools.Method(typeof(GameItem),nameof(GameItem.GetNegociatedValue));
        int i=code.FindIndex(c=>c.Calls(price));
        if(i<2||i+4>=code.Count||code.Count(c=>c.Calls(price))!=1||
            code[i-1].opcode!=OpCodes.Ldarg_1||code[i+1].opcode!=OpCodes.Conv_I4||
            code[i+2].opcode!=OpCodes.Add||code[i+3].opcode!=OpCodes.Stloc_1)return code;
        code.InsertRange(i+1,new[]{new CodeInstruction(OpCodes.Ldarg_1),
            new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(CookingGameplay),nameof(CookingGameplay.SettleLottery)))});
        Ready=true;
        return code;
    }
}
#endif
