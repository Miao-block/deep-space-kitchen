#if COOKING_WALL
using UnityEngine;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    // GraphNodeStorage order is independent of the operator-facing arrangement.
    // The native panel gathers children through MachineryContainer.CollectStorage.
    private sealed class DrinkGroup : MachineryStack, MachineryContainer
    {
        private readonly GraphNodeStorage[] nodes;
        public DrinkGroup(PixelElement content,params GraphNodeStorage[] order):base(true,0)
        {
            nodes=order;
            Add(content);
        }
        void MachineryContainer.CollectStorage(List<GraphNodeStorage> result)=>result.AddRange(nodes);
    }

    internal static PixelWindow CreateDrinkWindow(GameItem owner,CookingGameplay.BeverageMachine m)
    {
        BeverageView view=m.Juicer ? new JuicerView(owner,m) : new MixerView(owner,m);
        var panels=new List<MachineryPanel>{
            MachineHelper.Panel(m.Juicer?"入料口":"配料",new DrinkGroup(view.Food,m.Foods),"drink_food",false)
        };
        if(!m.Juicer)
            panels.Add(MachineHelper.Panel("调料",new DrinkGroup(view.Season,
                m.Spices.Cast<GraphNodeStorage>().Append(m.Output).ToArray()),"drink_spices",false));
        panels.Add(MachineHelper.Panel(m.Juicer?"压榨机":"调饮槽",
            new DrinkGroup(view.Controls,m.Vessel),"drink_controls",false));
        panels.Add(MachineHelper.PowerPanel(m.Battery));
        if(m.Juicer)
        {
            panels.Add(MachineHelper.Panel("模组",m.Modules,"modules",true));
            panels.Add(MachineHelper.Panel("出渣区",new DrinkGroup(MachineHelper.WrapInIntake(m.PulpGrid),
                m.PulpGrid,m.FilterSlot),"press_output",false));
        }
        else
            panels.Add(MachineHelper.Panel("模组",new DrinkGroup(MachineHelper.WrapInIntake(m.Modules),
                m.Modules,m.Inlet,m.FilterSlot),"modules",false));
        var w=MachineHelper.CreateMachineryWindow(true,m.Juicer?new[]{2,3,0,1,4}:new[]{3,4,0,1,2},panels.ToArray());
        w.SetTitle(owner.name);
        Attach(w,view);
        return w;
    }

    private abstract class BeverageView : WindowView
    {
        protected readonly CookingGameplay.BeverageMachine machine;
        internal readonly MachineryStack Food;
        internal MachineryStack Season=null!,Controls=null!;
        private readonly MachineryButton filter;
        private readonly MachineryText remaining=Small(" ",60,12,8);
        private readonly MachineryProgressBar wear=new MachineryProgressBar(0f,56).SetWidth(56).SetFillWidth(false);
        private float until;
        private string observed="";
        protected BeverageView(GameItem owner,CookingGameplay.BeverageMachine line):base(owner)
        {
            machine=line;
            filter=Button("过滤","scoop",60,20);
            var lower=Stack(true,3,wear,remaining);
            if(!line.Juicer)lower.Add(Small("滤渣",60,12,8));
            Food=Stack(true,4,SlotRows(line.Foods,3),
                Stack(false,6,NativeSlot(line.FilterSlot,56,24),filter),
                line.Juicer?lower:Stack(false,22,lower,NativeSlot(line.Output)));
        }

        // A sealed product is always returned as a whole. Keep the slider's
        // space when it is hidden so the nearby transfer button cannot jump.
        protected static MachineryStack DoseTrack(MachinerySlider slider,int width)
        {
            var space=Stack(true,0,slider);
            space.ResizePixels(width,8);
            return space;
        }
        protected MachineryButton Button(string name,string key,int w,int h) =>
            new MachineryButton(name,()=>{machine.Act(key);until=Time.unscaledTime+2;Refresh();},w,h).SetFillWidth(false);
        protected string Readout(string normal,int limit)
        {
            if(machine.Message!=observed)
            {
                observed=machine.Message;
                until=Time.unscaledTime+2;
            }
            string? hint=machine.Error??(Time.unscaledTime<until?machine.Message:null);
            return string.IsNullOrEmpty(hint)?normal:Compact(hint,limit);
        }
        protected static void HideTrack(MachinerySlider slider,bool hide)
        {
            if(slider.handler!=null && slider.handler.gameObject is { } track && track.activeSelf==hide)
                track.SetActive(!hide);
        }
        protected static string Ml(long ul)=>ul<1000?Amount(ul):$"{ul/1000m:0.###} mL";
        internal override void Refresh()
        {
            var cloth=machine.FilterSlot.childItem;
            int life=cloth==null?0:DurabilityHelper.GetRealDurability(cloth);
            wear.SetValue(Math.Clamp(life/1000f,0,1));
            UpdateText(remaining,cloth==null?"韧棉织物":$"{life}/1000");
            var offer=machine.FilterOffer();
            Command(filter,machine.Error??(!offer.Ready?offer.Hint:null),
                (offer.Ready?offer.Hint+"。":"")+"韧棉织物每次过滤一份。"+(machine.Juicer?"自动出渣不耗滤布。":"先取走上次的滤渣。"));
        }
    }

    private sealed class JuicerView : BeverageView
    {
        private const int Width=118;
        private readonly MachineryText amount=Small(" ",Width,13,8),dose=Small(" ",74,13,8);
        private readonly MachineryProgressBar level=new MachineryProgressBar(0f,Width).SetWidth(Width).SetFillWidth(false);
        private readonly MachineryButton run,fill,pour;
        private readonly MachinerySlider measure;
        internal JuicerView(GameItem owner,CookingGameplay.BeverageMachine m):base(owner,m)
        {
            level.SetColor(new Color32(90,166,187,255));
            run=Button("榨汁 / 磨粉","start",Width,20);
            fill=Button("取汁","out",57,18);
            pour=Button("倒回","in",57,18);
            measure=new MachinerySlider(0,74).SetFillWidth(false).SetWidth(74).SetRange(0,7,1);
            measure.description="从 5 mL 到 750 mL，最右取全部。取汁和倒回共用定量。";
            measure.SetInt(m.Measure==0?7:m.Measure-1,false);
            measure.onChanged+=value=>{
                if(machine.Locked || machine.Error!=null ||
                    machine.Vessel.childItem is { } item && CookingGameplay.IsDrinkBottle(item))return;
                machine.Measure=((int)Math.Round(value)+1)%8;
                Refresh();
            };
            Controls=Stack(true,4,amount,level,run,
                Stack(false,4,NativeSlot(m.Vessel,40,72),Stack(true,4,dose,DoseTrack(measure,74))),
                Stack(false,4,fill,pour));
        }
        internal override void Refresh()
        {
            base.Refresh();
            var b=machine.Batch;
            var bottle=machine.Vessel.childItem;
            bool blocked=machine.Error!=null;
            bool sealedDrink=bottle!=null && CookingGameplay.IsDrinkBottle(bottle);
            bool canTake=bottle!=null && CookingGameplay.CanUseDrinkPort(bottle,false) && b.Volume>0 && WaterHelper.GetFreeCapacity(bottle)>0;
            var whole=sealedDrink?machine.InletOffer():default;
            bool canPour=bottle!=null && (sealedDrink?whole.Ready:b.Volume<b.Capacity && WaterHelper.GetCurrentCapacityUL(bottle)>0);
            bool disabled=blocked || sealedDrink;
            if(measure.isDisabled!=disabled)measure.SetDisabled(disabled);
            HideTrack(measure,sealedDrink);
            string label=sealedDrink?"整瓶倒回":"倒回";
            if(pour.text!=label)pour.SetText(label);
            var pressError=machine.Error??machine.PowerError??(machine.SolidCount==0?"放入食材":!machine.FitsPressOutput?"出渣区空间不足":null);
            UpdateText(amount,Readout($"{Ml(b.Volume)} / {Capacity((int)(b.Capacity/1000))}",14));
            level.SetValue(b.Capacity>0?(float)b.Volume/b.Capacity:0);
            UpdateText(dose,sealedDrink?Ml(whole.Amount):machine.Dose==long.MaxValue?"全部":Ml(machine.Dose));
            Command(run,pressError,machine.Drive.EnergyQuote()+$" · 鲜料榨汁，干豆磨粉。待榨 {machine.SolidCount} 件，出汁增益 {DrinkTuning.PressBonus(machine.Quality):+0%;-0%;0%}。出渣 {machine.PulpGrid.childItems.Count} 件。");
            string? takeError=machine.Error??(canTake?null:bottle==null?"放入杯瓶":sealedDrink?"已封口":b.Volume<=0?"储槽已空":
                WaterHelper.GetFreeCapacity(bottle)<=0?"容器已满":CookingGameplay.LooseVesselHint(bottle)??"检查杯瓶和锁定");
            Command(fill,takeError,canTake?machine.OutgoingHint(bottle,Math.Min(machine.Dose,Math.Min(b.Volume,WaterHelper.GetFreeCapacity(bottle!)))):
                "把汁液装入杯瓶，封口请用包装机。");
            string? pourError=machine.Error??(canPour?null:bottle==null?"放入杯瓶":sealedDrink?whole.Hint:b.Volume>=b.Capacity?"储槽已满":"容器已空");
            Command(pour,pourError,sealedDrink?(whole.Ready?whole.Hint:"封装饮品只能整瓶倒回。"):
                "将瓶内液体倒回储槽。"+(canPour?$"瓶内 {Ml(WaterHelper.GetCurrentCapacityUL(bottle!))}。":""));
        }
    }
}
#endif
