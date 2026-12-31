#if COOKING_DINER && COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const bool StoryOrdersEnabled=true;
    private const string StoryPrefix=ModEntry.Id+".story.v1.";
    private const string ErrandPrefix=ModEntry.Id+".errand.v1.";

    private sealed class StoryProgress
    {
        public int Stage {get;set;}
        public int LastDay {get;set;}
    }

    private static PlayerStore? StoryStore(uint seed,int career,int cert)
    {
        if(!StoryOrdersEnabled||career<2||cert<2||!PlayerStore.HasInstance)return null;
        var store=PlayerStore.Instance;
        return store!=null&&VisitSeed(store)==seed?store:null;
    }

    private static StoryProgress? StoryHistory(PlayerStore store,string role)
    {
        if(!store.ModData().TryGetValue(StoryPrefix+role,out var text))return new StoryProgress();
        try
        {
            var progress=JsonConvert.DeserializeObject<StoryProgress>(text);
            return progress is { Stage:>0,LastDay:>0 }&&progress.Stage<=StoryOrder.Length(role)?progress:null;
        }
        catch(JsonException){return null;}
    }

    private static bool FatherPending(PlayerStore store,int day)=>
        StoryHistory(store,"thawed_father") is {Stage:0} history&&history.LastDay<day;

    // Called for the natural draw only. An appointment never takes a story.
    private static StoryOrder?[]? StoryPlans(PlayerStore? store,uint seed,int day,int[] slots)
    {
        if(store==null||slots.Length==0)return null;
        StoryOrder?[]? orders=null;
        for(int i=0;i<slots.Length;i++)
        {
            string role=Meal.All[slots[i]-1].Id;
            if(StoryOrder.Length(role)==0||StoryHistory(store,role) is not { } history)continue;
            var choice=StoryOrder.Select(role,seed,day,i,slots.Length,history.Stage,history.LastDay);
            if(choice!=null)(orders??=new StoryOrder?[slots.Length])[i]=choice;
        }
        return orders??(StoryReturnsEnabled?ReturningGuest(store,seed,day,slots):null);
    }

    // A completed meal opens a chance for the next chapter, never another
    // guest slot. Keep every natural story, appointment and walk-in first.
    private const bool StoryReturnsEnabled=true;

    private static StoryOrder?[]? ReturningGuest(PlayerStore store,uint seed,int day,int[] slots)
    {
        StoryOrder? Visit(string role,Draw draw,bool ownSeat)
        {
            if(!store.ModData().ContainsKey(StoryPrefix+role) ||
                StoryHistory(store,role) is not {Stage:>0} history || history.Stage>=StoryOrder.Length(role))return null;
            int elapsed=day-history.LastDay;
            int gap=3+Roll(seed,history.LastDay,draw,3);
            if(elapsed<gap)return null;
            int index=Array.FindIndex(slots,x=>Meal.All[x-1].Id==role);
            if(ownSeat!=(index>=0))return null;
            if(!ownSeat)
            {
                // One opportunity every five days, in an extra flexible
                // lower seat only. Never reroll a reserved or special order.
                if((elapsed-gap)%5!=0)return null;
                for(int i=slots.Length-1;i>0;i--)
                {
                    var drawn=Meal.All[slots[i]-1];
                    if(!drawn.Flexible||drawn.Drink!=null||drawn.LocalWish!=null||
                        drawn.Id is "mine" or "shift" or "porter" ||
                        RestoreOrder(store.ModData(),seed,day,i,drawn.Id)!=null)continue;
                    index=i;
                    break;
                }
                if(index<0)return null;
            }
            var order=StoryOrder.Select(role,seed,day,index,slots.Length,history.Stage,history.LastDay,true);
            if(order!=null&&!ownSeat)slots[index]=1+Array.FindIndex(Meal.All,m=>m.Id==role);
            return order;
        }

        StoryOrder? Invite(bool ownSeat)=>Visit("mine",Draw.MineReturn,ownSeat)??Visit("shift",Draw.ShiftReturn,ownSeat);
        var pending=Invite(true)??Invite(false);
        if(pending==null)return null;
        var plans=new StoryOrder?[slots.Length];
        plans[pending.Seat]=pending;
        return plans;
    }

    private static void BeginStory(CounterVisit visit,PlayerStore store,StoryOrder story)
    {
        visit.Owner=new(store);visit.Day=story.Day;visit.Seat=story.Seat;
        visit.Story=story;
        // Remember only the customer's own meal. A request for someone else
        // belongs to them, even if the returning customer pays at the counter.
        if(story.Recipient==""&&!story.Bowl)visit.Person=story.Role;
    }

    private static string StorySubtitle(CounterVisit visit,Meal meal,StoryOrder story,int wallet)=>
        story.Request+"\n"+meal.Progress(visit.Plates,visit.Drinks,story)+$" · 余 {wallet}₵";

    private static string StoryRefusal(CounterVisit visit,StoryOrder story,GameItem item,out bool preferred)
    {
        preferred=false;
        if(visit.Departed||!PlayerStore.HasInstance||!CurrentMeal(visit,PlayerStore.Instance))return "这单已结束";
        if(story.Bowl)
        {
            if(item.identifier!=BowlId||!TryReadSoup(item,out var bowl)||bowl.VolumeUl<=0||bowl.IsJelly)
                return "请盛一碗热鱼汤";
            if(bowl.Risky||bowl.DustUnits>0)return "汤里有杂物或颗粒";
            return story.Check(bowl.Portion,out preferred);
        }
        if(!IsFinishedFood(item)||DishOnCounter(item) is not { } dish||dish.IsDrink)return "请装盘或打包";
        string error=Meals[GuestPrefix+"t1_worker"].Refusal(dish,item.identifier==PackagedFoodId,true);
        if(error!="")return error;
        if(dish.LooseItems.Count>0)return "混有异物";
        return story.Check(dish,out preferred);
    }

    // A real greeting, a matched receipt, and a successful departure are
    // different events. A prediction or an intercepted bell is none of them.
    private static void StoryGreeted(StoreClient guest,CounterVisit visit)
    {
        if(visit.Story is not { } story||story.Recipient==""||visit.Departed||
            !PlayerStore.HasInstance||!ReferenceEquals(guest,AtCounter())||!CurrentMeal(visit,PlayerStore.Instance))return;
        PlayerStore.Instance.ModData()[ErrandPrefix+story.Role+"."+story.Recipient]=story.Request;
    }

    internal static bool? StoryChoice(StoreClient guest,GameItem item)
    {
        if(!visits.TryGetValue(guest,out var visit)||visit.Story is not { } story||
            StoryRefusal(visit,story,item,out bool preferred)!="")return null;
        return preferred;
    }

    private static RecipeTaste? PersonalDish(StoryOrder story,FinishedPortion food)
    {
        if(story.Recipient!=""||story.Bowl)return null;
        var taste=RecipeTaste.Read(food,"淀粉根","咸味");
        if(story.Step==StoryStep.Mine&&story.Check(food,out bool liked)==""&&liked)
            taste.Flavor="咸味，略带焦边";
        return taste;
    }

    internal static void StoryPaid(StoreClient guest,bool preferred)
    {
        if(!visits.TryGetValue(guest,out var visit)||visit.Story is not { } story||visit.Departed||
            !Meals.TryGetValue(guest.identifier,out var meal)||visit.Plates>=meal.PlateCount(story))return;
        visit.Plates++;
        visit.AllPreferred&=preferred;
        var reply=visit.Plates>=meal.PlateCount(story)?story.Reply(visit.AllPreferred):
            $"先收好这份，还差{meal.PlateCount(story)-visit.Plates}份。";
        guest.repeatDialogue?.SetText(meal.Name,reply);
        guest.acceptDealDialogue?.SetText(meal.Name,reply);
    }

    private static void StoryDeparted(PlayerStore owner,StoreClient guest,CounterVisit visit)
    {
        if(visit.Departed||visit.Story is not { } story)return;
        visit.Departed=true;
        if(!visit.Greeted||guest.identifier!=GuestPrefix+story.Role||visit.Plates<story.Plates||visit.Drinks<story.Drinks||
            StoryHistory(owner,story.Role) is not { } before||before.Stage!=story.Stage||before.LastDay>=visit.Day)return;
        owner.ModData()[StoryPrefix+story.Role]=JsonConvert.SerializeObject(
            new StoryProgress{Stage=story.Stage+1,LastDay=visit.Day});
    }
}
#endif
