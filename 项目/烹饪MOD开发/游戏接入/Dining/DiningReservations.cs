#if COOKING_DINER && COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using ProbablyStolenCooking.Dining;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string ReservationBookKey=ModEntry.Id+".dinner.book.v1";
    private const int DinnerSampleDays=CharterRule.SampleDays;
    private static readonly string[] NamedDiners={"shift","joint","porter","lift","beam","hydro","critic","nurse"};

    private sealed class ReservationBook
    {
        public DiningSchedule Schedule {get;set;}=new();
        public int LastOffer {get;set;}
        public string Friend {get;set;}="";
        public int Introduction {get;set;}
        public int SampleDay {get;set;}
        public int SampleScore {get;set;}
        public int SampleItem {get;set;}
        public string SampleBuyer {get;set;}="";
    }

    private static bool DinnerOwner(PlayerStore? store,int day)=>
        store!=null&&PlayerStore.HasInstance&&ReferenceEquals(store,PlayerStore.Instance)&&
        !string.IsNullOrWhiteSpace(store.runID)&&day>0&&day==StoreStation.GetDayCounter();

    private static ReservationBook? ReadReservations(PlayerStore shop)
    {
        if(!shop.ModData().TryGetValue(ReservationBookKey,out string? encoded))
            return new(){Schedule=new(){Shop=shop.runID}};
        try
        {
            var book=JsonConvert.DeserializeObject<ReservationBook>(encoded);
            if(book?.Schedule?.Orders==null||book.Schedule.Shop!=shop.runID||
                book.Schedule.Orders.Count>8||book.LastOffer<0||book.Introduction<0||book.SampleDay<0||
                book.Schedule.Orders.Any(x=>x.Value==null||!x.Value.Valid()||
                    x.Key!=x.Value.Key||x.Value.Shop!=shop.runID||x.Value.State==BookingState.Offered))return null;
            return book;
        }
        catch(JsonException){return null;}
    }

    private static void WriteReservations(PlayerStore shop,int day,ReservationBook book)
    {
        book.Schedule.Open(day);
        shop.ModData()[ReservationBookKey]=JsonConvert.SerializeObject(book);
        MenuChanges++;
    }

    // Referrals and samples are separate facts. The referring regular never
    // needs a charter, an upper-level seat or a deed to visit the first time.
    private static void DiningProof(PlayerStore shop,StoreClient guest,CounterVisit visit,GameItem item,
        int score,bool sample)
    {
        int day=visit.Day;
        if(!DinnerOwner(shop,day)||!CurrentMeal(visit,shop)||!visit.Paid.Contains(item.uniqueId)||
            visit.Table?.ReservationCurrent!=null||ReadReservations(shop) is not { } book)return;
        bool changed=false;
        if(visit.Person is { } id&&NamedDiners.Contains(id)&&
            ReadBond(shop.ModData(),id) is {CanIntroduce:true} bond&&bond.Day==day)
        {
            book.Introduction=day;
            book.Friend=id;
            changed=true;
        }
        if(sample&&score>=250&&item.uniqueId>0&&day>=book.SampleDay)
        {
            book.SampleDay=day;
            book.SampleScore=score;
            book.SampleItem=item.uniqueId;
            book.SampleBuyer=guest.identifier;
            changed=true;
        }
        if(changed)WriteReservations(shop,day,book);
    }

    private static bool HasReferral(PlayerStore shop,ReservationBook book,int day)=>
        book.Introduction>0&&book.Introduction<=day&&NamedDiners.Contains(book.Friend)&&
        ReadBond(shop.ModData(),book.Friend) is {CanIntroduce:true};

    internal static bool HasDinnerReferral(PlayerStore shop,int day)=>
        ReadReservations(shop) is { } book&&HasReferral(shop,book,day);

    private static bool InvitationValid(PlayerStore shop,ReservationBook book,int day,int due)
    {
        return shop.IsPropertyPaid&&WallPreview.KitchenTier(shop)>=3&&WallPreview.DisplayedChefTier(shop)>=3&&
            WallPreview.OpeningReputation(shop,day)>=CharterRule.Reputation&&HasReferral(shop,book,day)&&
            book.SampleDay>0&&book.SampleDay<=day&&due-book.SampleDay<DinnerSampleDays&&
            book.SampleScore>=250&&book.SampleItem>0&&!string.IsNullOrEmpty(book.SampleBuyer);
    }

    // A decision persists the exact offer. Merely looking at the notebook
    // generates no stock, spends nothing and advances no native random state.
    private static DiningBooking? NextDinnerOffer(PlayerStore shop,int day,ReservationBook book)
    {
        if(book.LastOffer>=day||day>int.MaxValue-2)return null;
        int tier=Math.Min(WallPreview.KitchenTier(shop),WallPreview.DisplayedChefTier(shop));
        int reputation=WallPreview.OpeningReputation(shop,day);
        if(tier<2||reputation<80)return null;
        var data=shop.ModData();
        var ties=NamedDiners.Select(x=>ReadBond(data,x)).Where(x=>x is {Day:>0}&&x.Day<=day).ToArray();
        bool crew=ties.Any(x=>x!.CanOrderForCrew);
        bool referral=ties.Any(x=>x!.CanIntroduce);
        var seed=VisitSeed(shop);
        // Invitations are distinct from normal seats. Keep some open evenings
        // even at the highest level. Fixed streams never perturb supply.
        int frequency=reputation>=160?80:reputation>=120?60:40;
        if(Roll(seed,day,Draw.DinnerInvitation,100)>=frequency)return null;
        var groups=new List<GroupDining>{GroupDining.Dock};
        if(crew)groups.Add(GroupDining.Repairs);
        if(reputation>=100&&(reputation>=120||ties.Any(x=>x is {Guest:"nurse",Level:>=2})))
            groups.Add(GroupDining.Hospital);
        if(tier>=3&&reputation>=120)
        {
            groups.Add(GroupDining.Security);
            if(crew)groups.Add(GroupDining.Freight);
            if(referral)groups.Add(GroupDining.Business);
        }
        bool premium=InvitationValid(shop,book,day,day+2);
        if(premium)groups.Add(GroupDining.Banquet);
        int draw=Roll(seed,day,Draw.DinnerBuyer,groups.Count+(premium?1:0));
        bool personal=draw==groups.Count;
        var kind=personal?default:groups[draw];
        int due=day+(personal||kind is GroupDining.Freight or GroupDining.Business or GroupDining.Banquet?2:1);
        if(book.Schedule.Orders.Values.Any(b=>b.Day==due))return null;
        if(personal)return book.Schedule.OfferPersonal(shop.runID,day,
            Roll(seed,day,Draw.PersonalGuest,2)==0?"fund":"museum",due,2500+Roll(seed,day,Draw.DinnerBudget,2501));
        var range=DiningBooking.Range(kind);
        int people=range.MinPeople+Roll(seed,day,Draw.DinnerSize,range.MaxPeople-range.MinPeople+1);
        // Scale the typical price with party size, with smaller variation per offer.
        int span=range.MaxTotal-range.MinTotal;
        int amount=range.MinTotal+(people-range.MinPeople)*span*3/(4*(range.MaxPeople-range.MinPeople))+
            Roll(seed,day,Draw.DinnerBudget,span/4+1);
        return book.Schedule.Offer(shop.runID,day,kind,due,people,amount);
    }

    internal static IReadOnlyList<DiningBooking> DiningOffers(PlayerStore store,int day)
    {
        if(!DinnerOwner(store,day)||ReadReservations(store) is not { } book)return Array.Empty<DiningBooking>();
        return ListDinnerOffers(store,day,book);
    }

    private static IReadOnlyList<DiningBooking> ListDinnerOffers(PlayerStore store,int day,ReservationBook book)
    {
        book.Schedule.Open(day);
        NextDinnerOffer(store,day,book);
        return book.Schedule.Orders.Values.OrderBy(order=>order.Day).ToArray();
    }

    internal static string DiningNotice(PlayerStore store,int day)
    {
        if(!DinnerOwner(store,day))return "";
        if(ReadReservations(store) is not { } book)return "预约簿无法核对，原记录已保留";
        var entries=ListDinnerOffers(store,day,book);
        return BookingSummary(entries,day);
    }

    internal static string BookingSummary(IReadOnlyList<DiningBooking> entries,int day)
    {
        var today=entries.FirstOrDefault(x=>x.Day==day&&x.State==BookingState.Accepted);
        if(today!=null)return $"今日交付 · {today.Title} {today.People} 位";
        var offer=entries.FirstOrDefault(x=>x.State==BookingState.Offered);
        if(offer!=null)return $"待答复 · 第{offer.Day}天 {offer.Title}";
        var next=entries.FirstOrDefault(x=>x.State==BookingState.Accepted);
        return next!=null?$"已接 · 第{next.Day}天 {next.Title}":"";
    }

    internal static string BookingAdvice(PlayerStore shop,int day)
    {
        if(!DinnerOwner(shop,day))return "";
        if(ReadReservations(shop) is not { } book)return "预约簿无法核对，原记录已保留";
        int cert=WallPreview.DisplayedChefTier(shop);
        int rep=WallPreview.OpeningReputation(shop,day);
        if(WallPreview.KitchenTier(shop)<2||cert<2)return "陈列二级以上厨师证，开门声望满80后有机会收到团餐。";
        if(rep<80)return $"开门声望 {rep}，满80后有机会收到团餐。";
        if(cert<3||WallPreview.KitchenTier(shop)<3||rep<120)
            return "三级证陈列、开门声望满120有机会接大单。熟客可引荐新客。";
        if(rep<CharterRule.Reputation||!shop.IsPropertyPaid)
            return $"专程客需买下店铺、开门声望满{CharterRule.Reputation}，还要熟客引荐和试菜。";
        if(!HasReferral(shop,book,day))return $"专程客还须熟客引荐，试菜要在交餐前{DinnerSampleDays}天内。";
        if(!InvitationValid(shop,book,day,day+2))return $"请让熟客实付尝过250分盘装主菜，交餐时须在{DinnerSampleDays}天内。";
        return "已具备接待专程客的条件，有邀约会在手记提醒。";
    }

    internal static string BookingSupplies(DiningBooking order)=>order.Personal?"按实付":
        order.Banquet?$"备{2*order.People}盘、{order.People}杯瓶":
        $"普通机现封{order.People*MachineDrive.StandardSealPower}kJ";

    // Called only on entering the existing Accept control. Count direct
    // player storage, not merchant shelves, sealed drinks or nested supplies.
    internal static string BookingStock(PlayerStore shop,DiningBooking order)
    {
        if(!PlayerStore.HasInstance||!ReferenceEquals(shop,PlayerStore.Instance)||shop.runID!=order.Shop||
            EmporiumEntry.Instance is not { } counter)return "";
        var grids=new List<GameGridInventory>();
        if(counter.invElement!=null)grids.Add(counter.invElement);
        if(counter.backInvinvElement!=null)grids.Add(counter.backInvinvElement);
        WallPreview.AddDinnerGrids(shop,grids);
        int plates=0,cups=0;
        long cycles=0;
        bool special=false;
        foreach(var grid in grids.Distinct())
        {
            var items=grid.childItems;
            foreach(var item in items)
            {
                if(item==null||!GeneralHelper.IsItemEffectivelyOwned(item)||ItemPinHelper.IsPinned(item))continue;
                if(item.identifier==PlateId)plates+=item.unitCount;
                else if(item.identifier==PlateRackId)plates+=GetPlateRackCount(item);
                else if(item.identifier==PackagerId&&kitchenDrives.TryGetValue(item,out var drive)&&
                    drive.Battery.childItem is { } cell&&drive.Power is >0 and var power)
                {
                    if(CurrentConverterHelper.IsCurrentConverter(cell)||HypertechBatteryHelper.IsHypertechBattery(cell))
                        special=true;
                    else if(cell.IsTag("power_source_item"))
                        cycles+=Math.Max(0,cell.ReadTagInt("power_source_item_energy"))/power;
                }
                else if(PackagingVessel(item)&&!IsDrinkBottle(item)&&WaterHelper.GetCurrentCapacityUL(item)==0)cups++;
            }
        }
        string stock=order.Personal||order.Banquet?$"空盘{plates}，空杯瓶{cups}。":"";
        return $"台面、背包和货架上，{stock}已装电池可封{cycles}份"+(special?"，另有特殊电源。":"。");
    }

    internal static string RespondDiningBooking(PlayerStore store,int day,string key,BookingState decision)
    {
        if(!DinnerOwner(store,day)||ReadReservations(store) is not { } book)return "预约记录已更换或不可读取";
        book.Schedule.Open(day);
        if(decision==BookingState.Cancelled)
        {
            if(!book.Schedule.Orders.TryGetValue(key,out var old)||old.Day<=day||!old.Cancel())return "仅可取消尚未到期的预约";
            WriteReservations(store,day,book);
            return "已取消预约，店内库存不变";
        }
        if(NextDinnerOffer(store,day,book) is not { } offer||offer.Key!=key)return "这份邀请已失效";
        if(!(decision switch
            {
                BookingState.Accepted=>offer.Accept(day),
                BookingState.Declined=>offer.Decline(),
                _=>false
            }))return "请选择接受或拒绝";
        book.LastOffer=day;
        WriteReservations(store,day,book);
        return decision==BookingState.Accepted?$"已接第{offer.Day}天预约，请自行备料":"已婉拒，无需备料";
    }
}
#endif
