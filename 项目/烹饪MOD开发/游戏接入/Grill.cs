#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string GrillId="cooking_grill",BrushId="cooking_brush",SkewerId="cooking_skewer";
    private const string GrillTag=ModEntry.Id+".grill.v1", BrushTag=ModEntry.Id+".brush.v1",SpitTag=ModEntry.Id+".spit.v1";
    private static readonly ConditionalWeakTable<GameItem,GrillMachine> grills=new();
    private static GameItem MakeGrill()
    {
        var item=MakeTool(GrillId,"电烧烤架","放在台面，装电池。点击烤位翻面，拖空盘取餐。空位先放烤签，再穿料。").SetValue(180);
        item.unitBaseValue=180;
        item.SetStack(1);
        var m=new GrillMachine(item);
        grills.Add(item,m);
        item.SetContentWindow(CookingUi.CreateGrillWindow(item,m));
        item.onLoaded+=_=>m.Load();
        item.onOneSecondItemFunc=(_,_,_)=>m.Tick(false);
        return item;
    }
    private static GameItem GrillTool(bool brush)
    {
        var item=MakeTool(brush?BrushId:SkewerId,brush?"酱刷":"烤签",brush?
            "拖到调料或烤架酱槽蘸取，再拖到烤位刷在朝上一面。":"拖到食材或锅内一行穿串，最多四份。整盘穿签，余汁留原盘。整串烤好装盘退签。").SetValue(brush?12:4);
        item.unitBaseValue=brush?12L:4L;
        item.SetStack(1);
        item.onLoaded+=loaded=>RefreshGrillTool(loaded);
        return item;
    }

    private static T? ToolData<T>(GameItem item,string tag) where T:class=>
        item.IsTag(tag)?JsonConvert.DeserializeObject<T>(item.ReadTagString(tag))??throw new InvalidOperationException("工具记录异常"):null;
    private static void RefreshGrillTool(GameItem item)
    {
        bool brush=item.identifier==BrushId;
        string label=brush?"酱刷":"烤签",key=item.identifier;
        try
        {
            if(brush && ToolData<GrillSauce>(item,BrushTag) is {} sauce)
            {label+=" · "+Seasonings[sauce.Id].Name;key+="_wet";}
            if(!brush && ToolData<GrillPlace>(item,SpitTag) is {} spit)
            {label+=" · "+spit.Surfaces.Count+"/4 "+SpitName(spit);key+="_full";}
        }
        catch(Exception){label+=" · 记录异常";}
        item.SetName(label);item.SetSprite(ModEntry.Id,key);item.useSpriteFromMod=true;
    }
    private static string SpitName(GrillPlace p)
    {
        if(p.Food==null)return p.Skewer?"空签":"";
        var names=p.Food.Positions.OfType<FoodState>().Select(x=>x.Name).Distinct().ToArray();
        return (names.Length>1?"什锦":names.FirstOrDefault()??"食材")+(p.Skewer?"串 ×"+p.Surfaces.Count:"");
    }
    private static bool GrillReady(GameItem i)=>i.unitCount>0 && i.parentInventory!=null &&
        !i.parentInventory.IsRemoveLocked() && !ItemPinHelper.IsPinned(i) && i.MayRemove() &&
        i.MaxNumRemove()>0 && GeneralHelper.IsItemEffectivelyOwned(i);
    private static bool EatOne(GameItem i)
    {
        if(!GrillReady(i))return false;
        if(i.unitCount>1)i.SetUnitCount(i.unitCount-1);
        else
        {
            if(i.parentInventory?.Expel(i)!=true)return false;
            i.Destroy();
        }
        return true;
    }
    private static bool DryHeatFood(GameItem i)=>
        !i.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && FreshForKitchen(i) &&
        (IsFinishedFood(i) || i.contentWindow==null &&
            (i.identifier==DoughPieceKey || i.IsTag(RecoveredTag) || i.IsTag(PulpTag) || CanBoardIngredient(i)));
    private static int FoodOriginDay(GameItem i)=>i.IsTag(MadeDayTag)?i.ReadTagInt(MadeDayTag):StoreStation.GetDayCounter();

    private static bool ConsumeDryHeatFood(GameItem i)
    {
        if(i.identifier!=PlatedFoodId)return EatOne(i);
        if(!TryReturnPlate(null,i.parentInventory,out var plate))return false;
        bool ok=false;
        try {return ok=EatOne(i);}
        finally {if(!ok)UndoReturnedPlate(plate);}
    }
    private static bool LoadGrillFood(GrillPlace place,GameItem i)
    {
        if(!place.CanLoad || !GrillReady(i)||!DryHeatFood(i))return false;
        var pan=place.Read();
        return TryLoadFood(pan,i)!=null && place.Insert(pan,FoodOriginDay(i));
    }
    private static GameItem? SaucePack(GameItem source)
    {
        if(!GrillReady(source))return null;
        if(spiceJars.TryGetValue(source,out var stock))
        {
            if(!JarDose(stock,out var dose)||dose==null)return null;
            source=dose;
        }
        return GrillReady(source)&&source.unitCount==1&&IsSeasoning(source)&&IsSpicePack(source.identifier)&&
            SpiceLeft(source) is >0 and <=SpiceUses ? source:null;
    }
    private static bool UseSauce(GameItem i)
    {
        int left=SpiceLeft(i);
        if(left==1)return EatOne(i);
        if(left<=0 || !GrillReady(i))return false;
        MarkSpice(i,SpicePrice(i),left-1);
        return true;
    }
    private static void WriteTool(GameItem tool,string tag,object? data)
    {
        if(data==null) tool.DisableTag(tag,false);
        else
        {
            string json=JsonConvert.SerializeObject(data);
            tool.ModifyTag(tag,t=>t.Enable().SetString(json),false);
        }
        RefreshGrillTool(tool);
    }

    internal static Action? GrillToolDrop(GameItemElement held,Transform front)
    {
        if(held.identifier is not (BrushId or SkewerId)||KitchenRelease.ActiveGroup!=null)return null;
        var dest=front.GetComponentInParent<TreeNodeRender>()?.FindParentElement() as GameItemElement;
        if(dest==null || ReferenceEquals(dest,held) || !front.IsChildOf(dest.rectTransform))return null;
        if(held.identifier==BrushId?SaucePack(dest)==null:!DryHeatFood(dest))return null;
        var from=held.parentInventory;
        var to=dest.parentInventory;
        return ()=>
        {
            if(!ReferenceEquals(from,held.parentInventory)||!ReferenceEquals(to,dest.parentInventory))return;
            PrepareGrillTool(held,dest);
        };
    }

    internal static bool PrepareGrillTool(GameItem tool,GameItem source)
    {
        if(!GrillReady(tool)||tool.unitCount!=1||ReferenceEquals(tool,source))return false;
        bool brush=tool.identifier==BrushId;
        string tag=brush?BrushTag:SpitTag;
        object? previous=null;
        bool staged=false,accepted=false;
        try
        {
            if(brush)
            {
                if(tool.IsTag(tag)||SaucePack(source) is not {} pack)return false;
                staged=true;
                WriteTool(tool,tag,new GrillSauce{Id=pack.identifier,Cost=SeasoningCost(pack)});
                accepted=UseSauce(pack);
            }
            else if(tool.identifier==SkewerId)
            {
                var spit=ToolData<GrillPlace>(tool,tag)??new GrillPlace{Skewer=true};
                previous=ToolData<GrillPlace>(tool,tag);
                Func<bool>? take=null;
                if(IsFinishedFood(source))
                {
                    take=StageThread(source,spit);
                    if(take==null)return false;
                }
                else if(!spit.Skewer || !LoadGrillFood(spit,source))return false;
                var home=tool.parentInventory;
                staged=true;
                WriteTool(tool,tag,spit);
                accepted=ReferenceEquals(tool.parentInventory,home) && GrillReady(tool) &&
                    (take!=null?take():ConsumeDryHeatFood(source));
            }
            return accepted;
        }
        catch(Exception ex){Debug.LogWarning("[GrillTool] "+ex.Message);return false;}
        finally{if(staged&&!accepted)WriteTool(tool,tag,previous);}
    }

    private static void StepGrills(bool night)
    {
        if(!night&&ChemicalHelper.IsNightSimulationRunning)return;
        GrillMachine.AdvanceActive(night);
    }

    internal sealed class GrillMachine
    {
        private readonly GameItem item;
        internal readonly GameSlotInventory Battery=new(1,2,false,false){identifier=ModEntry.Id+".grill_cell"};
        private GrillCycle cycle=new();
        private bool broken,busy;
        private long lastSecond=-1;
        // A native per-item pulse does not reach every kitchen grid. Track only
        // hot grills for the fallback pulse, never the rest of the inventory.
        private static readonly List<WeakReference<GrillMachine>> active=new();
        private bool watched;
        private bool NeedsTick()
        {
            if (broken) return false;
            if (cycle.Heat!=0 || cycle.Temperature!=20) return true;
            foreach(var place in cycle.Places)
                foreach(var face in place.Surfaces)
                    if(Math.Abs(face.A.Temperature-20)>.1 || Math.Abs(face.B.Temperature-20)>.1)return true;
            return false;
        }
        private void Observe()
        {
            if(watched||!NeedsTick())return;
            active.Add(new WeakReference<GrillMachine>(this));
            watched=true;
        }
        internal static void ForgetAll()
        {
            foreach(var entry in active)
                if(entry.TryGetTarget(out var machine))machine.watched=false;
            active.Clear();
        }
        internal static void AdvanceActive(bool night)
        {
            for(int i=active.Count-1;i>=0;i--)
            {
                if(active[i].TryGetTarget(out var machine))
                {
                    // FoodLifetime removes destroyed machines from the binding table.
                    if(grills.TryGetValue(machine.item,out var bound)&&ReferenceEquals(bound,machine))
                    {
                        machine.Tick(night);
                        if(machine.NeedsTick())continue;
                    }
                    machine.watched=false;
                }
                active.RemoveAt(i);
            }
        }
        internal GrillMachine(GameItem owner)
        {
            item=owner;
            bool Fits(GameItem i)=>ReferenceEquals(i,Battery.childItem) || (Battery.childItem==null && i.identifier=="energy_credit");
            Battery.mayInventoryAddItemFunc=(i,_)=>Fits(i);
            Battery.maxSlotAddItemFunc=(i,_,_)=>Fits(i)?1:0;
            Battery.maxSlotAmountItemFunc=(_,_,_)=>1;
        }
        internal int Heat=>cycle.Heat;
        internal double Temperature=>cycle.Temperature;
        internal string? Error=>broken?"烤架记录异常":!Ready?"请放在工作台或柜台":
            !cycle.Interrupted?null:Battery.childItem is {} cell && PowerHelper.CanDrawPowerSource(cell,1)
                ?"有电，选火力继续":"电量不足，已停机";
        private bool Ready=>GeneralHelper.IsItemEffectivelyOwned(item)&&IsCounter(item);
        internal string Name(int i)=>i<0?cycle.Sauce.Count==0?"":Seasonings[cycle.Sauce[0].Id].Name+"×"+cycle.Sauce.Count:SpitName(cycle.Places[i]);
        internal bool Loaded(int i)=>i<0?cycle.Sauce.Count>0:!cycle.Places[i].Empty;
        // Heat ticks update this place in situ. An edit or reload replaces it.
        internal object? PlaceIdentity(int i)=>!broken && !busy && (uint)i<(uint)cycle.Places.Length && !cycle.Places[i].Empty?cycle.Places[i]:null;
        internal bool Glazed(int i,bool down)=>i>=0 && cycle.Places[i].HasGlaze(down);
        internal bool Skewered(int i)=>i>=0&&cycle.Places[i].Skewer;
        internal int ThreadCount(int i)=>cycle.Places[i].CanLoad?cycle.Places[i].Surfaces.Count:4;
        internal GameItem? Icon(int i)=>null;
        internal string? FoodId(int i)
        {
            if(i<0 || cycle.Places[i].Food is not {} tray)return null;
            return string.Join(" ",tray.Positions.OfType<FoodState>().Select(x=>x.Name+" "+string.Join(" ",x.Tags.Keys)));
        }
        internal GrillOverview Overview(int i,bool down)=>i<0?default:cycle.Places[i].Overview(down);
        internal double Cook(int i,bool down)=>Overview(i,down).Cook;
        internal double Char(int i,bool down)=>Overview(i,down).Char;
        internal (double Cook,double Char,double Wet,bool Glazed) ReadFace(int i,int piece,bool down)=>
            cycle.Places[i].ReadFace(piece,down);

        internal string PieceKind(int i,int piece)
        {
            // Pan.Ingredients skips holes and reads the occupied slots in reverse.
            // Follow that order without rebuilding a Pan every animation frame.
            if(cycle.Places[i].Food is not {} pan)return "";
            for(int k=pan.Positions.Length-1;k>=0;k--)
                if(pan.Positions[k] is {} food && piece--==0)
                    return food.Tags.ContainsKey("肉")?"肉":food.Tags.ContainsKey("蔬菜")?"蔬菜":
                        food.Tags.ContainsKey("水果")?"水果":"";
            return "";
        }

        private static GrillCycle Decode(string json)
        {
            var g=JsonConvert.DeserializeObject<GrillCycle>(json)??throw new InvalidOperationException();
            if(g.Places.Length!=3 || g.Heat is <0 or >3 || g.Sauce.Count>5 ||
                g.Sauce.Any(x=>!IsSpicePack(x.Id)||!Seasonings.ContainsKey(x.Id)))throw new InvalidOperationException();
            foreach(var p in g.Places)
                if(p.Surfaces.Count>(p.Skewer?4:1) || p.Read().IngredientCount!=p.Surfaces.Count)throw new InvalidOperationException();
            return g;
        }
        internal void Load()
        {
            try{cycle=item.IsTag(GrillTag)?Decode(item.ReadTagString(GrillTag)):new();broken=false;}
            catch(Exception){broken=true;}
            Observe();
        }
        private void Save(GrillCycle next)
        {
            string json=JsonConvert.SerializeObject(next);
            item.ModifyTag(GrillTag,t=>t.Enable().SetString(json),false);
            cycle=next;
            Observe();
        }
        private string Edit(Func<GrillCycle,string> mutate,Func<bool>? take=null)
        {
            if(busy||broken||!Ready)return "烤架不可用";
            busy=true;
            var old=cycle;
            try
            {
                var next=Decode(JsonConvert.SerializeObject(old));
                string issue=mutate(next);
                if(issue!="")return issue;
                Save(next);
                if(take!=null&&!take()){Save(old);return "请检查物品和出餐空间";}
                return "";
            }
            catch(Exception e)
            {
                Save(old);Debug.LogWarning("[Grill] "+e.Message);return "本次操作已取消";
            }
            finally{busy=false;}
        }
        internal string SetHeat(int power)=>Edit(g=>
        {
            if(power is <0 or >3)return "无此火力";
            if(power>0 && (Battery.childItem is not {} cell || !PowerHelper.CanDrawPowerSource(cell,power)))return "请装入有电的电池";
            g.Heat=power;g.Interrupted=false;return "";
        });
        internal void Tick(bool night)
        {
            if(!night&& (ChemicalHelper.IsNightSimulationRunning||lastSecond==secondSequence))return;
            if(!night)lastSecond=secondSequence;
            if(broken||busy||(!night&&!NeedsTick()))return;
            busy=true;
            try
            {
                if(!Ready && cycle.Heat!=0){cycle.Heat=0;cycle.Interrupted=true;}
                cycle.Tick(n=>Battery.childItem is {} cell && PowerHelper.CanDrawPowerSource(cell,n)&&PowerHelper.DrawPowerSource(cell,n),night);
                Save(cycle);
            }
            catch(Exception e){cycle.Heat=0;broken=true; Debug.LogWarning("[GrillTick] "+e.Message);}
            finally{busy=false;}
        }

        internal string Flip(int i)
        {
            if(i<0||i>=3)return "";
            var before=cycle.Places[i];
            bool empty=before.Skewer&&before.Food==null;
            string result=Edit(g=>
            {
                if(empty){g.Places[i]=new();return "";}
                return g.Places[i].Flip()?"":"烤位为空";
            },()=>!empty||Serve(null,true,null,-1));
            var after=cycle.Places[i];
            if(result=="" && before.Food!=null && after.Food!=null && before.Flipped!=after.Flipped)
                EquipmentComment("grill_flip");
            return result;
        }
        internal string Drop(int i,GameItemElement held)=>Put(i,held);
        internal string Move(int from,int to)=>Edit(g=>
        {
            if(from is <0 or >=3||to is <0 or >=3||from==to)return "请移到另一空位";
            if(g.Places[from].Empty)return "原烤位为空";
            return g.Move(from,to)?"":"烤位已占";
        });
        internal string Put(int i,GameItem held)
        {
            if(i is <-1 or >2 || !GrillReady(held))return "物品不可用";
            if(i==-1)return Sauce(held);
            if(held.identifier==PlateId)
            {
                FinishedPortion? dish=null;
                var old=cycle.Places[i];
                string result=Edit(g=>
                {
                    dish=g.Places[i].Plate();
                    if(dish==null)return "先放食材";
                    g.Places[i]=new();return "";
                },()=>Serve(dish,old.Skewer,held,old.Day));
                if(result=="" && old.Skewer && old.Food!=null && dish!=null && cycle.Places[i].Empty)
                    EquipmentComment("grill_plate");
                return result;
            }
            if(held.identifier==BrushId)
            {
                int before=cycle.Places[i].Food?.Seasonings.Length??0;
                string result=Edit(g=>
                {
                    var p=g.Places[i];
                    if(p.Food==null)return "先放食材";
                    if(ToolData<GrillSauce>(held,BrushTag) is not {} sauce)return "先蘸酱";
                    var pan=p.Read();var d=Seasonings[sauce.Id];
                    if(pan.AddSeasoning(d.Name,tags:d.Tags,tastes:d.Tastes,cost:sauce.Cost,effects:d.Effects)==null)return "调味已满";
                    p.Food=pan.CaptureState();p.Glaze();return "";
                },()=>{WriteTool(held,BrushTag,null);return !held.IsTag(BrushTag);});
                if(result=="" && cycle.Places[i].Food?.Seasonings.Length==before+1)
                    EquipmentComment("grill_brush");
                return result;
            }
            Func<bool>? plated=null;
            return Edit(g=>
            {
                var p=g.Places[i];
                if(held.identifier==SkewerId)
                {
                    if(!p.Empty)return "烤位已占";
                    var spit=ToolData<GrillPlace>(held,SpitTag)??new GrillPlace{Skewer=true};
                    if(!spit.Skewer||spit.Surfaces.Count>4||spit.Read().IngredientCount!=spit.Surfaces.Count)return "烤签记录异常";
                    g.Places[i]=spit;return "";
                }
                if(!p.CanLoad)return !p.Skewer?"拖空盘取餐":p.Surfaces.Count>=4?"烤签已满":"受热或刷酱后不能再穿料";
                if(p.Skewer && IsFinishedFood(held))
                {
                    plated=StageThread(held,p);
                    return plated==null?"请检查盘中固料和余汁去处":"";
                }
                return LoadGrillFood(p,held)?"":"请放固体食材";
            },()=>plated!=null?plated():ConsumeDryHeatFood(held));
        }
        private string Sauce(GameItem held)
        {
            if(held.identifier==BrushId)
            {
                GrillSauce? sauce=null;
                return Edit(g=>
                {
                    if(held.IsTag(BrushTag))return "刷子已蘸酱";
                    if(g.Sauce.Count==0)return "酱槽为空";
                    sauce=g.Sauce[0];g.Sauce.RemoveAt(0);return "";
                },()=>{WriteTool(held,BrushTag,sauce);return true;});
            }
            if(SaucePack(held) is not {} pack)return "请放调料";
            return Edit(g=>
            {
                if(g.Sauce.Count>=5)return "酱槽已满";
                if(g.Sauce.Count>0&&g.Sauce[0].Id!=pack.identifier)return "请先用完当前酱料";
                g.Sauce.Add(new GrillSauce{Id=pack.identifier,Cost=SeasoningCost(pack)});return "";
            },()=>UseSauce(pack));
        }
        private static bool Serve(FinishedPortion? dish,bool skewer,GameItem? plate,int day)
        {
            var shop=EmporiumEntry.Instance;
            if(shop==null)return false;
            bool Place(GameItem obj)
            {
                ModHelper.SetItemOwnerShip(obj,true);
                return MoveItem(obj,shop.backInvinvElement)||MoveItem(obj,shop.invElement);
            }
            GameItem? outItem=null,stick=null;bool ok=false;
            try
            {
                if(skewer)
                {
                    stick=ModHelper.SpawnItem(SkewerId);
                    if(stick==null||!Place(stick))return false;
                }
                if(dish!=null)
                {
                    if(plate==null||!GrillReady(plate))return false;
                    outItem=ModHelper.SpawnItem(PlatedFoodId);
                    if(outItem==null)return false;
                    WriteServing(outItem,ApplyPlate(dish,plate),false,day);
                    if(!Place(outItem)||!EatOne(plate))return false;
                }
                ok=true;return true;
            }
            finally
            {
                if(!ok){outItem?.Destroy();stick?.Destroy();}
            }
        }
    }
}
#endif
