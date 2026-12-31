#if COOKING_DINER && COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string SupperKey=StoryPrefix+LastSupper.Role;
    private static bool SupperEnabled=>true;
    private static bool MessengerEnabled=>true;
    private static readonly int supperSeat=1+Array.FindIndex(Meal.All,m=>m.Supper);
    private static readonly int messengerSeat=1+Array.FindIndex(Meal.All,m=>m.Id==LastSupper.Messenger);
    private static bool CanSendTaster=>MessengerEnabled&&messengerSeat>0&&Meal.All[messengerSeat-1].InRotation;

    // No payments are persisted here. Only the four actual conversations
    // advance this visitor's dates. A bad entry must never create a new story.
    private static LastSupper? ReadSupper(PlayerStore? store)
    {
        if(!SupperEnabled||store==null||string.IsNullOrWhiteSpace(store.runID))return null;
        if(!store.ModData().TryGetValue(SupperKey,out var raw))return new LastSupper{Run=store.runID};
        try
        {
            var story=JsonConvert.DeserializeObject<LastSupper>(raw);
            return story?.Valid(store.runID)==true?story:null;
        }
        catch(JsonException){return null;}
    }

    private static SupperVisit SupperInvitation(PlayerStore? store,uint seed,int day)
    {
        var chapter=ReadSupper(store)?.Due(day,Roll(seed,day,Draw.SupperSeat,5)==0)??SupperVisit.None;
        return chapter==SupperVisit.Messenger&&!CanSendTaster?SupperVisit.None:chapter;
    }

    private static bool MarkSupper(PlayerStore store,LastSupper expected,SupperVisit chapter,int day)
    {
        if(!PlayerStore.HasInstance||!ReferenceEquals(store,PlayerStore.Instance)||
            day!=Math.Max(1,StoreStation.GetDayCounter())||ReadSupper(store) is not { } story||
            story.Run!=expected.Run||story.Met!=expected.Met||story.Farewell!=expected.Farewell||
            story.Revisit!=expected.Revisit||story.Retrial!=expected.Retrial||
            !story.Record(chapter,day,Roll(VisitSeed(store),day,Draw.SupperNews,2)==0))return false;
        store.ModData()[SupperKey]=JsonConvert.SerializeObject(story);
        return true;
    }

    private static void AppendSupperMessage(Dialogue speech,string name,LastSupper story,Action heard)
    {
        // A delivery or a reservation may already be attached. Preserve the
        // old pages and actions and own only the end of the second new page.
        while(speech.nextDialogue!=null)speech=speech.nextDialogue;
        var words=story.Message();
        var last=speech.NextDialogue().SetText(name,words.First).NextDialogue().SetText(name,words.Second);
        StoryDialogue.WhenDisplayed(last,heard);
    }

    private static void SendSupperNews(PlayerStore owner,StoreClient seller,Dialogue offer,int day,Func<bool> active)
    {
        if(CanSendTaster||ReadSupper(owner) is not { } story||
            story.Due(day,false)!=SupperVisit.Messenger)return;
        AppendSupperMessage(offer,seller.displayName,story,()=>
        {
            if(active()&&!CanSendTaster)MarkSupper(owner,story,SupperVisit.Messenger,day);
        });
    }

    private sealed class SupperTable
    {
        internal LastSupper Story=new();
        internal SupperVisit Chapter;
        internal bool Ready;
        internal FishCakeMatch? Best;
    }

    private static bool OpenSupper(CounterVisit visit,PlayerStore store,int day,int seat,SupperVisit chapter)
    {
        if(seat<0||ReadSupper(store) is not { } story||SupperInvitation(store,VisitSeed(store),day)!=chapter)
            return false;
        visit.Day=day;visit.Seat=seat;visit.Owner=new(store);
        visit.Supper=new SupperTable{Story=story,Chapter=chapter};
        return true;
    }

    private static void SupperDialogue(StoreClient guest,CounterVisit visit,SupperTable table)
    {
        var story=table.Story;
        string name=guest.displayName;
        bool Here()=>!visit.Departed&&visit.Greeted&&!guest.isBusinessComplete&&ReferenceEquals(AtCounter(),guest)&&
            PlayerStore.HasInstance&&CurrentMeal(visit,PlayerStore.Instance);
        if(table.Chapter==SupperVisit.Messenger)
        {
            AppendSupperMessage(guest.mainDialogue,name,story,()=>
            {
                if(Here()&&CanSendTaster)MarkSupper(PlayerStore.Instance,story,SupperVisit.Messenger,visit.Day);
            });
            return;
        }
        var order=guest.mainDialogue.nextDialogue;
        if(table.Chapter==SupperVisit.Ordinary)
        {
            var last=order.SetText(name,LastSupper.Home).NextDialogue().SetText(name,LastSupper.Usual);
            StoryDialogue.WhenDisplayed(last,()=>
            {
                if(Here())MarkSupper(PlayerStore.Instance,story,table.Chapter,visit.Day);
            });
            guest.repeatDialogue?.SetText(name,LastSupper.Usual);
            return;
        }
        guest.mainDialogue.SetText(name,table.Chapter==SupperVisit.Again?"来接人的船误了点。老板，那张凳子还给我留着吗？":LastSupper.Goodbye);
        order.SetText(name,LastSupper.Recipe).NextDialogue()
            .SetText(name,LastSupper.Wallet(guest.GetBudget())+"，做别的好菜也行。");
        guest.repeatDialogue?.SetText(name,LastSupper.Recipe);
    }

    private static void GreetSupper(CounterVisit visit)
    {
        if(visit.Supper is {Chapter:SupperVisit.Ordinary} first)first.Ready=true;
        if(visit.Supper is {Chapter:SupperVisit.Farewell or SupperVisit.Again} table&&
            PlayerStore.HasInstance&&CurrentMeal(visit,PlayerStore.Instance))
            table.Ready=MarkSupper(PlayerStore.Instance,table.Story,table.Chapter,visit.Day);
    }

    private static string SupperRefusal(StoreClient guest,Meal meal,CounterVisit? visit,GameItem item)
    {
        if(visit?.Supper is not { Ready:true } table||visit.Departed||!PlayerStore.HasInstance||
            !CurrentMeal(visit,PlayerStore.Instance)||PlayerStore.Instance.runID!=table.Story.Run)return "请先听完点单";
        if(IsSoldMeal(item))return "已结账";
        if(!IsFinishedFood(item))return "请装盘或打包";
        string refusal=meal.Refusal(DishOnCounter(item),item.identifier==PackagedFoodId,true);
        if(refusal!="")return refusal;
        long price=item.GetNegociatedValue();
        if(price<=0)return "请先议价";
        return price>guest.GetBudget()?"预算不够":"";
    }

    // Match the native last-to-first sale loop. An unaffordable plate stays
    // behind. Smaller dishes following it may still fit the remaining wallet.
    private static int SupperQuote(StoreClient buyer,List<GameItem> items,GameItem? focus,out string reason)
    {
        reason="";
        int total=0,limit=buyer.GetBudget();
        var seen=new HashSet<int>();
        for(int i=items.Count-1;i>=0;i--)
        {
            var item=items[i];
            if(item==null||!seen.Add(item.uniqueId)||!GeneralHelper.IsItemOwned(item)||!CanServe(buyer,item,out _))continue;
            long price=item.GetNegociatedValue();
            if(price>limit-total)
            {
                if(ReferenceEquals(focus,item))reason="这批超出预算";
                continue;
            }
            total+=(int)price;
        }
        return total;
    }

    internal static string SupperPreview(StoreClient guest,GameItem item)
    {
        if(!CanServe(guest,item,out var why))return why;
        if(!ReferenceEquals(item.parentInventory,EmporiumEntry.Instance.backInvinvElement))return "";
        SupperQuote(guest,EmporiumEntry.Instance.GetBackInvItems(),item,out var reason);
        return reason;
    }

    internal static bool IsSupperGuest(StoreClient client)=>client.identifier==GuestPrefix+LastSupper.Role;

    internal static FishCakeMatch? SupperChoice(StoreClient client,GameItem item)
    {
        if(!visits.TryGetValue(client,out var visit)||visit.Supper is not {Ready:true} table||
            table.Chapter==SupperVisit.Ordinary||DishOnCounter(item) is not { } dish)return null;
        return new RegionalFishCake(dish).For(table.Story.Cake);
    }

    internal static void SupperPaid(StoreClient client,FishCakeMatch match)
    {
        if(!visits.TryGetValue(client,out var visit)||visit.Supper is not {Ready:true} table||
            visit.Departed||table.Best>=match)return;
        table.Best=match;
        string reply=LastSupper.Reply(match);
        client.repeatDialogue?.SetText(client.displayName,reply);
        client.acceptDealDialogue?.SetText(client.displayName,reply);
    }
}
#endif
