namespace ProbablyStolenCooking.Core;

// No reference to native objects, no historical receipt tree. The live graph
// owns delivered items. Only unfulfilled lines and two quota periods persist.
public sealed class MarketParcel
{
    public int Id, Day, Units, Cost, Paid;
    public string Code="";
    public bool Direct;
    public MarketParcel Copy()=>(MarketParcel)MemberwiseClone();
    public MarketGood Product()=>MarketCatalog.Find(Code) ?? throw new InvalidOperationException("未知货号");
    public int Week=>(Day-1)/7;
}

public sealed class MarketLedger
{
    public int Version=1, Revision, Week, Serial, Storage, BackDays, BackVisit, RouteDay;
    public string Run="";
    public bool Registered,UpperMember;
    public MarketRoute Route;
    public List<MarketParcel> Pending=new();
    public Dictionary<string,int> Current=new(),Next=new();

    public MarketLedger Copy()
    {
        var ret=(MarketLedger)MemberwiseClone();
        ret.Current=new Dictionary<string,int>(Current);
        ret.Next=new Dictionary<string,int>(Next);
        ret.Pending=Pending.Select(p=>p.Copy()).ToList();
        return ret;
    }

    internal void Advance(int week)
    {
        if (week==Week) return;
        if (week<Week) throw new InvalidOperationException("供货周期早于台账");
        Current=week==Week+1 ? Next : new Dictionary<string,int>();
        Next=new Dictionary<string,int>(); Week=week;
    }
    private Dictionary<string,int>? Period(int week)=>week==Week?Current:week==Week+1?Next:null;
    public int Used(int week,MarketPlace place)
    {
        var counts=Period(week);
        if (counts==null) return 0;
        int total=0;
        foreach(var entry in counts)
            if (MarketCatalog.Find(entry.Key)?.Place==place) total+=entry.Value;
        return total;
    }
    public int Used(int week,MarketGood item)=>Period(week)?.GetValueOrDefault(item.Code)??0;
    internal void Book(int week,MarketGood good,int n)
    {
        var counts=Period(week);
        if (counts==null) throw new InvalidOperationException("未知供货周期");
        int next=counts.GetValueOrDefault(good.Code)+n;
        if (next<0 || next>good.Limit) throw new InvalidOperationException("货批数量有误");
        if (next==0) counts.Remove(good.Code); else counts[good.Code]=next;
    }

    public int Incoming(string item)=>Pending.Where(x=>x.Product().Item==item).Sum(x=>x.Units);
    public bool Valid(string run,int day)
    {
        if (Version!=1 || string.IsNullOrWhiteSpace(run) || Run!=run || day<=0 || day>10000000 ||
            Week<0 || Week>(day-1)/7 || Revision<0 || Revision>=int.MaxValue-1 ||
            Serial<0 || Serial>=int.MaxValue-512 || Storage is <0 or >5 ||
            BackDays<0 || BackDays>day || BackVisit<BackDays || BackVisit>day ||
            RouteDay<0 || RouteDay>day || Route is <MarketRoute.Off or >MarketRoute.TopUp ||
            Pending==null || Pending.Count>MarketCatalog.MaxLines ||
            !Counts(Current) || !Counts(Next)) return false;
        var seen=new HashSet<int>();
        var locked=new Dictionary<(int,string),int>();
        int pieces=0;
        foreach(var p in Pending)
        {
            if (p==null || p.Id<=0 || p.Id>Serial || !seen.Add(p.Id) || p.Day<1 || p.Day>day+7 ||
                p.Units is <1 or >MarketCatalog.MaxUnits || p.Cost<=0 || p.Paid<0 || p.Paid>p.Cost ||
                MarketCatalog.Find(p.Code) is not { } offer || p.Week>Week+1) return false;
            pieces+=p.Units;
            if (p.Direct)
            {
                if (p.Code!="gm" || p.Units!=4 || p.Cost!=4*MarketCatalog.DirectPrice) return false;
                continue;
            }
            int lots=p.Units/offer.Units;
            if (p.Units%offer.Units!=0 || p.Units>offer.Limit || p.Cost!=p.Paid ||
                p.Cost%lots!=0 || p.Cost/lots<1 || p.Cost/lots>offer.Price*2) return false;
            if (p.Week>=Week)
            {
                var key=(p.Week,p.Code);
                int qty=locked.GetValueOrDefault(key)+p.Units;
                if (qty>Used(p.Week,offer)) return false;
                locked[key]=qty;
            }
        }
        return pieces<=MarketCatalog.MaxUnits;

        static bool Counts(Dictionary<string,int>? stock)=>stock!=null &&
            stock.Count<=MarketCatalog.Goods.Count && stock.All(kv=>
                MarketCatalog.Find(kv.Key) is { } row && kv.Value>0 && kv.Value<=row.Limit);
    }
}

