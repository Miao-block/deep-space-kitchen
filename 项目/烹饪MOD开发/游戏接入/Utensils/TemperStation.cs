#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string TemperId="cooking_temper_station";
    private const string TemperedTag=ModEntry.Id+".tempered.v1";

    private static GameItem MakeTemperStation()
    {
        var machine=MakeTool(TemperId,"预温机",
            "空盘、空杯瓶可先预热或预冷。未封口的饮料可直接调温，封口后温度固定。").SetValue(135);
        machine.SetStack(1);
        machine.SetContentWindow(CookingUi.TemperWindow(machine));
        return machine;
    }

    internal static bool CanTemper(GameItem i) => i!=null && i.unitCount==1 &&
        !IsDrinkBottle(i) && !IsFinishedFood(i) && (i.identifier==PlateId ||
        (i.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) && !i.IsTag("STANDARD_MACHINE_TAG") &&
        !Oils.ContainsKey(i.identifier) && !IsWok(i) && !IsSeasoning(i)));

    internal static string? TemperProblem(GameItem machine, GameSlotInventory slot,MachineDrive drive,int target)
    {
        if (!IsCounter(machine) || !GeneralHelper.IsItemEffectivelyOwned(machine)) return "请放在工作台或柜台上";
        if (slot.childItem is not { } i) return "放入空盘或未封口的杯瓶";
        if (!CanTemper(i) || !ReferenceEquals(i.parentInventory,slot) ||
            !GeneralHelper.IsItemEffectivelyOwned(i) || ItemPinHelper.IsPinned(i) || slot.IsRemoveLocked())
            return "请检查容器、封口和锁定";
        var limits=DrinkTemperatureLimits(i);
        if (target<limits.Min || target>limits.Max) return $"可调 {limits.Min}~{limits.Max} °C";
        if ((i.identifier==DrinkCupId || i.IsTag(TemperedTag)) && NativeLiquidTemperature(i)==target) return "已到目标温度";
        return drive.Problem();
    }

    internal static void ApplyTemper(GameItem machine,GameSlotInventory slot,MachineDrive drive,int target)
    {
        if (ItemMouseDragHandler.current?.IsDraggingItem==true || target<TemperPhysics.Cold ||
            target>TemperPhysics.Hot || TemperProblem(machine,slot,drive,target)!=null) return;
        var i=slot.childItem!;
        bool marked=i.IsTag(TemperedTag), hadTemp=i.IsTag(ChemicalHelper.CONTAINER_TEMP_TAG);
        double old=NativeLiquidTemperature(i);
        bool done=false;
        try
        {
            i.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG,t=>t.Enable().SetDouble(target),false);
            i.EnableTag(TemperedTag,false);
            if (ReferenceEquals(i,slot.childItem) && i.IsTag(TemperedTag) &&
                NativeLiquidTemperature(i)==target && drive.Draw()) done=true;
        }
        finally
        {
            if (!done)
            {
                if (!marked) i.DisableTag(TemperedTag,false);
                if (hadTemp) i.ModifyTag(ChemicalHelper.CONTAINER_TEMP_TAG,t=>t.Enable().SetDouble(old),false);
                else i.DisableTag(ChemicalHelper.CONTAINER_TEMP_TAG,false);
            }
        }
        if (!done) return;
        // A failed draw retains both the previous temperature and the chilled recipe.
        if (i.identifier == BowlId) ThawJelly(i, Math.Max(old, target));
        drive.Completed();
    }
}

internal static partial class CookingUi
{
    internal static PixelWindow TemperWindow(GameItem item)
    {
        var v=new TemperView(item);
        var w=MachineHelper.CreateMachineryWindow(true,new[]{1,2,0,3},
            MachineHelper.Panel("盘 / 杯瓶",v.Slot,"temper_input",true),
            MachineHelper.PowerPanel(v.Drive.Battery),
            MachineHelper.Panel("模组",v.Drive.Modules,"modules",true),
            MachineHelper.Panel("预温",v.Controls,"temper_control",false));
        w.SetTitle(item.name);
        Attach(w,v);
        return w;
    }

    private sealed class TemperView : WindowView
    {
        internal readonly CookingGameplay.MachineDrive Drive;
        internal readonly GameSlotInventory Slot=new(4,4,false,false){identifier=ModEntry.Id+".temper_input"};
        internal readonly MachineryStack Controls;
        private const int Width=118;
        private readonly MachineryText readout=Small(" ",Width),status=Small(" ",Width,14,8);
        private readonly MachineryButton apply;
        private readonly MachinerySlider dial;
        private readonly MachineryText low=Small(" ",86,12,8),high=Small(" ",32,12,8);
        private int min=TemperPhysics.Cold,max=TemperPhysics.Hot;
        private int target=10;
        private bool busy;

        internal TemperView(GameItem item):base(item)
        {
            Drive=new CookingGameplay.MachineDrive(item,1,10);
            Slot.mayInventoryAddItemFunc=(i,_)=>CookingGameplay.CanTemper(i) && GeneralHelper.IsItemEffectivelyOwned(i);
            Slot.maxSlotAddItemFunc=(_,_,_)=>1;
            Slot.maxSlotAmountItemFunc=(_,_,_)=>1;
            dial=new MachinerySlider(0,Width).SetFillWidth(false).SetWidth(Width)
                .SetRange(0,TemperPhysics.Hot-TemperPhysics.Cold,1);
            dial.SetInt(target-TemperPhysics.Cold,false);
            dial.description="向左制冷，向右加热。空容器和新装入的食物会交换热量。";
            dial.onChanged+=n=>{target=Math.Clamp(min+(int)Math.Round(n),min,max);Refresh();};
            apply=new MachineryButton("预温",()=>
            {
                if (busy) return;
                busy=true;
                try { CookingGameplay.ApplyTemper(item,Slot,Drive,target); }
                finally { busy=false; Refresh(); }
            },Width,18);
            Controls=Stack(true,3,readout,dial,Stack(false,0,low,high),apply,status);
        }

        internal override void Refresh()
        {
            var i=Slot.childItem;
            var (lo,hi)=i==null?(TemperPhysics.Cold,TemperPhysics.Hot):CookingGameplay.DrinkTemperatureLimits(i);
            if(lo!=min || hi!=max)
            {
                min=lo;max=hi;
                target=Math.Clamp(target,min,max);
                dial.SetRange(0,max-min,1);
                dial.SetInt(target-min,false);
            }
            UpdateText(low,$"{min}°C");
            UpdateText(high,$"{max}°C");
            var problem=CookingGameplay.TemperProblem(Item,Slot,Drive,target);
            double current=i==null ? 26 : CookingGameplay.BottleDegrees(i);
            UpdateText(readout,$"{(i==null?"—":Core.DrinkDetails.TemperatureText(current)+" °C")} → {target} °C");
            string hint=Drive.EnergyQuote()+$" · 隔热 {1-TemperPhysics.EnergyFactor(Drive.Quality):+0%;-0%;0%}。放入空盘、杯瓶或未封口的饮品，调温后取出。";
            Command(apply,busy?"调温中":problem,hint);
            UpdateText(status,i==null?" ":Compact(problem??" ",14));
            string label=i==null || current==target?"预温":current>target?"制冷":"加热";
            if (apply.text!=label) apply.SetText(label);
        }
    }
}
#endif
