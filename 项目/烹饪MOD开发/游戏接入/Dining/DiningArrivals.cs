#if COOKING_DINER && COOKING_WALL
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // These names are stable for the native client tracker. They describe
    // a type of visitor, never the store, date, physical seat or order key.
    private static string BookingVisitorId(string role,bool personal)=>
        GuestPrefix+(personal?"personal.":"booking.")+role;

    private static Dictionary<string,Meal> DinnerRoster()
    {
        var all=Meal.All.ToDictionary(m=>GuestPrefix+m.Id);
        foreach(var meal in Meal.All)
        {
            if(meal.Id is "mine" or "lift" or "nurse" or "inspection" or "t1_porter" or "fund" or "museum")
                all.Add(BookingVisitorId(meal.Id,false),meal);
            if(meal.Id is "fund" or "museum")all.Add(BookingVisitorId(meal.Id,true),meal);
        }
        return all;
    }

    // Leave the first meeting to the unmodified pool. A paid regular can
    // then revisit an ordinary seat, including before property ownership.
    private static int ReturnDiner(PlayerStore? store,uint seed,int day,int rep,int seat,int[] pool,int start)
    {
        if(store==null||rep<40||seat!=0||Roll(seed,day,Draw.ReturnSeat,100)>=40||pool.Length<2)return -1;
        var from=Meal.All[pool[start]-1];
        if(from.Upper||!from.Flexible||from.LocalWish!=null||from.Drink!=null||
            from.Id is "mine" or "shift" or "porter" or "lottery")return -1;
        var possible=new List<int>();
        foreach(string id in NamedDiners)
        {
            var bond=ReadBond(store.ModData(),id);
            if(bond==null||bond.Day<=0||day-bond.Day<2||bond.Level<1)continue;
            int candidate=Array.FindIndex(pool,s=>Meal.All[s-1].Id==id);
            if(candidate>=0)possible.Add(candidate);
        }
        return possible.Count==0?-1:possible[Roll(seed,day,Draw.ReturnFriend,possible.Count)];
    }

    private static bool ActiveReservation(PlayerStore store,int day,DiningBooking ticket,ReservationBook book)
    {
        if(!DinnerOwner(store,day)||ticket.Day!=day||ticket.Shop!=store.runID||
            !book.Schedule.Orders.TryGetValue(ticket.Key,out var order)||order.State!=BookingState.Accepted||
            ticket.People!=order.People||ticket.Total!=order.Total||!order.Valid())return false;
        return !order.Personal&&order.Kind!=GroupDining.Banquet||InvitationValid(store,book,day,day);
    }

    private static bool PayReservation(PlayerStore store,int day,DiningBooking ticket,TableQuote quote,int paid)
    {
        if(ReadReservations(store) is not { } book||!ActiveReservation(store,day,ticket,book)||
            !book.Schedule.Orders[ticket.Key].Settle(day,quote,paid))return false;
        WriteReservations(store,day,book);
        return true;
    }

    // Appointment seats are appended AFTER the frozen daily draw. Do not
    // convert a walk-in, repurpose a story visitor or reseed the stock list.
    private static void QueueReservations(StoreClientManager manager,PlayerStore store,int firstSeat)
    {
        int day=StoreStation.GetDayCounter();
        if(!DinnerOwner(store,day)||ReadReservations(store) is not { } book)return;
        foreach(var order in book.Schedule.Due(store.runID,day))
        {
            if(!ActiveReservation(store,day,order,book)||order.Guest() is not { } patron)continue;
            string role=order.Personal?order.PersonalId:order.Kind switch
            {
                GroupDining.Dock=>"mine", GroupDining.Repairs=>"lift", GroupDining.Hospital=>"nurse",
                GroupDining.Security=>"inspection", GroupDining.Freight=>"t1_porter",
                GroupDining.Business=>"fund", GroupDining.Banquet=>"museum", _=>""
            };
            string id=BookingVisitorId(role,order.Personal);
            if(!Meals.TryGetValue(id,out var meal)||manager.clientStack.Any(c=>c.identifier==id))continue;
            var buyer=meal.Upper?StoreClientList.CreateUpperLowerVisitor():StoreClientList.CreateSpacerClientFood();
            ModHelper.SetClientSource(buyer,ModEntry.Id);
            buyer.identifier=id;
            buyer.displayName=order.Title;
            buyer.useClientBudget=true;
            buyer.clientBuyingTagList.Clear();
            buyer.clientBuyingIdList.Clear();
            var visit=VisitFor(buyer);
            visit.Owner=new(store);visit.Day=day;visit.Seat=firstSeat++;
            string? snapshot=store.ModData()[ReservationBookKey];
            ReservationBook? live=book;
            bool Current()
            {
                if(!store.ModData().TryGetValue(ReservationBookKey,out var encoded))return false;
                if(encoded!=snapshot){snapshot=encoded;live=ReadReservations(store);}
                return live!=null&&ActiveReservation(store,day,order,live);
            }
            bool Settle(TableQuote bill,int amount)=>PayReservation(store,day,order,bill,amount);
            if(!AttachReservation(buyer,meal,visit,store,patron,Current,Settle))continue;
            string hello=order.Personal?"朋友推荐我来的。拿手菜还有吗？":
                order.Banquet?"我们约好了今天来吃饭。":"按约定来取餐了，核好份数再一起付。";
            buyer.mainDialogue=new Dialogue().SetText(order.Title,hello);
            buyer.mainDialogue.NextDialogue().SetText(order.Title,order.Request);
            buyer.repeatDialogue=new Dialogue().SetText(order.Title,order.Request);
            GuestPortraits.TryUse(buyer,role);
            // The accepted contract supplies the date. Random-visit cooldowns
            // must not suppress delivery, even on consecutive days. AddClient
            // still applies native client blocks and records this visitor.
            manager.AddClient(buyer);
        }
    }
}
#endif