public readonly struct MarketLine
{
    public readonly string Code;
    public readonly int Lots, Price;
    public MarketLine(string code,int lots,int price) {Code=code;Lots=lots;Price=price;}
}

// One immutable proposal against the exact ledger instance observed at checkout.
// The adapter verifies the instance, day, revision, raw save value and native cash
// again before giving the player an object or accepting payment.
public sealed class MarketPlan
{
    public readonly MarketLedger Before,After;
    public readonly MarketBuyer Buyer;
    public readonly IReadOnlyList<MarketParcel> Goods;
    public readonly int Debit;
    public readonly string Message;
    internal MarketPlan(MarketLedger before,MarketLedger after,MarketBuyer who,
        List<MarketParcel> goods,int debit,string message)
    {
        Before=before; After=after; Buyer=who; Goods=goods.AsReadOnly(); Debit=debit; Message=message;
        after.Revision++;
    }
    public bool Matches(MarketLedger live,MarketBuyer now)=>
        ReferenceEquals(live,Before) && After.Revision==live.Revision+1 &&
        Buyer.Equals(now) && (long)now.Cash-Debit is >=0 and <=int.MaxValue;
}

public static class MarketOrders
{
    private static bool Prepare(MarketLedger book,MarketBuyer who,out MarketLedger next)
    {
        next=book;
        if (who.Tier<1 || !book.Valid(who.Run,who.Day)) return false;
        next=book.Copy(); next.Advance(who.Week); return true;
    }
    private static MarketPlan? Plan(MarketLedger old,MarketLedger next,MarketBuyer who,
        List<MarketParcel> goods,int amount,string message,ref string reason)
    {
        if ((long)who.Cash-amount is <0 or >int.MaxValue)
        { reason="现款不足或超出限额，订单未变。";return null; }
        if (!next.Valid(who.Run,who.Day))
        { reason="待领批次已满或账目不符，请先核对。";return null; }
        reason="";
        return new MarketPlan(old,next,who,goods,amount,message);
    }

    public static MarketPlan? Checkout(MarketLedger book,MarketBuyer who,IReadOnlyList<MarketLine> lines,
        MarketDelivery mode,out string reason)
    {
        reason="当前不能结单。";
        if (!Prepare(book,who,out var next) || lines==null || lines.Count>MarketCatalog.MaxLines ||
            mode is <MarketDelivery.Carry or >MarketDelivery.Tomorrow) return null;
        if (lines.Count==0) { reason="筐里还没放东西。";return null; }
        bool later=mode==MarketDelivery.Tomorrow;
        if (later && !MarketCatalog.CanReserve(who,book))
        { reason="协会登记后，厨师声望达到 40 可预约明日批次。";return null; }
        int due=who.Day+(later?1:0), week=(due-1)/7;
        int total=0,units=0;
        var packed=new List<MarketParcel>();
        foreach (var line in lines)
        {
            var good=MarketCatalog.Find(line.Code);
            if (good==null || line.Lots is <1 or >MarketCatalog.MaxUnits ||
                line.Price!=MarketCatalog.UnitPrice(good,who,next))
            { reason="报价或身份有变，请重新挑货。";return null; }
            if (later && good.Place==MarketPlace.Back)
            { reason="接头人只交现货，请将这批单独带走。";return null; }
            if (line.Lots>MarketCatalog.Remaining(good,who,next,week))
            { reason=good.Name+" 数量不足或资格有变，未扣款。";return null; }
            int count=line.Lots*good.Units;
            units+=count;
            if (units>MarketCatalog.MaxUnits) { reason="单次最多带走 256 件，请分批购买。";return null; }
            int amount=line.Lots*line.Price;
            var parcel=new MarketParcel { Id=++next.Serial,Day=due,Code=line.Code,Units=count,
                Cost=amount,Paid=amount };
            next.Book(week,good,count);
            if (later) next.Pending.Add(parcel); else packed.Add(parcel);
            total+=amount;
            if (good.Place==MarketPlace.Back && next.BackVisit!=who.Day)
            { next.BackVisit=who.Day;next.BackDays++; }
        }
        string status=later?$"已订 {units} 件，明晨送达。":$"已收货 {units} 件。";
        return Plan(book,next,who,packed,total,status,ref reason);
    }

