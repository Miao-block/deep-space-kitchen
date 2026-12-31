#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string DrinkMachineTag = ModEntry.Id+".drink_machine.v1";
    private const string PulpTag = ModEntry.Id+".drink_pulp.v1";

    internal static void AttachDrinkMachine(GameItem item, bool juicer)
    {
        var machine = new BeverageMachine(item, juicer);
        item.SetStack(1);
        item.SetContentWindow(CookingUi.CreateDrinkWindow(item,machine));
        item.onLoaded += _ => machine.Load();
    }

    internal sealed partial class BeverageMachine
    {
        private readonly GameItem item;
        internal readonly bool Juicer;
        internal readonly GameSlotInventory[] Foods, Objects, Spices;
        internal readonly GameSlotInventory Vessel;
        internal readonly GameSlotInventory Output=null!;
        internal readonly GameSlotInventory Inlet=null!;
        internal long InputDose=long.MaxValue,OutputDose=long.MaxValue;
        internal readonly GameGridInventory PulpGrid=null!;
        internal readonly MachineDrive Drive;
        internal GameSlotInventory Battery=>Drive.Battery;
        internal GameGridInventory Modules=>Drive.Modules;
        internal int SolidCount => Foods.Count(s=>s.childItem!=null && s.childItem.identifier!=PlateId);
        internal int Rate=>Drive.Rate;
        internal int Quality=>Drive.Quality;
        internal int Power=>Drive.Power;
        internal string? PowerError=>Drive.Problem();
        internal DrinkBatch Batch { get; private set; } = new();
        internal int MinDegrees=>Batch.Limits.Min;
        internal int MaxDegrees=>Batch.Limits.Max;
        internal string Message = "";
        internal int Speed=1, Measure;
        internal bool FitsPressOutput => !Juicer || MachineDrive.FitsOutputs(PulpGrid,
            Foods.Sum(s=>s.childItem is not { } i || i.identifier==PlateId ? 0 : i.identifier=="coffee_bean"?4:1));
        private bool busy, unreadable;
        // A multi-dose pack spends one dose per insertion. Store the mark on
        // the pack so reopening the machine or loading a save cannot refill it.
        private const string DosedTag = ModEntry.Id+".mixer_dosed.v1";
        private GameItem? ejecting;
        private static readonly long[] Doses={long.MaxValue,5000,25000,50000,100000,250000,500000,750000};
        internal long Dose => Doses[Measure];
        internal bool Powered => !unreadable && GeneralHelper.IsItemEffectivelyOwned(item) && IsCounter(item);
        internal bool Locked => busy || ItemMouseDragHandler.current?.IsDraggingItem == true;
        internal string? Error => unreadable ? "记录异常，已停机" : !Powered ? "把机器放在工作台或柜台上" : null;

        internal BeverageMachine(GameItem owner,bool juicer)
        {
            item=owner;
            Juicer=juicer;
            Foods=Group("food",6);
            Objects=Array.Empty<GameSlotInventory>();
            Spices=juicer ? Array.Empty<GameSlotInventory>() : Group("seasoning",8);
            Vessel=Slot("bottle",0);
            if (!juicer) Output=Slot("output",0);
            if (juicer)
            {
                PulpGrid=new GameGridInventory(6,8) { identifier=ModEntry.Id+".press_pulp" };
                PulpGrid.mayInventoryAddItemFunc=(i,_)=>ReferenceEquals(i,ejecting);
                PulpGrid.maxSlotAmountItemFunc=(_,_,_)=>1;
            }
            if (!juicer)
            {
                Inlet=Slot("bottle",1);
                CupOutlets.Add(Vessel,this);
            }
            Drive=new MachineDrive(item,juicer?7:16,juicer?10:12);
            FilterSlot=MakeFilterSlot();
        }

        private GameSlotInventory[] Group(string kind,int size) =>
            Enumerable.Range(0,size).Select(i=>Slot(kind,i)).ToArray();

        private GameSlotInventory Slot(string kind,int index)
        {
            var slot=new GameSlotInventory(2,2,false,false) { identifier=ModEntry.Id+".drink_"+kind+"_"+index };
            bool Fits(GameItem incoming)
            {
                if (ReferenceEquals(slot.childItem,incoming)) return true;
                if (ReferenceEquals(incoming,ejecting) && incoming.identifier==DrinkBottleId &&
                    slot.childItem?.identifier==EarthColaId) return true; // Same-port replacement preflight.
                if (slot.childItem!=null || ReferenceEquals(item,incoming)) return false;
                if (ReferenceEquals(incoming,ejecting)) return true;
                if (kind=="output" || (kind=="object" && incoming.identifier==PlateId)) return false;
                if (busy || !Powered || !FitsKind(incoming,kind)) return false;
                if (!Juicer && kind=="bottle")
                {
                    if (index==0 && (!CanUseDrinkPort(incoming,false) ||
                        WaterHelper.GetFreeCapacity(incoming)<=0 && !AtFullCupRim(incoming,slot))) return false;
                    if (index==1 && !IsDrinkBottle(incoming) && WaterHelper.GetCurrentCapacityUL(incoming)<=0) return false;
                }
                return kind!="seasoning" || Spices.Count(s=>s.childItem!=null)+Batch.Seasonings.Count<8;
            }
            slot.mayInventoryAddItemFunc=(i,_)=>Fits(i);
            slot.maxSlotAddItemFunc=(i,_,_)=>Fits(i)?1:0;
            slot.maxSlotAmountItemFunc=(_,_,_)=>1;
            if(kind=="seasoning")
                slot.onSlotRemoveItemLateFunc+=(pack,_,_)=>
                {
                    if(pack.IsTag(DosedTag))pack.DisableTag(DosedTag,false);
                };
            return slot;
        }

        private bool FitsKind(GameItem i,string kind) =>
            Kind(i,Juicer)==kind;

        private static bool HasBadBeverageTag(IEnumerable<string> tags) =>
            tags.Any(t => t is "肉" or "大块肉" or "碎肉" or "动物肉" or "人肉" or "内脏" or "鱼" or "鱼肉"
                or "水产" or "血制品" or "鱼卵" or "鼠类" or "腐烂" or "腐败" or "变质"
                or "垃圾" or "饲料" or "污泥" or "异物" or "工业" or "金属" or "塑料" or "线缆" or "有毒" or "毒性");

        private static string[] KnownTags(GameItem i)
        {
            if (PantryFoods.TryGetValue(i.identifier, out var pf)) return pf.Tags;
            return NativeFoodProfiles.Tags(i, i.IsTag(FoodItemHelper.MEAT_FOOD_TAG));
        }

        private static bool IsJuicerAllowed(GameItem i)
        {
            if (string.IsNullOrWhiteSpace(i.name) || i.identifier==PreserveBatch.Curd) return false;
            if (i.IsTag(PulpTag) || IsFinishedFood(i) || IsSeasoning(i) || i.identifier==DoughPieceKey ||
                i.identifier is "cooking_popping" or "cooking_taro" or "cooking_coconut") return false;
            if (i.identifier is "cooking_green_tea" or "cooking_black_tea" or "cooking_milk_powder"
                or "cooking_tapioca_pearl" or "industrial_fish_feed" or "gutterflow_pellet" or "cooking_gutter_fish_feed")
                return false;
            if (!FreshForKitchen(i) || !IsFood(i)) return false;
            var tags = KnownTags(i);
            if (HasBadBeverageTag(tags)) return false;
            if (DrinkInput.IsDrySnack(i.identifier)) return true;
            if (tags.Any(t => t is "主食" or "面条" or "脂肪" or "蛋" or "菌类" or "昆虫" or "合成奶酪"))
                return i.identifier is "cooking_malt_grain" or "cooking_hot_grain" or "cooking_starch_root" or "cooking_synthetic_flour" or "nutrifruit" or "potato";
            if (i.identifier is "cooking_fish_frame" or "coffee_bean" or "cooking_hot_grain" or "cooking_snack_bean" or "cooking_synthetic_flour"
                or "cooking_space_yogurt" or "cooking_pectin_jam" or "cooking_sugar_pod" or "cooking_starch_root"
                or "cooking_stone_fruit" or "cooking_red_tomato" or "cooking_leaf_cabbage" or "cooking_tube_onion"
                or "nutrifruit" or "potato" or "wine_berry")
                return true;
            return tags.Any(t => t is "水果" or "苹果" or "营养果" or "浆果" or "果制品" or "荚果"
                or "蔬菜" or "叶菜" or "茄果" or "块茎" or "草本" or "豆类" or "谷物" or "咖啡豆" or "乳制品");
        }

        private static bool IsMixerAllowed(GameItem i)
        {
            if (i.IsTag(PulpTag))
            {
                try
                {
                    var saved = ReadDrinkSolid(i);
                    if (saved == null || i.identifier!=PulpId) return false;
                    if(saved.Kind=="mince" || saved.History?.Contains("绞馅")==true)return saved.IsMincerOutput();
                    if (saved.Kind == "powder")
                        return !HasBadBeverageTag(saved.Tags.Keys) && saved.Name != "工业碎粉" && saved.Name != "杂物碎粉";
                    if (saved.Kind == "residue")
                        return !HasBadBeverageTag(saved.Tags.Keys) && saved.Name is "果渣" or "茶叶渣" or "果泥";
                    return false;
                }
                catch (JsonException) { return false; }
            }
            if (IsFinishedFood(i) || IsSeasoning(i)) return false;
            if (!FreshForKitchen(i) || !IsFood(i)) return false;
            if (i.identifier==PreserveBatch.Curd)
                return Portion(i,"food") is { } curd && !HasBadBeverageTag(curd.Tags.Keys) &&
                    !curd.Tags.Keys.Any(Soup.IsRiskTag) && curd.Effects.GetValueOrDefault("有毒")<=0 &&
                    !curd.Material.ForeignTrace && curd.Material.DustUnits<=0;
            if (i.identifier is "cooking_green_tea" or "cooking_black_tea" or "cooking_milk_powder"
                or "cooking_tapioca_pearl" or "cooking_space_yogurt" or "cooking_pectin_jam"
                or "cooking_sugar_pod" or "cooking_red_tomato" or "cooking_stone_fruit")
                return true;
            var tags = KnownTags(i);
            if (HasBadBeverageTag(tags)) return false;
            return tags.Any(t => t is "水果" or "营养果" or "苹果" or "浆果" or "果制品" or "荚果" or "乳制品" or "茶" or "绿茶" or "红茶" or "乳粉" or "小料" or "珍珠" or "草本");
        }

        private static string Kind(GameItem i,bool juicer)
        {
            if (i.identifier=="kotton_fabric") return "";
            if (IsDrinkBottle(i) || i.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)) return "bottle";
            // Never grind a machine, a stock container or another item's children.
            if (i.contentWindow!=null || IsPantryPack(i) || IsWok(i) || i.identifier is MixerId or JuicerId or MincerId or GrillId or SkewerId or BrushId or TemperId or PackagerId or StoveId) return "";
            if (i.IsTag(PulpTag))
            {
                if (juicer) return "";
                try
                {
                    var saved = JsonConvert.DeserializeObject<DrinkInput>(i.ReadTagString(PulpTag));
                    if (saved?.Kind == "seasoning") return "seasoning";
                    return IsMixerAllowed(i) ? "food" : "";
                }
                catch (JsonException) { return ""; }
            }
            if (IsSeasoning(i)) return juicer ? "" : "seasoning";
            return (juicer ? IsJuicerAllowed(i) : IsMixerAllowed(i)) ? "food" : "";
        }

        internal void Load()
        {
            if (!item.IsTag(DrinkMachineTag)) return;
            try
            {
                var batch=JsonConvert.DeserializeObject<DrinkBatch>(item.ReadTagString(DrinkMachineTag));
                if (batch==null || batch.Volume<0 || batch.Volume>batch.Capacity ||
                    batch.Foods.Count!=0 || batch.Objects.Count!=0 || batch.Seasonings.Count>8)
                    throw new InvalidOperationException();
                Batch=batch;
            }
            catch (Exception) { unreadable=true; }
        }

        private DrinkBatch Stage() => JsonConvert.DeserializeObject<DrinkBatch>(JsonConvert.SerializeObject(Batch))!;
        private void Commit(DrinkBatch next)
        {
            if (!TryCommit(next,null)) throw new InvalidOperationException("调饮机状态未写入");
        }

        // ModifyTag notifies native validators after updating the tag. A failed
        // callback must restore the authoritative and visible state, just as the
        // caller restores the slots. Spend the inputs only after that write.
        private bool TryCommit(DrinkBatch next,Func<bool>? settle)
        {
            string json=JsonConvert.SerializeObject(next);
            TagState? prior=item.state.dict.GetValueOrDefault(DrinkMachineTag)?.Clone();
            TagState? visible=item.modifiedState?.dict.GetValueOrDefault(DrinkMachineTag)?.Clone();
            bool done=false;
            try
            {
                item.ModifyTag(DrinkMachineTag,t=>t.Enable().SetString(json),false);
                if (item.ReadTagString(DrinkMachineTag)!=json)
                    throw new InvalidOperationException("饮品状态未写入");
                if (settle!=null && !settle()) return false;
                Batch=next;
                done=true;
                return true;
            }
            finally
            {
                if (!done)
                {
                    static void Restore(TagSystem tags,TagState? saved)
                    {
                        if (saved==null) tags.dict.Remove(DrinkMachineTag);
                        else tags.dict[DrinkMachineTag]=saved;
                    }
                    Restore(item.state,prior);
                    if (item.modifiedState!=null && !ReferenceEquals(item.state,item.modifiedState))
                        Restore(item.modifiedState,visible);
                }
            }
        }

        internal void Act(string action)
        {
            if (Locked || Error!=null) return;
            busy=true;
            try
            {
                switch (action)
                {
                    case "start":
                        if (Juicer && SolidCount==0) { Message="请先放入待榨原料"; break; }
                        if (PowerError is { } reason) { Message=reason; break; }
                        Message=Process(Method);
                        break;
                    case "measure": Measure=(Measure+1)%Doses.Length; break;
                    case "in": case "out": Message=Transfer(action); break;
                    case "scoop": Message=Scoop(); break;
                    default: return;
                }
            }
            catch (Exception e)
            {
                Message="操作中断，请核对槽位";
                Debug.LogWarning("[Kitchen drinks] "+e.Message);
            }
            finally { busy=false; }
        }

        private static bool Accessible(GameItem i,GameSlotInventory slot) =>
            i.unitCount==1 && ReferenceEquals(i.parentInventory,slot) && !slot.IsRemoveLocked() &&
            !ItemPinHelper.IsPinned(i) && GeneralHelper.IsItemEffectivelyOwned(i) && i.MayRemove() && i.MaxNumRemove()>=1;

        private string Transfer(string action)
        {
            bool into=action=="in";
            var socket=into&&!Juicer?Inlet:Vessel;
            if (socket.childItem is not { } bottle || !Accessible(bottle,socket))
                return into && !Juicer ? "把饮料放进进液口" : "先放入一只瓶或杯";
            var next=Stage();
            bool reopen=IsDrinkBottle(bottle);
            long amount=reopen?0:Math.Min(Juicer?Dose:into?InputDose:OutputDose,
                into ? Math.Min(next.Capacity-next.Volume,(long)WaterHelper.GetCurrentCapacityUL(bottle))
                     : Math.Min(next.Volume,(long)WaterHelper.GetFreeCapacity(bottle)));
            if (reopen)
            {
                if (into && bottle.identifier==EarthColaId) return OpenEarthCola(socket,bottle,next);
                if (!into || !ReopenDrink(next,bottle,()=>Commit(next))) return "成品需整瓶回流，请留足空间";
            }
            else if (!CanUseDrinkPort(bottle,into)) return LooseVesselHint(bottle) ?? "请检查杯瓶归属及锁定";
            else if (amount<=0) return "来源为空或没有剩余容量";
            else if (!DrinkTransfer(next,bottle,into,amount,()=>Commit(next))) return "未转移，请检查容器与成分";
            return into ? "液体已倒入" : LooseVesselHint(bottle) ?? "取液完成，可送包装机封口";
        }

        internal static DrinkInput? Portion(GameItem i,string kind)
        {
            if(i.identifier==DoughPieceKey)return ReadDough(i)?.AsFood();
            if (i.IsTag(PulpTag))
            {
                var saved=ReadDrinkSolid(i);
                if (saved==null || saved.Kind is not ("seasoning" or "residue" or "powder" or "mince")) return null;
                return saved;
            }
            if (IsFinishedFood(i))
            {
                var food=ReadProcessableMeal(i, solid:false);
                if (food==null) return null;
                return DrinkInput.FromServing(food);
            }
            var input=new DrinkInput { Id=i.identifier, Name=i.name, Kind=kind, Cost=BaseCost(i) };
            if (kind=="seasoning")
            {
                if (SpiceLeft(i)<=0) return null;
                var def=Seasonings[i.identifier];
                input.Name=def.Name;
                input.Cost=SeasoningCost(i);
                input.Tastes=new(def.Tastes);
                if (def.Tags!=null) foreach (string tag in def.Tags) input.Tags[tag]=1;
                if (def.Effects!=null) input.Effects=new(def.Effects);
            }
            else if (kind=="food")
            {
                var pan=new Pan(PanKind.Wok);
                if (TryLoadFood(pan,i) is not { } part) return null;
                input.Amount=part.SolidAmount;
                input.Material=part.Contents.Material.Copy();
                if (input.Material.SourceAmounts.Count==0) input.Material.SourceAmounts[i.name]=input.Amount;
                input.Material.SolidTags=new(part.TagAmounts);
                input.History=part.ProcessingHistory.Concat(pan.ProcessingHistory).Distinct().ToArray();
                input.Tags=new(part.TagAmounts);
                input.Tastes=new(pan.Tastes);
                if (part.Frame is { } frame) input.Tastes["鲜味"]=input.Tastes.GetValueOrDefault("鲜味")+frame.RemainingTaste;
                input.Effects=new(part.Effects);
                input.Cost=part.Cost;
                input.Calories=part.Calories;
                input.Maturity=part.Thermal.Maturity;
                input.Charring=part.Thermal.Charring;
                input.Temperature=part.Thermal.TemperatureCelsius;
                long nativeWater=i.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_WATER));
                if (nativeWater>0) input.Yield=nativeWater;
            }
            else
            {
                input.Tags["异物"]=1;
                if (i.identifier is "wire" or "printer_plastic" or "scrap_metal" or "nuts_metal" or "metal_ingot")
                    input.Tags["工业"]=1;
                input.Tastes[LooseTrace(i)??"异味"]=1;
            }
            return input;
        }

        internal static DrinkInput[] SplitCoffeePowder(DrinkInput source)
        {
            const int parts = 4;
            var result = new DrinkInput[parts];
            decimal remainingCost = source.Cost;
            int remainingCalories = source.Calories;
            // Loose objects are priced in whole credits. Keep any fractional
            // ingredient cost in the last snapshot and share whole credits evenly.
            decimal unitCost = decimal.Floor(source.Cost / parts);
            int extra = (int)(decimal.Floor(source.Cost) % parts);
            int unitCal = source.Calories / parts;
            for (int i = 0; i < parts; i++)
            {
                bool last = i == parts - 1;
                decimal cost = last ? remainingCost : unitCost + (i<extra?1:0);
                int cal = last ? remainingCalories : unitCal + (i<source.Calories%parts?1:0);
                remainingCost -= cost;
                remainingCalories -= cal;
                var tags = new Dictionary<string, decimal>(source.Tags)
                {
                    ["粉末"] = 1m,
                    ["咖啡豆"] = 1m
                };
                var tastes = source.Tastes.ToDictionary(p=>p.Key,p=>p.Value/parts);
                var effects = source.Effects.ToDictionary(p=>p.Key,p=>p.Value/parts);
                var mat = source.Material.Map(n=>n/parts);
                if (mat.SourceAmounts.Count == 0) mat.SourceAmounts["咖啡豆"] = source.Amount/parts;
                mat.SolidTags = new Dictionary<string, decimal>(tags);
                result[i] = new DrinkInput
                {
                    Id = PulpId,
                    Name = "咖啡粉",
                    Kind = "powder",
                    Amount = 1m,
                    Cost = cost,
                    Calories = cal,
                    Temperature = source.Temperature,
                    Maturity = source.Maturity,
                    Charring = source.Charring,
                    Yield = 0,
                    Tags = tags,
                    Tastes = tastes,
                    Effects = effects,
                    Material = mat,
                    History = source.History.ToArray()
                };
            }
            return result;
        }

        private string Method=>Juicer ? "juice" : Speed==0?"low":Speed==1?"medium":"high";
        private sealed class MixPlan
        {
            internal readonly DrinkBatch Next;
            internal readonly List<(GameSlotInventory Slot,GameItem Item)> Inputs=new();
            internal readonly List<(GameItem Item,int Left,decimal Price)> Packs=new();
            internal bool Pressed;
            internal MixPlan(DrinkBatch next)=>Next=next;
        }
        private static decimal Blend(DrinkBatch b)=>b.Material.DrinkWeights.GetValueOrDefault(DrinkBatch.MixKey);
        private static long AvailableWater(DrinkBatch b)=>Math.Min(b.Parts.GetValueOrDefault("water"),
            (long)decimal.Floor(b.Material.DrinkWeights.GetValueOrDefault(DrinkBatch.SolventKey)));

        // This method only changes the detached batch. Hover and the actual
        // action use the same dose, solvent and mixing decisions.
        private string? Prepare(string method,MixPlan plan)
        {
            var next=plan.Next;
            // Resolve already paid for doses first, even when all eight packs
            // stay parked. Never withdraw another dose to finish an old one.
            bool pending=!Juicer && next.Seasonings.Count>0;
            var seasonings=pending ? Array.Empty<GameSlotInventory>() : Spices;
            foreach(var (group,kind) in new[]{(Foods,"food"),(seasonings,"seasoning")})
            foreach(var slot in group)
            {
                if (slot.childItem is not { } i || (kind=="food" && i.identifier==PlateId)) continue;
                if(kind=="seasoning" && i.IsTag(DosedTag))continue;
                if (!Accessible(i,slot) || !FitsKind(i,kind)) return "检查原料、锁定与容器";
                var part=Portion(i,kind);
                if (Juicer && part?.Kind=="powder") return "已磨好的粉请送调饮机";
                if (!Juicer && part?.Kind=="food" && part.RequiresGrinding) return "干料请先用榨汁机磨粉";
                if (part?.Kind=="residue" && !part.IsMincerOutput())
                {
                    if (Juicer) return "已榨干的残渣可送调饮机";
                    part.Tags["榨汁残渣"]=part.Amount;
                    part.Kind="food";
                }
                if (part==null || !next.Add(part)) return "原料无法加工或余料已满";
                if (Juicer && part.JuiceVolume>0) plan.Pressed=true;
                if (kind=="seasoning" && IsSpicePack(i.identifier) && SpiceLeft(i)>1)
                    plan.Packs.Add((i,SpiceLeft(i),SpicePrice(i)));
                else plan.Inputs.Add((slot,i));
            }
            bool added=plan.Packs.Count+plan.Inputs.Count>0;
            if(!Juicer && !added && next.Volume==0) return "先从左口加入液体";
            if(!Juicer && next.Volume==0 && next.Foods.All(i=>i.Water+i.Oil==0))
                return "先加液体，再调入配料";
            if(!Juicer && next.Foods.Any(DrinkBatch.CanInfuse) && AvailableWater(next)==0)
                return "先补水泡"+next.Foods.First(DrinkBatch.CanInfuse).Name;
            // One instant pulse, calibrated to 53/80/100% mixing before module bonuses.
            if (!next.ProcessPulse(method,8,Juicer?Quality:0,out decimal previous)) return "检查容量、液体和沉淀槽";
            if (!Juicer)
            {
                Drive.MixQuality(next,previous);
                if(!added && AvailableWater(next)==AvailableWater(Batch) &&
                    Blend(next)<=Blend(Batch))
                {
                    if(PendingWater(next) is { Length:>0 } left)return left;
                    if(next.MainAmount<=0)return "请先加配料，未耗电";
                    return Blend(next)>=next.Volume?"已调匀，未耗电":"本档无法再调匀，请换挡或检查模组";
                }
            }
            return null;
        }

        private string Process(string method)
        {
            if (PowerError is { } error) return error;
            if (!FitsPressOutput) return "出渣区空间不足，原料保留";
            var plan=new MixPlan(Stage());
            if(Prepare(method,plan) is { } reason)return reason;
            var next=plan.Next;
            bool coffee=false;
            long oldVolume=Batch.Volume;
            static decimal ToppingAmount(DrinkBatch batch)=>Math.Max(batch.Material.DrinkWeights.GetValueOrDefault("小料"),
                DrinkBatch.Toppings(batch.Material.DrinkWeights).Sum(pair=>pair.Value));
            decimal oldToppings=Juicer?0:ToppingAmount(Batch);
            bool blended=!Juicer && next.Volume>0 && ToppingAmount(next)>oldToppings &&
                next.Material.DrinkWeights.GetValueOrDefault("@调制程度")>=next.Volume*DrinkTuning.FullBlend;
            next.Objects.Clear();
            var taken=new List<(GameSlotInventory Slot,GameItem Item)>();
            var changed=new List<(GameItem Item,int Left,decimal Price)>();
            var returns=new List<GameItem>();
            bool done=false;
            try
            {
                // Stage this batch only. Older saved sediment stays reachable through the filter.
                if (Juicer)
                {
                    int existing=Batch.Sediment.Count;
                    while (next.Sediment.Count>existing)
                    {
                        var part=next.Sediment[existing];
                        // The display name belongs to the player. Only an actual bean yields four servings.
                        bool groundCoffee=part.Kind=="powder" && part.Id=="coffee_bean";
                        coffee|=groundCoffee;
                        var ejectedParts = groundCoffee
                            ? SplitCoffeePowder(part)
                            : new[] { part };
                        foreach (var ejected in ejectedParts)
                        {
                            var pulp=MakeDrinkResidue(ejected);
                            if (pulp==null) return "无法生成残渣";
                            returns.Add(pulp);
                            ejecting=pulp;
                            if (!MoveItem(pulp,PulpGrid)) return "出渣区已满，原料保留";
                            ejecting=null;
                        }
                        next.Sediment.RemoveAt(existing);
                    }
                }
                foreach(var pair in plan.Inputs)
                {
                    taken.Add(pair);
                    if (!Accessible(pair.Item,pair.Slot)||!pair.Slot.Expel(pair.Item)) return "原料已变，停止加工";
                    if (pair.Item.identifier==PlatedFoodId)
                    {
                        // Give the empty plate its original socket before committing the batch.
                        var empty=ModHelper.SpawnItem(PlateId);
                        if (empty==null) return "无法退盘";
                        returns.Add(empty);
                        ModHelper.SetItemOwnerShip(empty,true);
                        ejecting=empty;
                        if (!MoveItem(empty,pair.Slot)) return "无法退盘";
                        ejecting=null;
                    }
                }
                foreach(var pack in plan.Packs)
                {
                    if(pack.Item.parentInventory is not GameSlotInventory slot || !Spices.Contains(slot) ||
                        !Accessible(pack.Item,slot) || pack.Item.IsTag(DosedTag) || SpiceLeft(pack.Item)!=pack.Left)
                        return "调料已变，请重试";
                    changed.Add(pack);
                    MarkSpice(pack.Item,pack.Price,pack.Left-1);
                    pack.Item.EnableTag(DosedTag,false);
                }
                // Draw once, only after validation, capacity checks and all return slots succeeded.
                if (!TryCommit(next,()=>Drive.Draw())) return "电量不足，原料已退回";
                done=true;
            }
            finally
            {
                ejecting=null;
                if (!done)
                {
                    foreach (var output in returns) { output.parentInventory?.Expel(output); output.Destroy(); }
                    foreach(var pack in changed)
                    {
                        pack.Item.DisableTag(DosedTag,false);
                        MarkSpice(pack.Item,pack.Price,pack.Left);
                    }
                    foreach(var pair in taken)
                        if (pair.Item.parentInventory==null && !pair.Slot.UncheckedAccept(pair.Item))
                            throw new InvalidOperationException("Cannot restore machine ingredient");
                }
            }
            foreach(var pair in taken) pair.Item.Destroy();
            Drive.Completed();
            if (plan.Pressed && next.Volume>oldVolume) WallPreview.CameraEvent("juice_pressed");
            else if (coffee && next.Volume==oldVolume) WallPreview.CameraEvent("coffee_ground");
            else if (blended) WallPreview.CameraEvent("toppings_blended");
            if (Juicer)
            {
                string result=next.Volume>oldVolume ? "榨汁完成，取液后记得收渣" : "已磨粉，从出渣区取走";
                return coffee ? result+"（咖啡豆每颗出 4 份）" : result;
            }
            if(PendingWater(next) is { Length:>0 } left)return left;
            return next.Sediment.Count>0 ? "调制完成，可过滤沉淀或取液" : "调制完成，放入杯瓶取液";
        }
    }
}
#endif
