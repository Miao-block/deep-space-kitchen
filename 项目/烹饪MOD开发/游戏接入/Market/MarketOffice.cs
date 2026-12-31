#if COOKING_WALL
using ProbablyStolenCooking.Core;
using TMPro;
using UnityEngine;
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private sealed partial class MarketScreen
    {
        private void ConfirmService(MarketService action)
        {
            office=true;receipt=false;cancelId=0;offer=action;note="";Redraw();
        }
        private static string ServiceName(MarketService action)=>action switch
        {
            MarketService.Join=>"上区入会",
            MarketService.Register=>"商户登记",
            MarketService.Expand=>"扩建食品仓",
            MarketService.Daily=>"每天四块",
            MarketService.TopUp=>"补足四块",
            MarketService.Direct=>"合成厂直供",
            _=>"暂停日配"
        };
        private string Details(MarketService action)
        {
            return action switch
            {
                MarketService.Join=>"凭进口商推荐函一次支付 500 ₵。普通会员每周 8 件，享九折。上城区关系升高后可享更高等级。",
                MarketService.Register=>"持厨师证，厨师声望达到 0 后免费登记。下区商户按原价起购，协会另有每周 20 件的基础额度。达到 40 可订明日批次，80 可买整箱。",
                MarketService.Daily=>"明早起每天送 4 块合成肉砖，收货时扣 80 ₵，计入协会周额度。当天空间或现款不足时不扣款，可手动重试。",
                MarketService.TopUp=>"明早起将合成肉砖补至 4 块，在库及待领都算。每块 20 ₵，收货时按实际数量扣款及协会额度。",
                MarketService.Stop=>"暂停今后配送，已收到的食材不退回。",
                _=>"明日起连续 7 天，每天 4 块合成肉砖。总价 560 ₵，先付 300 ₵，按批抵扣，余款 260 ₵ 随到随结。工厂货不占协会额度，终止时退未抵扣的预付款。"
            };
        }
        private void ShowOffice()
        {
            ShowKeeper(MarketPlace.Guild,"femaleEng1","林筠 · 供销窗口",
                $"关系　下区 {buyer.Lower}　上区 {buyer.Upper}　黑市 {buyer.Underground}");
            if(offer is { } service){DrawContract(service);return;}
            if(cancelId!=0 && book.Pending.Find(p=>p.Id==cancelId) is { } cancel)
            {DrawCancellation(cancel);return;}
            DrawLog();
            bool direct=book.Pending.Any(p=>p.Direct);
            bool routes=!direct && MarketCatalog.CanContract(buyer,book);
            bool active=book.Route!=MarketRoute.Off;
            void Option(MarketService action,int x,int w,bool enabled,string? caption=null)
            {
                Key(body!,ServiceName(action),x,988,w,68,enabled?()=>ConfirmService(action):null,
                    action==MarketService.Stop?Rust:Moss,22,caption);
            }
            if(active)
            {
                Option(MarketService.Stop,28,152,true);
                Option(book.Route==MarketRoute.Daily?MarketService.TopUp:MarketService.Daily,188,164,routes);
                Key(body!,"重试日配",360,988,164,68,routes && book.RouteDay<day?RetryRoute:null,Blue,22);
            }
            else if(!direct)
            {
                Option(MarketService.Daily,28,152,routes);
                Option(MarketService.TopUp,188,164,routes);
                Option(MarketService.Direct,360,192,routes);
            }
            else
            {
                var first=book.Pending.First(p=>p.Direct);
                Key(body!,"终止直供",28,988,192,68,()=>{cancelId=first.Id;note="";Redraw();},Rust);
            }
        }

        private string OfficeStatus()
        {
            if(book.Pending.Any(p=>p.Direct))
                return $"直供还剩 {book.Pending.Count(p=>p.Direct)} 批，终止时退还抵用余款。";
            if(!MarketCatalog.CanContract(buyer,book))return "登记商户且厨师声望达 120，可办日配或直供。";
            return book.Route switch
            {
                MarketRoute.Daily=>"日配中，每天送四块合成肉砖。",
                MarketRoute.TopUp=>"日配中，每天将合成肉砖补到四块。",
                _=>"合成肉砖可按天配送，也可签七天直供合同。"
            };
        }
        private void DrawLog()
        {
            int pages=Math.Max(1,(book.Pending.Count+TicketSize-1)/TicketSize);
            ticketPage=Math.Clamp(ticketPage,0,pages-1);
            int rows=Math.Min(TicketSize,book.Pending.Count-ticketPage*TicketSize);
            int height=136+Math.Max(1,rows)*72;
            var sheet=Fixture(body!,Part.Folder,36,956-height,1156,height,Print);
            Fixture(sheet,Part.Clip,482,0,184,36);
            int units=book.Pending.Sum(p=>p.Units);
            int paid=book.Pending.Sum(p=>p.Paid);
            Words(sheet,"到货簿",68,39,134,52,27,Maroon,TextAlignmentOptions.MidlineLeft);
            Words(sheet,$"待领 {units} 件　已付 {paid} ₵",209,39,420,52,23,Ink,TextAlignmentOptions.MidlineLeft);
            if(pages>1)
            {
                if(ticketPage>0)Key(sheet,"上一页",748,35,118,58,()=>{ticketPage--;Redraw();},Tin,21);
                Words(sheet,$"{ticketPage+1}/{pages}",870,39,94,46,22,Ink);
                if(ticketPage+1<pages)Key(sheet,"下一页",968,35,124,58,()=>{ticketPage++;Redraw();},Tin,21);
            }
            else if(Pieces>0)Words(sheet,$"筐中另有 {Pieces} 件未付款",667,39,424,50,21,Faded,TextAlignmentOptions.MidlineRight);
            Fill(sheet,70,95,1020,3,Faded);
            if(rows==0)
                Words(sheet,"暂无待领货物。预订和直供会按到货日记在这里。",70,106,1010,54,23,Faded,TextAlignmentOptions.MidlineLeft);
            int i=0;
            foreach(var p in book.Pending.OrderBy(p=>p.Day).ThenBy(p=>p.Id).Skip(ticketPage*TicketSize).Take(TicketSize))
            {
                int y=104+72*i++;
                var g=p.Product();
                string source=p.Direct?"工厂直供":Place(g.Place);
                Picture(sheet,Icon(g.Item),68,y,60,60);
                Words(sheet,$"{ShortName(g)} × {p.Units}",136,y,242,58,22,Ink,TextAlignmentOptions.MidlineLeft);
                Words(sheet,source,380,y,134,58,21,Faded);
                Words(sheet,$"第 {p.Day} 天",519,y,126,58,21,Ink);
                Words(sheet,p.Paid==p.Cost?"已付清":$"待付 {p.Cost-p.Paid} ₵",648,y,146,58,21,Maroon);
                Key(sheet,p.Day<=day?"领货":"在途",804,y+1,120,58,p.Day<=day?()=>Receive(p.Id):null,Moss,22);
                Key(sheet,p.Direct?"终止直供":"退订",934,y+1,156,58,()=>
                {cancelId=p.Id;note="";Redraw();},Rust,22);
                if(i<rows)Fill(sheet,70,y+65,1020,2,new(147,99,75,95));
            }
        }

        private void WarehouseSheet()
        {
            bool expand=offer==MarketService.Expand;
            if(!expand && (offer!=null || cancelId!=0))return;
            int pages=MarketStorage.ShelfCount(book.Storage);
            int rows=pages<=4?pages:(pages+1)/2;
            int height=160+Math.Max(2,rows)*36;
            int x=expand?232:1216, y=expand?956-height:868-height;
            var crt=Fixture(body!,Part.Register,x,y,672,height);
            string name=pages==0?"食品仓尚未启用":MarketStorage.Label(book.Storage);
            Words(crt,name,44,29,270,48,25,Sea,TextAlignmentOptions.MidlineLeft);
            Words(crt,$"{pages} 架　共 {MarketStorage.Capacity(book.Storage)} 格",320,29,294,48,22,Ivory,TextAlignmentOptions.MidlineRight);
            if(pages==0)
                Words(crt,"未开仓时，到货先试放工作台。",42,84,574,64,22,Ivory);
            for(int i=0;i<pages;i++)
            {
                int left=42+i/rows*292, top=82+i%rows*36;
                int width=pages>4?148:436;
                int fill=MarketFill(i);
                Words(crt,$"{i+1:00}",left,top,42,32,20,Dusk);
                Fill(crt,left+52,top+7,width,17,Ink);
                if(fill>0)Fill(crt,left+52,top+7,Math.Max(3,width*fill/100),17,fill>=90?Amber:Moss);
                Words(crt,fill+"%",left+54+width,top,74,32,20,Ivory,TextAlignmentOptions.MidlineRight);
            }
            string note=pages==0?"首架 150 格　·　120 ₵":book.Storage==5?
                "通电隔夜冷藏　·　按实物形状摆放":"货架占用率　·　满架时再试工作台";
            Words(crt,note,48,height-71,568,39,20,Dusk);
            if(expand)return;
            Key(body!,"商户登记",1236,876,180,64,!book.Registered?()=>ConfirmService(MarketService.Register):null,
                Moss,22,book.Registered?"已登记":null);
            Key(body!,"上区入会",1428,876,180,64,!book.UpperMember?()=>ConfirmService(MarketService.Join):null,
                Moss,22,book.UpperMember?"已入会":null);
            Key(body!,"扩建食品仓",1620,876,228,64,book.Storage<5?()=>ConfirmService(MarketService.Expand):null,
                Blue,22,book.Storage==5?"已达最高级":null);
        }

        private RectTransform Contract(string title,string subtitle)
        {
            var paper=Fixture(body!,Part.Folder,1096,406,788,544,Print);
            Fixture(paper,Part.Clip,292,0,180,40);
            Words(paper,title,66,50,410,54,28,Maroon,TextAlignmentOptions.MidlineLeft);
            Words(paper,subtitle,460,52,254,48,21,Faded,TextAlignmentOptions.MidlineRight);
            Fill(paper,66,110,648,4,Faded);
            return paper;
        }
        private void DrawContract(MarketService action)
        {
            var plan=MarketOrders.Service(book,buyer,action,out string reason);
            bool meat=action is MarketService.Daily or MarketService.Direct or MarketService.TopUp or MarketService.Stop;
            if(meat)PackPreview(MarketCatalog.Meat,4,"合成肉砖　·　每批至多四块");
            else if(action is MarketService.Join or MarketService.Register)
                PackPreview(action==MarketService.Register?"cooking_guild_permit":"cooking_guild_postcard",
                    1,action==MarketService.Register?"厨师协会　·　商户登记":"上区保税仓　·　会员申请");
            var paper=Contract(ServiceName(action),meat?"供货合约":action==MarketService.Expand?"仓储申请":"商户申请");
            if(action==MarketService.Expand)
            {
                int stage=book.Storage+1;
                string term=stage>=4?"　需商户登记":"";
                Words(paper,$"{MarketStorage.Label(stage)}　{MarketStorage.Capacity(stage)} 格　{MarketStorage.Price(stage)} ₵",
                    69,128,644,56,25,Ink,TextAlignmentOptions.MidlineLeft);
                Words(paper,$"厨师声望达到 {MarketStorage.Minimum(stage)}{term}　保留原货架和摆位",
                    69,186,644,56,22,Maroon,TextAlignmentOptions.MidlineLeft);
                string storage=stage==5?"通电后全部 14 架可隔夜冷藏，不另收费。":"本次扩建为常温储藏。";
                Words(paper,storage+"\n回厨房后，从交接台下的食品仓取货。",69,247,644,90,23,Ink,TextAlignmentOptions.MidlineLeft);
            }
            else if(action==MarketService.Direct)
            {
                Words(paper,"合成肉砖　每天 4 块 × 7 天　共 560 ₵",69,128,644,62,25,Ink,TextAlignmentOptions.MidlineLeft);
                Words(paper,"今天预付 300 ₵，余款 260 ₵ 随到随结。",69,195,644,54,24,Maroon,TextAlignmentOptions.MidlineLeft);
                Words(paper,"明早起送货，不占协会额度。预付款逐批抵扣，终止时退还未抵扣部分。",69,252,644,88,23,Ink,TextAlignmentOptions.MidlineLeft);
            }
            else Words(paper,Details(action),69,128,644,204,24,Ink,TextAlignmentOptions.MidlineLeft);
            Fill(paper,69,349,644,2,Faded);
            if(plan==null && action==MarketService.Join && !buyer.Invite)reason="请先向上层区进口食品商人购买商品，取得推荐函。";
            Words(paper,plan==null?reason:$"办理后余 {buyer.Cash-plan.Debit} ₵",68,358,646,64,
                23,plan==null?Maroon:Ink,TextAlignmentOptions.MidlineLeft);
            Key(paper,"返回",70,431,234,66,Back,Tin,23);
            Key(paper,"确认办理",328,431,384,66,plan!=null?()=>Service(action):null,Moss,24);
        }
        private void DrawCancellation(MarketParcel cancel)
        {
            var lines=book.Pending.Where(p=>cancel.Direct?p.Direct:p.Id==cancel.Id).ToArray();
            int units=lines.Sum(p=>p.Units);
            int refund=lines.Sum(p=>p.Paid);
            string scope=cancel.Direct?"终止余下全部直供":"取消本批订单";
            var g=cancel.Product();
            PackPreview(g.Item,1,g.Name+"　·　未交货 "+units+" 件");
            var paper=Contract(scope,cancel.Direct?"合成厂直供":"第 "+cancel.Day+" 天到货");
            Words(paper,$"{g.Name}　共 {lines.Length} 批，{units} 件",68,132,646,66,25,Ink,TextAlignmentOptions.MidlineLeft);
            Words(paper,$"退还未交货款 {refund} ₵",68,211,646,54,25,Maroon,TextAlignmentOptions.MidlineLeft);
            Words(paper,"已交付批次不变。上周额度不能转入本周。",68,277,646,64,22,Ink,TextAlignmentOptions.MidlineLeft);
            Key(paper,"保留订单",70,431,234,66,Back,Tin);
            Key(paper,scope,328,431,384,66,CancelOrder,Rust);
        }
    }
}
#endif
