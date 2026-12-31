#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    private sealed class MixerView : BeverageView
    {
        private const int PortWidth=68,Width=PortWidth*2+4;
        private readonly MachineryText liquid=Small(" ",Width,13,8),speedName=Small(" ",38,13,8),
            incoming=Small(" ",PortWidth,13,8),outgoing=Small(" ",PortWidth,13,8),
            feedback=Small(" ",Width,13,8);
        private readonly MachineryProgressBar level=new MachineryProgressBar(0f,Width).SetWidth(Width).SetFillWidth(false);
        private readonly MachinerySlider speed,input,output;
        private readonly MachineryButton fill,pour,run;
        internal MixerView(GameItem owner,CookingGameplay.BeverageMachine m):base(owner,m)
        {
            Season=SlotRows(m.Spices,2);
            level.SetColor(new Color32(90,166,187,255));
            speed=Slider(Width-42,2,"低、中、高速分别调匀约 53%、80%、100%，受质量模组影响。",n=>machine.Speed=n);
            speed.SetInt(machine.Speed,false);
            run=Button("调制","start",Width,20);
            input=PortSlider(true);
            output=PortSlider(false);
            pour=Button("加入","in",PortWidth,16);
            fill=Button("取液","out",PortWidth,16);
            Controls=Stack(true,2,liquid,level,
                Stack(false,4,Stack(true,2,NativeSlot(m.Inlet,PortWidth,72),incoming,DoseTrack(input,PortWidth),pour),
                    Stack(true,2,NativeSlot(m.Vessel,PortWidth,72),outgoing,DoseTrack(output,PortWidth),fill)),
                feedback,Stack(false,4,speedName,speed),run);
        }
        private MachinerySlider Slider(int width,int max,string hint,Action<int> apply)
        {
            var slider=new MachinerySlider(0,width).SetFillWidth(false).SetWidth(width).SetRange(0,max,1);
            slider.description=hint;
            slider.onChanged+=value=>
            {
                if (machine.Locked || machine.Error!=null) return;
                apply((int)Math.Round(value));
                machine.Message="";
                Refresh();
            };
            return slider;
        }
        private MachinerySlider PortSlider(bool into)
        {
            string hint=into ? "滚轮每次调 5 mL。最右端全部加入。封装饮品只可整瓶倒回。"
                : "滚轮每次调 5 mL。最右端装到杯瓶满或储槽空。";
            var slider=Slider(PortWidth,1,hint,n=>
            {
                if(into && machine.Inlet.childItem is { } bottle && CookingGameplay.IsDrinkBottle(bottle))return;
                long dose=Selected(n,Limit(into));
                if (into) machine.InputDose=dose;
                else machine.OutputDose=dose;
            });
            BindWheelStep(slider,()=>CanAdjustPort(into));
            return slider;
        }
        private long Limit(bool into)
        {
            var item=(into?machine.Inlet:machine.Vessel).childItem;
            if (item==null || !CookingGameplay.CanUseDrinkPort(item,into)) return 0;
            return into ? Math.Min(machine.Batch.Capacity-machine.Batch.Volume,(long)WaterHelper.GetCurrentCapacityUL(item))
                : Math.Min(machine.Batch.Volume,(long)WaterHelper.GetFreeCapacity(item));
        }
        private static int Steps(long limit) => (int)((limit+4999)/5000);
        private static long Selected(int n,long limit) => n>=Steps(limit)?long.MaxValue:5000L*n;
        private bool CanAdjustPort(bool into)
        {
            var slot=into?machine.Inlet:machine.Vessel;
            if (!Window.IsVisible() || machine.Locked || machine.Error!=null ||
                slot.childItem is not { } item || !ReferenceEquals(item.parentInventory,slot) ||
                CookingGameplay.IsDrinkBottle(item) || slot.IsRemoveLocked() || ItemPinHelper.IsPinned(item) || !item.MayRemove() || item.MaxNumRemove()<1)
                return false;
            // A bottle may have changed since the last panel refresh.
            long cap=Limit(into);
            var slider=into?input:output;
            long dose=into?machine.InputDose:machine.OutputDose;
            return cap>0 && slider.max==Steps(cap) && slider.GetInt()==Position(dose,cap);
        }
        private static int Position(long dose,long cap)=>dose>=cap?Steps(cap):(int)(dose/5000);
        private void ShowPort(bool into)
        {
            var slider=into?input:output;
            var item=(into?machine.Inlet:machine.Vessel).childItem;
            long cap=Math.Max(0,Limit(into));
            int steps=Steps(cap);
            bool ready=item!=null && CookingGameplay.IsDrinkBottle(item);
            long dose=into?machine.InputDose:machine.OutputDose;
            int position=Position(dose,cap);
            if(slider.max!=Math.Max(1,steps))slider.SetRange(0,Math.Max(1,steps),1);
            if(slider.GetInt()!=position)slider.SetInt(position,false);
            bool disabled=machine.Error!=null || ready || cap==0;
            if(slider.isDisabled!=disabled)slider.SetDisabled(disabled);
            bool whole=into && ready;
            if(into)HideTrack(slider,whole);
            var btn=into?pour:fill;
            var inlet=into?machine.InletOffer():default;
            long amount=into?inlet.Amount:Math.Min(cap,dose);
            string label=into?(whole?"整瓶倒回":"倒入槽内"):"装入杯瓶";
            if(btn.text!=label)btn.SetText(label);
            UpdateText(into?incoming:outgoing,item==null?(into?"原料瓶":"出杯口"):ready&&!into?"已封装":Ml(amount));
            string hint=into?inlet.Hint:machine.OutgoingHint(item,amount);
            string? problem=machine.Error??(item==null || (into?!inlet.Ready:disabled || dose==0)?hint:null);
            Command(btn,problem,problem==hint?(into?"左口进料。":"右口取液。"):hint);
        }
        internal override void Refresh()
        {
            base.Refresh();
            var b=machine.Batch;
            bool blocked=machine.Error!=null;
            string? error=machine.PowerError;
            if(speed.isDisabled!=blocked)speed.SetDisabled(blocked);
            var offer=machine.MixOffer();
            UpdateText(speedName,machine.Speed==0?"低速":machine.Speed==1?"中速":"高速");
            UpdateText(liquid,$"{Ml(b.Volume)} / {Capacity((int)(b.Capacity/1000))}   {Core.DrinkDetails.TemperatureText(b.Temperature,true)}°C");
            int end=offer.Hint.IndexOf('\n');
            string next=end<0?offer.Hint:offer.Hint.Substring(0,end);
            if(next.StartsWith("已调匀") && machine.Vessel.childItem?.identifier==CookingGameplay.DrinkCupId)
                next="小料拖到右口杯身，只加这一杯";
            var drag=ItemMouseDragHandler.current;
            if(drag?.IsDraggingItem==true && KitchenRelease.ActiveGroup==null &&
                drag.GetCurrentItem() is GameItemElement tool &&
                tool.identifier is CookingGameplay.LadleId or CookingGameplay.SpatulaId &&
                machine.Vessel.childItem is {identifier:CookingGameplay.DrinkCupId} cup &&
                FrontObjectAt(tool,KitchenInput.Position)?.GetComponent<TreeNodeRender>() is { } node &&
                (ReferenceEquals(node.FindParentElement(),cup) ||
                    ReferenceEquals(node.FindParentElement<GameInventory>(),machine.Vessel)))
                UpdateText(feedback,Compact(machine.LayerOffer(tool,cup).Hint,17));
            else UpdateText(feedback,Readout(Compact(error??next,17),17));
            level.SetValue(b.Capacity>0?(float)b.Volume/b.Capacity:0f);
            ShowPort(true);
            ShowPort(false);
            var flavor=string.Join(" · ",b.Flavor.OrderByDescending(p=>p.Value).Take(3)
                .Select(p=>p.Key+" "+p.Value.ToString("0.#")));
            string plan=offer.Ready?machine.Drive.EnergyQuote():"本轮不耗电";
            string? stop=machine.Error??error??(!offer.Ready?offer.Hint:null);
            Command(run,stop,(stop!=offer.Hint?offer.Hint+"\n":"")+plan+$" · 调匀 {Math.Clamp(machine.Quality,-100,100):+0;-0;0}%"+
                $"\n油 {Ml(b.OilVolume)} · 水相 {Ml(b.WaterVolume)} · 沉淀 {b.Sediment.Count} · 未溶 {b.Seasonings.Count}\n"+
                (flavor.Length>0?flavor:"茶、乳粉或果料放配料格。干豆、谷物先磨粉。"));
        }
    }
}
#endif
