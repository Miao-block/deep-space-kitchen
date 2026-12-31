#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    // A basket is an uncommitted quote. Only the durable ledger can create
    // goods, advance a counter or take payment. Closing discards the quote.
    private sealed partial class MarketScreen
    {
        private readonly StoreDoor door;
        private readonly PlayerStore store;
        private readonly string run;
        private readonly int day;
        private readonly PlayerStore.StoreState phase;
        private MarketLedger book;
        private MarketBuyer buyer;
        private readonly List<MarketLine> basket=new();
        private readonly Dictionary<string,int> stock=new();
        private MarketPlace view;
        private MarketDelivery delivery;
        private int page,basketPage,ticketPage,taps,drawSerial;
        private float lastKnock;
        private bool choice,office,receipt,passage;
        private MarketService? offer;
        private int cancelId;
        private string note;
        private RectTransform? panel,body;
        private GameObject? ghost;
        private TMP_Text? detail;
        private bool busy;
        private int lastPayFrame=-1;
        private readonly Dictionary<MarketPlace,Texture2D> scenes=new();

        internal MarketScreen(StoreDoor origin,PlayerStore shop,MarketLedger state)
        {
            door=origin;store=shop;book=state;run=shop.runID;
            day=StoreStation.GetDayCounter();phase=shop.storeState;buyer=Shopper(shop);
            choice=phase==PlayerStore.StoreState.CLOSED && shop.isAfterhoursIntroduced && shop.visitLeftTonight>0;
            note=marketNotice;
        }
        internal bool Current=>ReferenceEquals(shopping,this) && ReferenceEquals(owner,store) &&
            store.runID==run && StoreStation.GetDayCounter()==day && store.storeState==phase &&
            ReferenceEquals(book,market) && root!=null && door!=null;
        private bool Accept(int serial)=>serial==drawSerial && Current && !busy && !receiving &&
            panel!=null && panel.gameObject.activeInHierarchy && Application.isFocused && MarketDoorReady();
        internal void Open()
        {
            panel=Box("食品集散层",root!,0,0,1920,1080);
            panel.gameObject.AddComponent<StoreUI>().identifier="";
            Fill(panel,-1920,-1080,5760,3240,Ink,true);
            ScanInventory();
            if(!choice && TutorialUIManager.Instance!=null)TutorialUIManager.Instance.OnStoreDoorClicked();
            Redraw();
        }
        internal void Dispose()
        {
            if(panel!=null)
            {
                panel.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(panel.gameObject);
                panel=null;
            }
            // The loader owns these textures across visits and save slots.
            scenes.Clear();
            foreach(var part in fittings.Values)UnityEngine.Object.Destroy(part);
            fittings.Clear();refresh.Clear();updateRows.Clear();
            basket.Clear();stock.Clear();
        }
        internal void Back()
        {
            if(busy || receiving)return;
            if(ghost!=null){ForgetGhost();return;}
            if(offer!=null || cancelId!=0){offer=null;cancelId=0;Redraw();return;}
            if(office || receipt){office=receipt=false;note="";Redraw();return;}
            if(view==MarketPlace.Back){Jump(MarketPlace.Lower);return;}
            CloseMarket();
        }
        internal void ReadKeys()
        {
            if(repeatGuard!=null && Time.unscaledTime>=guardUntil)
            {ClearObject(repeatGuard);repeatGuard=null;}
            // EmporiumEntry.Update may precede the UI module on release.
            if(ghost!=null && (!Application.isFocused || !KitchenInput.LeftKey && !KitchenInput.GetMouseButtonUp(0)))ForgetGhost();
            if(choice || office || receipt || view==MarketPlace.Back || ghost!=null || !Accept(drawSerial) ||
                StoreUIManager.IsAnyTyping() || KeyBindHelper.SuppressHotkeys || KitchenInput.GestureInProgress ||
                Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ||
                Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))return;
            bool left=Input.GetKeyDown(KeyCode.A),right=Input.GetKeyDown(KeyCode.D);
            if(left==right || KeyBindHelper.Bindings.Any(b=>KeyBindHelper.Get(b.id)==(left?KeyCode.A:KeyCode.D)))return;
            if(left && view!=MarketPlace.Guild)Jump(view==MarketPlace.Upper?MarketPlace.Lower:MarketPlace.Guild);
            if(right && view!=MarketPlace.Upper)Jump(view==MarketPlace.Guild?MarketPlace.Lower:MarketPlace.Upper);
        }
        private void Jump(MarketPlace destination)
        {
            if(destination==MarketPlace.Back && (!passage || !buyer.Contact))return;
            if(choice && TutorialUIManager.Instance!=null)TutorialUIManager.Instance.OnStoreDoorClicked();
            if(destination!=view)page=0;
            taps=0; view=destination;office=receipt=choice=false;offer=null;cancelId=0;
            note="";Redraw();
        }
        private void Knock()
        {
            if(!buyer.Contact){Say("维修通道上着锁。和黑市供货商做成一笔生意，再来找接头人。");return;}
            if(!passage)
            {
                float now=Time.unscaledTime;
                if(taps==2 && now-lastKnock<.55f){Say("先停一拍。");return;}
                lastKnock=now;
                if(++taps<5)
                {
                    Say(taps==2?"咚，咚。停一拍，再敲三下。":taps==1?"咚。再敲一下。":"再敲 "+(5-taps)+" 下。");
                    return;
                }
                passage=true;
            }
            Jump(MarketPlace.Back);
        }
        private void ScanInventory()
        {
            stock.Clear();
            var seen=new HashSet<int>();
            var scene=EmporiumEntry.Instance;
            foreach(var item in scene.GetAllItems())
                if(item?.identifier!=null && item.uniqueId>0 && seen.Add(item.uniqueId) &&
                   GeneralHelper.IsItemEffectivelyOwned(item) && !ReferenceEquals(item.parentInventory,scene.soldElement))
                    stock[item.identifier]=stock.GetValueOrDefault(item.identifier)+item.unitCount;
        }
        private int Period=>(day-1+(delivery==MarketDelivery.Tomorrow?1:0))/7;
        private int Lots(MarketGood good)=>basket.Find(line=>line.Code==good.Code).Lots;
        private int Held(MarketPlace place)=>basket.Sum(l=>MarketCatalog.Find(l.Code) is { } g && g.Place==place?
            l.Lots*g.Units:0);
        private int Pieces=>basket.Sum(l=>l.Lots*MarketCatalog.Find(l.Code)!.Units);
        private int Charge=>basket.Sum(l=>l.Lots*l.Price);
        private int Left(MarketGood g)
        {
            int room=MarketCatalog.Terms(g.Place,buyer,book).Allowance-book.Used(Period,g.Place)-Held(g.Place);
            int sku=g.Limit-book.Used(Period,g)-Lots(g)*g.Units;
            int left=Math.Min(Math.Min(room,sku),MarketCatalog.MaxUnits-Pieces);
            if(MarketCatalog.Remaining(g,buyer,book,Period)==0 ||
                delivery==MarketDelivery.Tomorrow && g.Place==MarketPlace.Back)return 0;
            return Math.Max(0,left/g.Units);
        }
        private void Adjust(MarketGood g,int delta)
        {
            if(office || receipt)return;
            int available=Left(g);
            if(delta>0 && available==0)
            {
                Say(delivery==MarketDelivery.Tomorrow && g.Place==MarketPlace.Back?
                    "维修通道只交现货。":Restriction(g));
                return;
            }
            var index=basket.FindIndex(l=>l.Code==g.Code);
            if(index<0 && delta<0){Say("筐里没有"+g.Name+"。");return;}
            if(index<0 && basket.Count==MarketCatalog.MaxLines)
            { Say("一次最多核对 32 种货，请分批购买。");return; }
            int n=Lots(g)+Math.Min(delta,available);
            int previous=basketPage;
            if(n<=0){if(index>=0)basket.RemoveAt(index);}
            else
            {
                var line=new MarketLine(g.Code,n,MarketCatalog.UnitPrice(g,buyer,book));
                if(index<0){basket.Add(line);basketPage=(basket.Count-1)/BasketSize;}
                else {basket[index]=line;basketPage=index/BasketSize;}
            }
            note="";RefreshCart(index<0 || n<=0 || basketPage!=previous);
        }
        private string Restriction(MarketGood g)
        {
            if(g.Place==MarketPlace.Back && delivery==MarketDelivery.Tomorrow)return "维修通道只交现货。";
            if(g.Place==MarketPlace.Upper && !buyer.Invite && !book.UpperMember)
                return "先向上层区进口食品商人买货，收下推荐函后再来。";
            if(g.Place==MarketPlace.Guild && !book.Registered)return "厨师声望达到 0 后，到协会窗口登记。";
            if(g.Place==MarketPlace.Guild && buyer.Chef<g.Minimum)return "厨师声望达到 "+g.Minimum+" 可买。";
            if(g.Place==MarketPlace.Back && MarketCatalog.UndergroundRank(buyer,book)<g.Minimum)
                return "先与接头人多做几天生意，提高黑市关系。";
            if(Pieces+g.Units>MarketCatalog.MaxUnits)return "单次最多带 256 件，请分批买。";
            if(book.Used(Period,g)+Lots(g)*g.Units>=g.Limit)return "本批已售完，下一供货周再来。";
            return $"{(Period==buyer.Week?"本周":"下周")}该区剩 {Balance(g.Place)} 件额度，装不下一整份。";
        }

        private bool Pay(MarketPlan? plan,string reason,bool carry=false)
        {
            if(plan==null){Say(reason);return false;}
            if(lastPayFrame==Time.frameCount || !Accept(drawSerial) || !ReferenceEquals(plan.Before,book) ||
                !plan.Buyer.Equals(buyer) || !MarketDoorReady())
            {Say("本次报价已变化，请回到店内后重新进场。");return false;}
            lastPayFrame=Time.frameCount;
            busy=true;
            try
            {
                if(!SettleMarket(plan,carry,out reason)){Say(reason);return false;}
                book=plan.After;buyer=Shopper(store);
                string amount=plan.Debit>0?"实付 "+plan.Debit+" ₵。":"";
                note=reason+amount;
                marketNotice=note;
                ScanInventory();return true;
            }
            finally{busy=false;}
        }
        private void Checkout()
        {
            if(!receipt || basket.Any(l=>!MarketAvailable(MarketCatalog.Find(l.Code)!)))
            {Say("货源已变，不能结账。");return;}
            var plan=MarketOrders.Checkout(book,buyer,basket,delivery,out string why);
            if(!Pay(plan,why,delivery==MarketDelivery.Carry))return;
            basket.Clear();basketPage=0;receipt=false;delivery=MarketDelivery.Carry;Redraw();
        }
        private void Service(MarketService action)
        {
            if(offer!=action)return;
            var plan=MarketOrders.Service(book,buyer,action,out var why);
            if(!Pay(plan,why))return;
            offer=null;
            for(int i=0;i<basket.Count;i++)
            {
                var line=basket[i];
                var product=MarketCatalog.Find(line.Code)!;
                basket[i]=new MarketLine(line.Code,line.Lots,MarketCatalog.UnitPrice(product,buyer,book));
            }
            Redraw();
        }
        private void Receive(int id)
        {
            var plan=MarketOrders.Receive(book,buyer,id,out var why);
            if(Pay(plan,why))Redraw();
        }
        private void RetryRoute()
        {
            var plan=MarketOrders.Supply(book,buyer,MarketOnHand(MarketCatalog.Meat),out var why);
            if(Pay(plan,why))Redraw();
        }
        private void CancelOrder()
        {
            var plan=MarketOrders.Cancel(book,buyer,cancelId,out var why);
            if(Pay(plan,why)){cancelId=0;Redraw();}
        }
        private void Say(string message)
        {
            note=message;
            if(detail!=null)detail.text=message;
        }
    }
}
#endif
