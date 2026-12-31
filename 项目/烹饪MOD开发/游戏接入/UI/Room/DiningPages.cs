#if COOKING_WALL && COOKING_DINER
using ProbablyStolenCooking.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    internal static string ReplyDiningOffer(PlayerStore desk,int displayedDay,string key,BookingState state,
        int due,int total,int people,bool accept,ref string confirm)
    {
        int today=Math.Max(1,StoreStation.GetDayCounter());
        var current=CookingGameplay.DiningOffers(desk,today).FirstOrDefault(a=>a.Key==key);
        if(today!=displayedDay||due<=today||current==null||current.State!=state||current.Day!=due||
            current.Total!=total||current.People!=people||accept&&state!=BookingState.Offered||
            state is not (BookingState.Offered or BookingState.Accepted))
        {
            confirm="";
            return "这份邀请有变化，请重新确认。";
        }
        if(!accept&&confirm!=key)
        {
            confirm=key;
            return state==BookingState.Accepted?"取消后这单不能再接。再点一次确认。":"谢绝后不能再接。再点一次确认。";
        }
        var decision=accept?BookingState.Accepted:
            state==BookingState.Accepted?BookingState.Cancelled:BookingState.Declined;
        confirm="";
        return CookingGameplay.RespondDiningBooking(desk,today,key,decision);
    }

    private sealed partial class RecipeNotebook
    {
        // Same page, same pointer capture and Escape handling as the recipes.
        // No invisible inventory over the shelf and no standing confirmation box.
        private sealed class InvitationLine
        {
            internal GameObject Row=null!;
            internal TMP_Text Title=null!,Description=null!,Decision=null!,Negative=null!;
            internal Image Accept=null!,Decline=null!;
            internal string Key="";
            internal DiningBooking? Ticket;
            internal BookingState State;
            internal int Day,People,Total;
        }

        private Image invitations=null!;
        private TMP_Text invitationTab=null!;
        private readonly InvitationLine[] offers=new InvitationLine[LinesPerPage];
        private int bookingSheet,bookingDay;
        private string confirmKey="";

        private void BuildAppointments()
        {
            invitations=Framed(page,5,244,108,27,Paper,ToggleAppointments);
            invitationTab=TextOn(invitations,"预约",17,true);
            for(int n=0;n<LinesPerPage;n++)
            {
                int index=n;
                var row=Area(page,5,5+n*80,922,77,Paper);
                var parent=row.rectTransform;
                Trim(parent,0,0,922,2,Gleam);
                Trim(parent,0,74,922,3,Shade);
                Trim(parent,12,5,3,65,Rust);
                Trim(parent,22,36,644,1,Shade);
                var line=offers[index]=new InvitationLine
                {
                    Row=row.gameObject,
                    Title=TextOn(Trim(parent,21,3,650,33,Paper),"",21),
                    Description=TextOn(Trim(parent,21,38,650,34,Paper),"",18),
                    Accept=Framed(parent,678,10,112,55,TabletStyle.GREEN,()=>Reply(index,true)),
                    Decline=Framed(parent,798,10,112,55,Paper,()=>Reply(index,false))
                };
                line.Description.color=Edge;
                line.Decision=TextOn(line.Accept,"接单",19,true);
                line.Negative=TextOn(line.Decline,"谢绝",19,true);
                string shown="",prior="";
                line.Accept.gameObject.GetComponent<Control>().Hint=enter=>
                {
                    if(!enter)
                    {
                        if(shown!=""&&status!=null&&status.text==shown)status.text=prior;
                        shown="";
                        return;
                    }
                    if(!appointments||owner==null||confirmKey!=""||line.Ticket is not {State:BookingState.Offered} ticket)return;
                    prior=status.text;
                    shown=CookingGameplay.BookingStock(owner,ticket);
                    if(shown!="")status.text=shown;
                };
                row.gameObject.SetActive(false);
            }
        }

        private void ToggleAppointments()
        {
            if(!Ready()||!ReferenceEquals(OpenBook,this)||remove>=0||replacement!=null)return;
            generation++;
            appointments=!appointments;
            bookingSheet=0;
            confirmKey="";
            Refresh();
        }

        private void NoticeOnCover()
        {
            if(owner==null||tab==null||!PlayerStore.HasInstance||!ReferenceEquals(owner,PlayerStore.Instance))return;
            int today=Math.Max(1,StoreStation.GetDayCounter());
            var orders=CookingGameplay.DiningOffers(owner,today);
            bool due=orders.Any(o=>o.Day==today&&o.State==BookingState.Accepted);
            tab.text=due?"手记·今日交餐":
                orders.Any(o=>o.State==BookingState.Offered)?"手记·有邀约":"厨师手记";
            tab.color=due||tab.text=="手记·有邀约"?Rust:Ink;
        }

        private bool RefreshAppointments(string note)
        {
            var day=Math.Max(1,StoreStation.GetDayCounter());
            invitations.gameObject.SetActive(remove<0&&replacement==null);
            foreach(var r in offers)r.Row.SetActive(false);
            if(owner==null)return false;
            tab.color=Ink;
            var all=CookingGameplay.DiningOffers(owner,day);
            int waiting=all.Count(o=>o.State==BookingState.Offered||
                o.Day==day&&o.State==BookingState.Accepted);
            invitationTab.text=appointments?"回菜谱":waiting>0?$"预约 · {waiting}":"预约";
            invitationTab.color=waiting>0&&!appointments?Rust:Ink;
            if(!appointments)return false;
            bookingDay=day;
            int count=Math.Max(1,(all.Count+LinesPerPage-1)/LinesPerPage);
            bookingSheet=Math.Clamp(bookingSheet,0,count-1);
            previous.SetActive(bookingSheet>0);
            next.SetActive(bookingSheet+1<count);
            sheetNumber.text=count>1?$"{bookingSheet+1}/{count}":"";
            for(int n=0;n<offers.Length;n++)
            {
                var row=offers[n];
                int pos=bookingSheet*LinesPerPage+n;
                if(pos>=all.Count)continue;
                var a=all[pos];
                row.Ticket=a;
                row.Key=a.Key;
                row.Day=a.Day;
                row.State=a.State;
                row.Total=a.Total;
                row.People=a.People;
                bool pending=a.State==BookingState.Offered&&day<a.Day;
                bool cancellable=a.State==BookingState.Accepted&&day<a.Day;
                row.Row.SetActive(true);
                string when=a.Day==day?"今天":a.Day==day+1?"明天":$"第 {a.Day} 天";
                string price=a.Personal?$"钱包 {a.Total}₵":$"{a.People} 人 · 共 {a.Total}₵";
                row.Title.text=$"{when}　{a.Title}　{price}"+
                    (pending||a.State==BookingState.Accepted?" · "+CookingGameplay.BookingSupplies(a):"");
                row.Description.text=a.Requirements;
                row.Accept.color=pending?TabletStyle.GREEN:Paper;
                row.Accept.raycastTarget=pending;
                row.Decision.color=pending?Gleam:a.State==BookingState.Accepted?Rust:Edge;
                row.Decision.text=a.State switch
                {
                    BookingState.Offered=>pending?"接单":"已过期",
                    BookingState.Accepted=>cancellable?"已接单":"待交餐",
                    BookingState.Declined=>"已谢绝",
                    BookingState.Cancelled=>"已取消",
                    _=>"已付清"
                };
                row.Decline.gameObject.SetActive(pending||cancellable);
                row.Decline.color=confirmKey==a.Key?Rust:Paper;
                row.Negative.color=confirmKey==a.Key?Gleam:Ink;
                row.Negative.text=confirmKey==a.Key?"确认":pending?"谢绝":"取消";
            }
            string notice=all.Count>0?CookingGameplay.BookingSummary(all,day):CookingGameplay.BookingAdvice(owner,day);
            if(all.Count==0)
            {
                var row=offers[0];
                row.Row.SetActive(true);
                row.Title.text="预约簿";
                row.Description.text=notice!=""?notice:"暂时没有预约。";
                row.Accept.gameObject.SetActive(false);
                row.Decline.gameObject.SetActive(false);
            }
            else offers[0].Accept.gameObject.SetActive(true);
            status.text=note!=""?note:all.Count==0?"有新邀约时，封面会提醒。":
                all.Any(a=>a.State==BookingState.Offered)?"指向接单可查备货。成品可直接交付，接单不代购食材。":
                notice!=""?notice:"接单后按约定日到柜台交餐。";
            return true;
        }

        private void Reply(int index,bool accept)
        {
            if(!appointments||!ReferenceEquals(OpenBook,this)||!Ready()||owner==null)return;
            var row=offers[index];
            if(!row.Row.activeInHierarchy)return;
            generation++;
            string reply=ReplyDiningOffer(owner,bookingDay,row.Key,row.State,row.Day,row.Total,row.People,accept,ref confirmKey);
            int today=Math.Max(1,StoreStation.GetDayCounter());
            lastMenuDay=today;
            lastMenuChange=CookingGameplay.MenuChanges;
            Refresh(reply);
        }
    }
}
#endif
