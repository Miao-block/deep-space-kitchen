#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string ColdTrayId="cooking_cold_tray";
    private static GameItem MakeColdTray()
    {
        var item=MakeTool(ColdTrayId,"冷拼托盘","右格放空盘装菜，放冷盘可原盘换位。调味格也能放调好的油醋汁。").SetValue(32);
        item.SetStack(1);
        item.SetContentWindow(CookingUi.ColdWindow(item,new ColdTray(item)));
        return item;
    }

    // The standalone tray harness has no native liquid container or receiver.
    static partial void PlateIntake(int n,GameItem item,ref bool take);
    static partial void RecoveredNoodles(GameItem item,ref bool take);
    static partial void PourDressing(GameItem bowl,Pan pan,ref Action? undo);
    static partial void TopOff(GameItem source,GameItem plate,ref bool changed);
    static partial void ReplatePudding(GameSlotInventory[] cells,ref FinishedPortion portion,ref Action<GameItem>? carry);
    internal sealed class ColdTray
    {
        private readonly GameItem owner;
        internal readonly GameSlotInventory[] Cells;
        private bool busy;
        private GameItem? returning;
        internal ColdTray(GameItem owner)
        {
            this.owner=owner;
            Cells=Enumerable.Range(0,8).Select(Slot).ToArray();
        }
        private static bool Fits(int n,GameItem item)
        {
            if(n>=6)
            {
                bool take=n==7?item.identifier==PlateId:
                    IsSeasoning(item) && (!IsSpicePack(item.identifier)||SpiceLeft(item)>0);
                if(!take)PlateIntake(n,item,ref take);
                return take;
            }
            if(!PearShipment.AllowsCut(item))return false;
            if(IsFinishedFood(item))return ReadProcessableMeal(item)!=null;
            if(item.identifier is "cooking_pectin_jam" or "cooking_space_yogurt")
                return item.contentWindow==null && !item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) &&
                    !item.IsTag(PulpTag) && FreshForKitchen(item);
            if(item.identifier==DoughPieceKey)
            {
                bool cooked=false;
                RecoveredNoodles(item,ref cooked);
                return cooked;
            }
            return !item.IsTag(PulpTag) && DryHeatFood(item);
        }
        private GameSlotInventory Slot(int n)
        {
            var slot=new GameSlotInventory(2,2,false,false){identifier=ModEntry.Id+".cold."+n};
            bool Accept(GameItem item)=>ReferenceEquals(item,slot.childItem) ||
                (slot.childItem==null && (ReferenceEquals(returning,item) ||
                    (!busy && !ReferenceEquals(owner,item) && Fits(n,item) &&
                     (n>=6||!HasPlate) &&
                     (n!=7||item.identifier==PlateId||ClearBoard))));
            slot.mayInventoryAddItemFunc=(i,_)=>Accept(i);
            slot.maxSlotAddItemFunc=(i,_,_)=>Accept(i)?1:0;
            slot.maxSlotAmountItemFunc=(_,_,_)=>1;
            return slot;
        }
        internal bool HasPlate=>Cells[7].childItem?.identifier==PlatedFoodId;
        internal bool ClearBoard
        {
            get { for(int i=0;i<6;i++)if(Cells[i].childItem!=null)return false;return true; }
        }
        internal bool Ready=>!busy && GeneralHelper.IsItemEffectivelyOwned(owner) &&
            (HasPlate ? ClearBoard && Cells[6].childItem!=null : Cells[7].childItem?.identifier==PlateId && !ClearBoard);
        internal string Serve()
        {
            if(!Ready || ItemMouseDragHandler.current?.IsDraggingItem==true)return "请检查食材和空盘";
            busy=true;
            var taken=new List<(GameSlotInventory slot, GameItem item)>();
            var placed=new List<GameItem>();
            bool committed=false;
            Action? undo=null;
            bool chilled=false, full=false;
            try
            {
                if(HasPlate)
                {
                    bool changed=false;
                    TopOff(Cells[6].childItem!,Cells[7].childItem!,ref changed);
                    return changed?"":"这份调味不能再加";
                }
                var pan=new Pan(PanKind.StewPot);
                var layout=new string[6];
                var artwork=new string[6];
                var day=StoreStation.GetDayCounter();
                GameItem? spice=null;
                string dressing="plain";
                for(int n=0;n<8;n++)
                {
                    if(Cells[n].childItem is not {} item)continue;
                    if(n<6&&!PearShipment.AllowsCut(item))return "酸梨已过鲜切期，建议压汁";
                    if(!ReferenceEquals(item.parentInventory,Cells[n])||item.unitCount!=1||!GrillReady(item)||!Fits(n,item))
                        return "请检查锁定和食材状态";
                    if(n==7)continue;
                    if(n==6)
                    {
                        if(!IsSeasoning(item))
                        {
                            PourDressing(item,pan,ref undo);
                            if(undo==null)return "请检查碗中油醋汁";
                            dressing="drizzle";
                            continue;
                        }
                        if(AddSeasoning(pan,item)==null)return "调味失败";
                        dressing=item.identifier switch
                        {
                            "cooking_vinegar" or "cooking_soy"=>"drizzle",
                            "cooking_hot_grain_powder"=>"sprinkle",
                            _=>"plain"
                        };
                        if(IsSpicePack(item.identifier)&&SpiceLeft(item)>1)spice=item;
                        continue;
                    }
                    var piece=IsFinishedFood(item)?
                        pan.AddFinishedPortion(ReadProcessableMeal(item)!,coldAssembly:true):TryLoadFood(pan,item);
                    if(piece==null)return "这份食材无法组合";
                    day=Math.Min(day,FoodOriginDay(item));
                    layout[n]=piece.Name;
                    var cut=piece.IsPrepared || item.IsTag(RecoveredTag) ? piece.Cut : ReadCut(item);
                    artwork[n]=ColdPlateArt.Cell(item.identifier,piece,cut);
                    if(item.identifier=="cooking_tube_onion" && cut!=CutLevel.Whole)
                        artwork[n]="xG"+artwork[n][2];
                }
                var plate=Cells[7].childItem!;
                double plateCelsius=NativeLiquidTemperature(plate);
                var portion=pan.FinishCold(layout,plateCelsius,artwork,out chilled);
                if(portion==null)return "请检查冷盘";
                portion=TouchPlate(portion,plateCelsius);
                portion.ColdDressing=dressing;
                Action<GameItem>? carry=null;
                ReplatePudding(Cells,ref portion,ref carry);
                full=portion.PlateCelsius is >10 and <=26 && portion.ColdLayout is {Length:6} cells &&
                    cells.All(x=>!string.IsNullOrEmpty(x));
                foreach(var cell in Cells)
                {
                    if(cell.childItem is not {} item || ReferenceEquals(item,spice) ||
                        undo!=null&&ReferenceEquals(cell,Cells[6]))continue;
                    if(!cell.Expel(item))return "食材无法取出";
                    taken.Add((cell,item));
                }
                foreach(var (cell,item) in taken)
                {
                    if(item.identifier is not (PlateId or PlatedFoodId))continue;
                    var product=ModHelper.SpawnItem(item.identifier==PlateId?PlatedFoodId:PlateId);
                    if(product==null)return "无法退盘";
                    placed.Add(product);
                    ModHelper.SetItemOwnerShip(product,true);
                    if(item.identifier==PlateId)
                    {
                        WriteServing(product,portion,false,day);
                        carry?.Invoke(product);
                    }
                    returning=product;
                    if(!MoveItem(product,cell))return "没有出餐空间";
                }
                if(spice!=null)MarkSpice(spice,SpicePrice(spice),SpiceLeft(spice)-1);
                committed=true;
                foreach(var (_,item) in taken)item.Destroy();
            }
            catch(Exception ex){Debug.LogWarning("[ColdTray] "+ex.Message);return "请核对托盘";}
            finally
            {
                returning=null;
                busy=false;
                if(!committed)
                {
                    undo?.Invoke();
                    foreach(var p in placed){p.parentInventory?.Expel(p);p.Destroy();}
                    foreach(var (cell,item) in taken)
                        if(!cell.UncheckedAccept(item))throw new InvalidOperationException("冷盘材料无法退回");
                }
            }
            if(chilled)EquipmentComment("cold_chilled");
            else if(full)EquipmentComment("cold_full");
            return "";
        }
    }
}

#endif
