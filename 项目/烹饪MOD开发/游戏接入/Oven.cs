#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Notify only after the operation owns its result. Speech failure must never
    // send the cook through a rollback or make the same food collectible twice.
    private static void EquipmentComment(string key)
    {
        if (ChemicalHelper.IsNightSimulationRunning) return;
        try { WallPreview.CameraEvent(key); }
        catch (Exception ex) { UnityEngine.Debug.LogWarning("[Kitchen camera] "+ex.Message); }
    }

    internal static partial class Oven
    {
        private const string Key=ModEntry.Id+".oven.1";
        private static PlayerStore? owner;
        private static string? raw;
        private static OvenCycle state=new();
        private static bool broken, busy;
        private static WeakReference<GameItem>? linkedCell;
        private static long inspectedCell;
        private static Pan? visible;
        private static OvenBatch batch;
        private static decimal buns;
        private static string size="";
        internal static void Release()
        {
            owner=null;
            linkedCell=null;inspectedCell=0;
            raw=null;
            state=new();
            visible=null;
            batch=default;
            buns=0;
            size="";
            broken=false;
        }
        internal static string Size {get{_=State;return size;}}
        internal static decimal Buns {get{_=State;return buns;}}
        private static void RefreshBatch(OvenCycle cycle, Pan? tray)
        {
            visible=tray;
            var prepared=tray!=null ? tray.Ingredients[0].CurrentPreparation().ToArray()
                : cycle.Plates.Count>0 ? cycle.Plates[0].Preparation : Array.Empty<CookedIngredientState>();
            batch=OvenBatch.Measure(prepared);
            // Custom dish names and the player's labels say nothing about shape.
            decimal total=prepared.All(p=>p.Dough is {PiecesPerUnit:>0})
                ? prepared.Sum(p=>p.Amount*p.Dough!.PiecesPerUnit) : 0;
            buns=prepared.All(p=>p.Dough is {Form:"包子",Filled:true})?total:0;
            size=total>0?$" ×{total:0.########}":"";
        }
        internal static OvenBatch Batch { get { _=State; return batch; } }
        internal static GrillPiece? Faces=>State.Faces;
        private static OvenCycle State
        {
            get
            {
                var current=PlayerStore.Instance;
                string? saved=null;
                if(current!=null)current.ModData().TryGetValue(Key,out saved);
                if(ReferenceEquals(current,owner)&&saved==raw)return state;
                owner=current; raw=saved;
                linkedCell=null;inspectedCell=0;
                try
                {
                    state=saved==null?new():Decode(saved);
                    RefreshBatch(state,state.Read());
                    broken=false;
                }
                catch(Exception)
                {
                    state=new();visible=null;batch=default;buns=0;size="";broken=true;
                }
                return state;
            }
        }
        private static OvenCycle Decode(string text)
        {
            var x=JsonConvert.DeserializeObject<OvenCycle>(text)??throw new ArgumentException();
            if(!x.ValidBath()||x.Plates==null||x.Plates.Count>3||x.Target is <80 or >250||x.Seconds is <5 or >300||
                x.Remaining<0||x.Remaining>x.Seconds||x.Running&&(x.Open||x.Remaining==0||x.Tray==null)||
                x.PausedAt is <0 or >300 || x.PausedAt>0&&(x.PausedAt<x.Seconds||x.Remaining!=0||x.Tray==null)||
                x.Tray!=null&&(x.Plates.Count!=0||x.Read()?.Ingredients.Count!=1))throw new ArgumentException();
            foreach(var plate in x.Plates)FinishedPortion.RestoreState(plate);
            if(x.Faces is {} faces && (x.Tray==null||!Valid(faces.A)||!Valid(faces.B)))throw new ArgumentException();
            return x;
            static bool Valid(GrillFace? face)=>face is {Cook:>=0 and <=100,Char:>=0 and <=100,Wet:>=0 and <=15}
                && !double.IsNaN(face.Temperature)&&!double.IsInfinity(face.Temperature);
        }
        private static string Encode(OvenCycle o)=>JsonConvert.SerializeObject(o);
        private static void SaveCycle(OvenCycle next,string? serialized=null)
        {
            var text=serialized??Encode(next);
            var display=next.Read();
            owner!.ModData()[Key]=text;
            state=next;RefreshBatch(next,display);raw=text;
        }
        private static string Change(Func<OvenCycle,string> action)
        {
            if(busy || PlayerStore.Instance==null || !WallPreview.OvenInstalled)return "请先安装烤箱";
            var s=State;
            if(broken)return "烤箱记录异常";
            busy=true;
            OvenCycle next;
            try
            {
                next=Decode(Encode(s));
                var issue=action(next);
                if(issue!="")return issue;
                SaveCycle(next);
            }
            finally{busy=false;}
            if(s.Running && !s.Open && next.Open && !next.Running && next.Tray!=null)
                EquipmentComment("oven_pause");
            else if(!s.Running && next.Running && s.Remaining>0 && s.Remaining<s.Seconds)
                EquipmentComment("oven_resume");
            else if(s.Loaded && !next.Loaded)
                EquipmentComment("oven_last");
            return "";
        }
        internal static bool Open=>State.Open;
        internal static bool Running=>State.Running;
        internal static bool Loaded=>State.Loaded;
        internal static bool Done=>State.Done;
        internal static int Pending=>State.Plates.Count;
        internal static string SplitPreview(int count)
        {
            var cycle=State;
            if(!cycle.Loaded)return "";
            var plan=cycle.PortionPlan(count,visible);
            if(plan!=null)return (cycle.Plates.Count>0?"还剩 ":"每盘 ")+string.Join("、",plan)+" 枚";
            return cycle.Plates.Count>0?$"切份还剩 {cycle.Plates.Count} 盘":count==1?"整盘取出":$"切分为 {count} 盘";
        }
        internal static int Remaining=>State.Remaining;
        internal static int Seconds=>State.Seconds;
        internal static int Target=>State.Target;
        internal static IngredientPortion? Food=>State.Tray==null?null:visible?.Ingredients.FirstOrDefault();
        internal static double Heat=>State.Tray==null?20:visible?.BodyTemperatureCelsius??20;
        private static bool Unreadable {get{_=State;return broken;}}
        internal static string Status=>Unreadable?"记录异常":Running?"烘烤中":Pending>0?"待装盘":State.Interrupted?"断电":Done?"已到时":Open?"门已开":Loaded && Remaining<Seconds?"已暂停":Loaded?"待启动":"空炉";
        internal static string Name=>Food is { } food?WhippedEgg.TrayName(food):(Pending>0?State.Plates[0].Name:"");
        private static bool Available(GameItem item)=>item.unitCount>0 && item.parentInventory!=null &&
            !ItemPinHelper.IsPinned(item)&&item.MayRemove()&&item.MaxNumRemove()>0&&GeneralHelper.IsItemEffectivelyOwned(item);
        private static void Remember(GameItem item)
        {
            inspectedCell=item.uniqueId;
            if(linkedCell==null)linkedCell=new WeakReference<GameItem>(item);
            else linkedCell.SetTarget(item);
        }
        private static GameItem? Battery(OvenCycle cycle)
        {
            var item=OwnedItems().FirstOrDefault(i=>i.identifier=="energy_credit" &&
                (cycle.Cell==0||i.uniqueId==cycle.Cell) && Available(i) && PowerHelper.CanDrawPowerSource(i,cycle.Watts));
            if(item!=null)Remember(item);
            return item;
        }
        internal static string CellText
        {
            get
            {
                long id=State.Cell;
                if(id==0)return "启动时选电池";
                // Only resolve once on a loaded save. Pressing Start and paying
                // still check availability, never pay with an unselected spare.
                if(inspectedCell!=id)
                {
                    inspectedCell=id;linkedCell=null;
                    if(OwnedItems().FirstOrDefault(i=>i.identifier=="energy_credit"&&i.uniqueId==id) is {} found)Remember(found);
                }
                if(linkedCell==null||!linkedCell.TryGetTarget(out var cell)||cell.uniqueId!=id||
                    cell.parentInventory==null||cell.unitCount<=0||!GeneralHelper.IsItemEffectivelyOwned(cell))return $"电池 #{id} 已取走";
                return $"电池 #{id} · 余电 {cell.ReadTagInt("power_source_item_energy")}";
            }
        }
        internal static bool Powered=>Battery(State)!=null;
        internal static string Set(int target,int seconds)=>Change(s=>s.Set(target,seconds)?"":"先停机或取餐");
        internal static string Door()=>Change(s=>{s.ToggleDoor();return "";});
        internal static string Flip()=>Change(s=>s.Plates.Count>0?$"请先取余下 {s.Plates.Count} 盘":
            !s.Open?"请打开炉门":s.Flip()?"":"空炉");
        internal static string Stop()=>Change(s=>{s.Running=false;return "";});
        internal static string Start()=>Change(s=>
        {
            if(s.Plates.Count>0)return $"请先取余下 {s.Plates.Count} 盘";
            if(s.Open)return "请关门";
            if(!s.Start())return "先放入烤料";
            var cell=Battery(s);
            if(cell==null)return s.Cell>0?$"电池 #{s.Cell} 不可用，拖入替换":"请拖入有电的电池";
            s.Cell=cell.uniqueId;
            return "";
        });
        private static string Brush(GameItem tool)
        {
            GrillSauce? removed=null;
            bool accepted=false;
            try
            {
                string message=Change(s=>
                {
                    if(s.Plates.Count>0)return $"请先取余下 {s.Plates.Count} 盘";
                    if(!s.Open)return "开门后再刷酱";
                    if(s.Tray==null)return "先放入烤料";
                    if(tool.unitCount!=1||!GrillReady(tool))return "无法取用酱刷";
                    if(ToolData<GrillSauce>(tool,BrushTag) is not {} sauce)return "先蘸酱";
                    if(!Seasonings.TryGetValue(sauce.Id,out var d)||sauce.Cost<0)return "酱刷记录异常";
                    if(!s.Glaze(pan=>pan.AddSeasoning(d.Name,tags:d.Tags,tastes:d.Tastes,cost:sauce.Cost,effects:d.Effects)!=null))
                        return "调味已满";
                    Decode(Encode(s));
                    removed=sauce;
                    WriteTool(tool,BrushTag,null);
                    return tool.IsTag(BrushTag)?"酱刷不可用":"";
                });
                accepted=message=="";
                return message;
            }
            catch(Exception ex){UnityEngine.Debug.LogWarning("[Oven] "+ex.Message);return "未能刷酱";}
            finally{if(removed!=null&&!accepted)WriteTool(tool,BrushTag,removed);}
        }
        internal static string Load(GameItem item)=>item.identifier==BrushId?Brush(item):Change(s=>
        {
            if(!Available(item))return "无法取用";
            if(item.identifier=="energy_credit")
            {
                if(s.Running)return "请先停机";
                if(!PowerHelper.CanDrawPowerSource(item,s.Watts))return "电量不足";
                s.Cell=item.uniqueId;s.Interrupted=false;Remember(item);return "";
            }
            if(s.Plates.Count>0)return $"请先取余下 {s.Plates.Count} 盘";
            if(!s.Open)return "请打开炉门";
            if(s.Loaded && IsSeasoning(item))return "用酱刷蘸取后刷在烤料上";
            if(s.Loaded)return "先取出炉内食物";
            var pan=new Pan(PanKind.StewPot);
            if(!DryHeatFood(item)||TryLoadFood(pan,item)==null)return "请放入面坯或固体食材";
            if(!s.Insert(pan,FoodOriginDay(item)))return "无法装入";
            Decode(Encode(s));
            return ConsumeDryHeatFood(item)?"":"请留出退盘空间";
        });
        internal static string Unload(int count,GameItem? plate=null)=>Change(s=>
        {
            if(!s.Open||s.Running)return "先停机开门";
            if(!s.Loaded)return "空炉";
            plate??=OwnedItems().FirstOrDefault(p=>p.identifier==PlateId&&p.unitCount==1&&Available(p));
            var shop=EmporiumEntry.Instance;
            if(plate==null||plate.identifier!=PlateId||plate.unitCount!=1||!Available(plate)||shop==null)return "需要空盘";
            var serving=s.Plate(count);
            if(serving==null)return "无法分装";
            Decode(Encode(s));
            var item=ModHelper.SpawnItem(PlatedFoodId);
            if(item==null)return "无法装盘";
            bool commit=false;
            try
            {
                WriteServing(item,ApplyPlate(serving,plate),false,s.Made);
                ModHelper.SetItemOwnerShip(item,true);
                if(!MoveItem(item,shop.backInvinvElement)&&!MoveItem(item,shop.invElement))return "请留出空间";
                if(plate.parentInventory?.Expel(plate)!=true)return "无法取盘";
                commit=true;
                plate.Destroy();
                return "";
            }
            finally { if(!commit)item.Destroy(); }
        });
        internal static void Step(bool night)
        {
            if(owner!=null&&!ReferenceEquals(owner,PlayerStore.Instance))Release();
            if(busy||PlayerStore.Instance==null||!WallPreview.OvenInstalled||(!night&&ChemicalHelper.IsNightSimulationRunning))return;
            var s=State;
            bool coolingWater=s.BathWater>0 && Math.Abs(s.BathTemperature-20)>.05;
            if(broken||!s.Loaded&&!coolingWater)return;
            busy=true;
            try
            {
                var cell=s.Running?Battery(s):null;
                bool Pay(int charge)=>cell!=null&&PowerHelper.CanDrawPowerSource(cell,charge)&&PowerHelper.DrawPowerSource(cell,charge);
                if(night)s.Night(StoreStation.GetDayCounter(),Pay);
                else if(s.Running)s.Step(Pay);
                else if(visible is {} tray && (Math.Abs(tray.BodyTemperatureCelsius-20)>.05 || Math.Abs(tray.Ingredients[0].Thermal.TemperatureCelsius-20)>.05))
                {
                    if(coolingWater)s.RestBath();
                    tray.CoolTray(1);s.Tray=tray.CaptureState();
                    if(s.Faces is {} faces)foreach(var f in new[]{faces.A,faces.B})
                        f.Temperature+=(20-f.Temperature)*.015;
                }
                else if(coolingWater)s.RestBath();
                else return;
                SaveCycle(s);
            }
            finally{busy=false;}
        }
    }
}
#endif
