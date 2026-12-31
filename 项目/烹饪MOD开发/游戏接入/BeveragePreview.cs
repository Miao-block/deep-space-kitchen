#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // The native pour can still be cancelled or shortened. This labels a
    // particular amount without changing the source or intercepting its drag.
    static partial void AppendCupHint(RichTextBuilder text,GameItem cup)
    {
        long before=WaterHelper.GetCurrentCapacityUL(cup);
        if(before==0)text.AddLine($"空杯 {DrinkDetails.TemperatureText(BottleDegrees(cup))}°C · 接液时杯壁随饮品换热");
        if(ItemMouseDragHandler.current is { IsDraggingItem:true } drag &&
            drag.GetCurrentItem() is { } source && CupPourHint(source,cup) is { } hint)
            text.AddLine(hint);
    }

    internal static string? CupPourHint(GameItem source,GameItem cup)
    {
        if(cup.identifier!=DrinkCupId || ReferenceEquals(source,cup) || !CanUseDrinkPort(cup,false) ||
            !CanUseDrinkPort(source,true) || string.IsNullOrEmpty(source.ReadTagString(VesselStateTag)))return null;
        long amount=Math.Min(WaterHelper.GetCurrentCapacityUL(source),WaterHelper.GetFreeCapacity(cup));
        if(amount<=0 || PreviewLooseDrink(source)==null)return null;
        double result=CupTemperature(BottleDegrees(cup),WaterHelper.GetCurrentCapacityUL(cup),BottleDegrees(source),amount);
        return $"转入 {amount/1000m:0.###} mL 预计 {DrinkDetails.TemperatureText(result)}°C";
    }

    internal sealed partial class BeverageMachine
    {
        // Tea and grounds spend free water in slot order. Already dissolved
        // powder cannot use the same water twice, even if the volume is unchanged.
        private static string PendingWater(DrinkBatch batch)
        {
            long water=AvailableWater(batch);
            var waiting=new Dictionary<(string Name,bool Dry),long>();
            foreach(var dose in batch.Sediment.Where(DrinkBatch.CanInfuse).Concat(batch.Seasonings))
            {
                bool seasoning=dose.Kind=="seasoning";
                decimal need=dose.Amount*(seasoning?DrinkTuning.WaterPerPowder:DrinkTuning.DefaultYield);
                long required=(long)decimal.Ceiling(seasoning?DrinkTuning.Stable(need):need);
                long used=Math.Min(water,required);
                water-=used;
                var key=(dose.Name,seasoning);
                if(required>used)waiting[key]=waiting.GetValueOrDefault(key)+required-used;
            }
            return string.Join("、",waiting.Select(p=>$"{p.Key.Name}还需 {p.Value/1000m:0.###} mL 水"+
                (p.Key.Dry?"（可滤回）":"")));
        }

        private static string Packs(IEnumerable<GameSlotInventory> slots,bool alreadyDosed) =>
            string.Join("、",slots.Where(s=>s.childItem is { } p && p.IsTag(DosedTag)==alreadyDosed)
                .GroupBy(s=>s.childItem!.name).Select(g=>$"{g.Key} ×{g.Count()}"));

        private static string OrderHint(FinishedPortion drink)
        {
#if COOKING_DINER
            if(DinerOrdersEnabled && AtCounter() is {isBusinessComplete:false} guest &&
                Meals.TryGetValue(guest.identifier,out var meal) && meal.Drink is { } order)
            {
                string issue=order.Refusal(drink);
                string reminder=guest.identifier==GuestPrefix+Dining.CharterRule.Sponsor ?
                    $"（引荐需 {Dining.CharterRule.SampleScore} 分）":"";
                return $"\n{guest.displayName} · "+(issue==""?"饮品符合要求，需封口":issue)+reminder;
            }
#endif
            return "";
        }

        private static string Forecast(DrinkBatch before,FinishedPortion? drink)
        {
            if(drink==null)return "";
            string result=$"预计 {drink.Score} 分";
            if(before.Volume>0)result=$"{before.Score} → {drink.Score} 分";
            if(drink.DrinkMainAmount>0)
            {
                decimal Tea(string key)=>drink.DrinkTags.GetValueOrDefault(key);
                decimal tea=Math.Max(Tea("茶"),Math.Max(Tea("绿茶"),Tea("红茶")));
                if(tea>0)result+=$" · 茶占主料 {decimal.Truncate(DrinkTuning.Ratio(tea,drink.DrinkMainAmount)*10000)/100:0.##}%";
            }
            if(drink.DrinkJuiceFraction>0)
            {
                decimal juice=drink.DrinkJuiceFraction;
                if(juice<DrinkTuning.FullFruit && juice>=DrinkTuning.FullFruit-.0001m)
                    return result+" · 原汁略低于一半";
                string pct=juice<.0001m?"<0.01":(decimal.Truncate(juice*10000)/100).ToString("0.##");
                result+=$" · 原汁 {pct}%";
                if(before.Volume>0 && DrinkTuning.Ratio(before.Material.DrinkWeights.GetValueOrDefault(DrinkBatch.FruitKey),
                    before.Volume)>=DrinkTuning.FullFruit && drink.DrinkJuiceFraction<DrinkTuning.FullFruit)
                    result+="，低于一半";
            }
            return result;
        }

        // A window refresh must not resimulate an unchanged batch. Only the
        // explanatory text is cached. A click always builds a fresh plan.
        private int? lastMixKey;
        private (string Hint,bool Ready) lastMix;
        internal (string Hint,bool Ready) MixOffer()
        {
            try
            {
                var key=new HashCode();
                key.Add(Batch);key.Add(Speed);key.Add(Quality);
                foreach(var slot in Foods.Concat(Spices))
                {
                    var food=slot.childItem;
                    key.Add(food);
                    if(food==null)continue;
                    key.Add(Accessible(food,slot));key.Add(food.IsTag(DosedTag));
                    key.Add(food.unitValue);
                    if(IsSpicePack(food.identifier))key.Add(SpiceLeft(food));
                }
                key.Add(StoreStation.GetDayCounter());
#if COOKING_DINER
                key.Add(AtCounter()?.identifier);key.Add(AtCounter()?.isBusinessComplete);
#endif
                int stamp=key.ToHashCode();
                if(lastMixKey==stamp)return lastMix;
                var offer=PreviewMix();
                lastMix=offer;lastMixKey=stamp;
                return offer;
            }
            catch(Exception){return ("请检查配料和槽内记录",false);}
        }

        private (string Hint,bool Ready) PreviewMix()
        {
            var plan=new MixPlan(Stage());
            string? issue=Prepare(Method,plan);
            var next=plan.Next;
            var lines=new List<string>();
            if(issue!=null)lines.Add(issue);
            string parked=Packs(Spices,alreadyDosed:true);
            if(parked.Length>0)lines.Add(parked+" 已投过，取出再放可再投");
            if(issue!=null)return (string.Join("\n",lines),false);
            if(Batch.Seasonings.Count>0)lines.Add("先溶槽中余料，本轮不扣调料包");
            else
            {
                string use=Packs(Spices,alreadyDosed:false);
                if(use.Length>0)lines.Add("本次投 "+use);
            }
            if(PendingWater(next) is { Length:>0 } need)lines.Add(need);
            if(next.HasPulp())
                lines.Add("果渣混入后不能单独滤回");
            if(next.Volume>0)
            {
                if(plan.Inputs.Any(p=>IsCupTopping(p.Item)))lines.Add("小料将混入整槽。单杯请拖到右口杯身");
                lines.Add($"调匀 {decimal.Truncate(100*Blend(next)/next.Volume):0}%");
                var flavor=next.Flavor.Where(p=>p.Value>0).OrderByDescending(p=>p.Value).Take(3)
                    .Select(p=>$"{p.Key} {p.Value:0.#}");
                string taste=string.Join(" · ",flavor);
                if(taste.Length>0)lines.Add("调后 "+taste);
                var drink=next.Fill(next.Volume,next.SuggestName());
                if(drink!=null)lines.Add(Forecast(Batch,drink)+OrderHint(drink));
            }
            return (string.Join("\n",lines),true);
        }
        private int? lastBottleKey;
        private (long Amount,string Hint,bool Ready) lastBottle;
        internal (long Amount,string Hint,bool Ready) InletOffer()
        {
            if((Juicer?Vessel:Inlet).childItem is not {} vessel)return (0,"左口进料，封装饮品只可整瓶倒回。",false);
            try
            {
                bool sealedDrink=IsDrinkBottle(vessel);
                var key=new HashCode();
                key.Add(Batch);key.Add(vessel);key.Add(InputDose);key.Add(Accessible(vessel,Juicer?Vessel:Inlet));
                key.Add(vessel.ReadTagString(sealedDrink?DrinkSeal:VesselStateTag));
                key.Add((Juicer?Vessel:Inlet).IsInsertLocked());
                if(!sealedDrink)
                {
                    key.Add(NativeLiquidTemperature(vessel));
                    foreach(int amount in WaterHelper.GetLiquidParts(vessel))key.Add(amount);
                }
#if COOKING_DINER
                key.Add(AtCounter()?.identifier);key.Add(AtCounter()?.isBusinessComplete);
#endif
                int stamp=key.ToHashCode();
                if(lastBottleKey==stamp)return lastBottle;
                var offer=PreviewInlet(vessel,sealedDrink);
                lastBottle=offer;lastBottleKey=stamp;
                return offer;
            }
            catch(Exception){return (0,"请检查瓶内记录",false);}
        }

        private (long Amount,string Hint,bool Ready) PreviewInlet(GameItem vessel,bool sealedDrink)
        {
            if(!Accessible(vessel,Juicer?Vessel:Inlet))return (0,"检查原料瓶和锁定",false);
            long amount;
            var next=Stage();
            if(sealedDrink)
            {
                if(vessel.identifier==EarthColaId)
                {
                    if(!TryVerifyEarthCola(vessel,out string why))return (0,why,false);
                    if((Juicer?Vessel:Inlet).IsInsertLocked())return (0,"瓶位已锁，原瓶保留。",false);
                }
                if(ReadDrinkBottle(vessel) is not {} drink)return (0,"封装记录异常",false);
                amount=drink.WaterMicroliters+drink.OilMicroliters;
                if(!next.AddServing(drink))return (amount,$"需空出 {amount/1000m:0.###} mL，整瓶保留。",false);
            }
            else
            {
                if(!CanUseDrinkPort(vessel,true) || (WaterHelper.GetCurrentCapacityUL(vessel)>0 && !IsCookingLiquid(vessel)))return (0,"请检查瓶内成分",false);
                var snapshot=new NativeVesselSnapshot(vessel);
                amount=Math.Min(InputDose,Math.Min(snapshot.Volume,Batch.Capacity-Batch.Volume));
                if(amount<=0)return (0,Batch.Volume>=Batch.Capacity?"储槽已满":snapshot.Volume==0?"原料瓶已空":"调高进液量",false);
                var parts=WaterHelper.SplitProportionally(snapshot.Parts,(int)amount)
                    .Select((n,i)=>(n,i)).Where(p=>p.n>0)
                    .ToDictionary(p=>Liquid.Liquids[p.i].identifier,p=>(long)p.n);
                var original=ReadVessel(vessel,snapshot);
                var portion=original?.DrinkShare(amount,snapshot.Parts.Where((_,i)=>Liquid.Liquids[i].identifier==Liquid.LIQUID_FAT).Sum(),
                    parts.GetValueOrDefault(Liquid.LIQUID_FAT),snapshot.Temperature);
                if(!next.Receive(parts,BottleDegrees(vessel),portion))return (amount,"成分不适合调饮",false);
            }
            var message=(sealedDrink?"整瓶开封倒回 ":"加入 ")+$"{amount/1000m:0.###} mL，杯瓶留在原位。";
            if(next.Fill(next.Volume,next.SuggestName()) is { } forecast)
                message+="\n"+Forecast(Batch,forecast)+OrderHint(forecast);
            return (amount,message,true);
        }

#if COOKING_DINER
        private (DrinkBatch Batch, long Amount, double Temperature, string Guest)? lastOrder;
        private string outgoingOrder="";
#endif
        private string OrderAfterPour(long amount,double degrees)
        {
#if COOKING_DINER
            if(amount<=0 || AtCounter() is not {isBusinessComplete:false} guest)return "";
            var key=(Batch,amount,degrees,guest.identifier);
            if(lastOrder==key)return outgoingOrder;
            var next=Stage();
            next.Temperature=degrees;
            var drink=next.Fill(amount,next.SuggestName());
            outgoingOrder=drink==null?"":OrderHint(drink);
            lastOrder=key;
            return outgoingOrder;
#else
            return "";
#endif
        }

        internal string OutgoingHint(GameItem? vessel,long amount)
        {
            string top=Juicer?"": "小料拖到右口杯身，只加这杯。空杯先按所选量取液。";
            if(vessel==null)return "右口取液，放空杯或未封口饮品。\n"+top;
            bool hasFruit=CupFruit(vessel)!=null;
            if(!Juicer && vessel.identifier==DrinkCupId)
                top+=hasFruit ? "\n双击杯子拖出水果。汤勺铺左口咸乳，炒勺拌匀。":
                    "\n取液后拖水果到杯沿。汤勺铺左口咸乳，炒勺拌匀。";
            if(LooseVesselHint(vessel) is { } error)return error;
            if(IsDrinkBottle(vessel))return "请取走封装饮品。";
            if(WaterHelper.GetFreeCapacity(vessel)<=0)
            {
                if(hasFruit)return "杯已满，双击杯子拖出水果。";
                if(!Juicer && vessel.identifier==DrinkCupId && !string.IsNullOrEmpty(vessel.ReadTagString(VesselStateTag)))
                    return "杯已满，仍可挂一份水果。";
                return "已装满，请取走。";
            }
            if(amount<=0)return (Batch.Volume==0?"储槽已空。":"选择取液量。")+(vessel.identifier==DrinkCupId?"\n"+top:"");
            double t=BottleDegrees(vessel);
            long before=WaterHelper.GetCurrentCapacityUL(vessel);
            double result=vessel.identifier==DrinkCupId?CupTemperature(t,before,Batch.Temperature,amount):
                vessel.IsTag(TemperedTag)?TemperPhysics.Receive(t,before,Batch.Temperature,amount):
                (t*before+Batch.Temperature*amount)/(before+amount);
            return $"预计接液后 {DrinkDetails.TemperatureText(result)}°C，封口请用包装机。"+
                (before==0?OrderAfterPour(amount,result):"")+
                (vessel.identifier==DrinkCupId && !Juicer?"\n"+top:"");
        }

    }
}
#endif