    public static MarketPlan? Service(MarketLedger book,MarketBuyer who,MarketService action,out string reason)
    {
        reason="当前资格或合同不允许这项操作。";
        if (!Prepare(book,who,out var next)) return null;
        int cost=0; string label;
        switch(action)
        {
            case MarketService.Register:
                if (book.Registered || who.Chef<0) {reason="厨师声望到 0 可凭证登记。";return null;}
                next.Registered=true;label="商户已登记。";break;
            case MarketService.Join:
                if (book.UpperMember || !who.Invite) return null;
                cost=MarketCatalog.RegistrationFee;
                next.UpperMember=true;label="已办上城区会员，入会费只收一次。";break;
            case MarketService.Expand:
                int stage=book.Storage+1;
                if (stage>5 || who.Chef<MarketStorage.Minimum(stage) ||
                    stage>=4 && !book.Registered) return null;
                next.Storage=stage; cost=MarketStorage.Price(stage);
                label=$"{MarketStorage.Label(stage)} 可用，共 {MarketStorage.Capacity(stage)} 格。";break;
            case MarketService.Direct:
                if (!MarketCatalog.CanContract(who,book) || book.Pending.Any(x=>x.Direct) ||
                    book.Route!=MarketRoute.Off) return null;
                int advance=cost=MarketCatalog.Deposit;
                for(int i=1;i<=7;i++)
                {
                    int price=MarketCatalog.DirectPrice*4, credit=Math.Min(advance,price);
                    next.Pending.Add(new MarketParcel { Id=++next.Serial,Day=who.Day+i,Code="gm",Units=4,
                        Cost=price,Paid=credit,Direct=true });
                    advance-=credit;
                }
                label="合成厂直供已签。明日起七天各四块，预付 300 抵款，另付 260。";break;
            case MarketService.Stop:
                if (book.Route==MarketRoute.Off) return null;
                next.Route=MarketRoute.Off; label="已暂停日配。";break;
            case MarketService.Daily:
            case MarketService.TopUp:
                if (!MarketCatalog.CanContract(who,book) || book.Pending.Any(x=>x.Direct))return null;
                next.Route=action==MarketService.Daily?MarketRoute.Daily:MarketRoute.TopUp;
                if (next.Route==book.Route) return null;
                next.RouteDay=who.Day;
                label=next.Route==MarketRoute.Daily?"明起每天四块。":"明起按可用库存补到四块。";break;
            default:return null;
        }
        return Plan(book,next,who,new(),cost,label,ref reason);
    }

    public static MarketPlan? Receive(MarketLedger book,MarketBuyer who,int id,out string reason)
    {
        reason="找不到到期的货。";
        if (!Prepare(book,who,out var next) ||
            next.Pending.Find(x=>x.Id==id) is not { } due || due.Day>who.Day) return null;
        int amount=due.Cost-due.Paid;
        next.Pending.Remove(due);
        return Plan(book,next,who,new(){due},amount,$"已领 {due.Product().Name} × {due.Units}。",ref reason);
    }

    public static MarketPlan? Cancel(MarketLedger book,MarketBuyer who,int id,out string reason)
    {
        reason="订单已处理。";
        if (!Prepare(book,who,out var next) ||
            next.Pending.Find(x=>x.Id==id) is not { } line) return null;
        int credit=0;
        foreach (var p in next.Pending.Where(x=>line.Direct?x.Direct:x.Id==id).ToArray())
        {
            if (!p.Direct && p.Week>=next.Week) next.Book(p.Week,p.Product(),-p.Units);
            credit+=p.Paid; next.Pending.Remove(p);
        }
        return Plan(book,next,who,new(),-credit,$"未交货部分退还 {credit}。",ref reason);
    }

    public static MarketPlan? Supply(MarketLedger book,MarketBuyer who,int onHand,out string reason)
    {
        reason="今日没有新的日配。";
        if (!Prepare(book,who,out var next) || onHand<0 || book.Route==MarketRoute.Off ||
            book.RouteDay>=who.Day || !MarketCatalog.CanContract(who,book))return null;
        int count=book.Route==MarketRoute.Daily?4:Math.Max(0,4-Math.Min(4,onHand)-book.Incoming(MarketCatalog.Meat));
        next.RouteDay=who.Day;
        List<MarketParcel> goods=new();
        if (count>0)
        {
            var meat=MarketCatalog.Find("gm")!;
            // The delivery contract permits loose units, unlike the shop cases.
            if (MarketCatalog.Terms(MarketPlace.Guild,who,book).Allowance-book.Used(who.Week,MarketPlace.Guild)<count ||
                meat.Limit-book.Used(who.Week,meat)<count)
            { reason="本周协会额度不足。";return null; }
            next.Book(who.Week,meat,count);
            goods.Add(new MarketParcel { Id=++next.Serial,Day=who.Day,Code=meat.Code,
                Units=count,Cost=count*MarketCatalog.DirectPrice,Paid=count*MarketCatalog.DirectPrice });
        }
        return Plan(book,next,who,goods,count*MarketCatalog.DirectPrice,
            count==0?"库存已够，今天不补。":$"日配已到，肉砖 × {count}。",ref reason);
    }
}
