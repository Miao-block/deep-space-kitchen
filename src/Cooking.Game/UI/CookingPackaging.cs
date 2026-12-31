using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static bool IsPackagerOnCounter(GameItem packager)=>
        packager.identifier==PackagerId && IsCounter(packager);
    internal static int SealChoice(GameItem wok)=>Math.Clamp(wok.ReadTagInt(PortionChoiceTag),0,4);
}

internal static partial class CookingUi
{
    internal static PixelWindow CreatePackagerWindow(GameItem packager,GameSlotInventory slot)
    {
        var view=new PackagerView(packager,slot);
        var panels=new List<MachineryPanel>
        {
            MachineHelper.Panel("锅位",slot,"cooking_packager_slot",true).SetMinWidth(85),
            MachineHelper.Panel("真空辐照",view.Controls,"cooking_packager_controls",false)
        };
#if COOKING_WALL
        panels.Add(MachineHelper.PowerPanel(view.Drive.Battery));
        panels.Add(MachineHelper.Panel("模组",view.Drive.Modules,"modules",true));
        panels.Add(MachineHelper.Panel("杯瓶",view.DrinkPanel,"cooking_seal_bottle",false));
        var window=MachineHelper.CreateMachineryWindow(true,new[]{2,3,0,1,4},panels.ToArray());
#else
        var window=MachineHelper.CreateMachineryWindow(true,panels.ToArray());
#endif
        window.SetTitle("真空辐照包装机");
        Attach(window,view);
        return window;
    }

    private sealed class PackagerView : WindowView
    {
        private readonly GameSlotInventory slot;
        private readonly MachineryText portions=Small(" ",104,14,9),status=Small(" ",104,14,8);
        private readonly MachinerySlider selector;
        private readonly MachineryButton package,packageAll;
        private float statusUntil;
        internal readonly MachineryStack Controls;
#if COOKING_WALL
        internal readonly CookingGameplay.MachineDrive Drive;
        internal readonly MachineryStack DrinkPanel;
        private readonly GameSlotInventory vessel=new(4,4,false,false){identifier=ModEntry.Id+".seal_bottle"};
        private readonly MachineryText drinkInfo=Small(" ",72,14,8);
        private readonly MachineryButton sealDrink;
        private bool sealing;
#endif
        internal PackagerView(GameItem packager,GameSlotInventory slot):base(packager)
        {
            this.slot=slot;
            selector=new MachinerySlider(0,104).SetFillWidth(false).SetWidth(104).SetRange(0,4,1);
            selector.description="最左按食材量自动分份，其余依次为 1 至 4 份。取第一份后锁定。";
            selector.onChanged+=value=>{
                if(slot.childItem is not { } wok || CookingGameplay.HasPendingServings(wok))return;
                CookingGameplay.SetPortionCount(wok,(int)Math.Round(value));Refresh();
            };
            package=new MachineryButton("封一份",()=>Package(false),104,18).SetFillWidth(false);
            packageAll=new MachineryButton("全封",()=>Package(true),104,18).SetFillWidth(false);
            Controls=Stack(true,3,portions,selector,package,packageAll,status);
#if COOKING_WALL
            Drive=new CookingGameplay.MachineDrive(packager,1,CookingGameplay.MachineDrive.StandardSealPower);
            bool Accept(GameItem i)=>ReferenceEquals(i,vessel.childItem) ||
                (!sealing && vessel.childItem==null && CookingGameplay.PackagingVessel(i));
            vessel.maxSlotAddItemFunc=(i,_,_)=>Accept(i)?1:0;
            vessel.mayInventoryAddItemFunc=(i,_)=>Accept(i);
            vessel.maxSlotAmountItemFunc=(_,_,_)=>1;
            sealDrink=new MachineryButton("封口",SealBottle,72,18).SetFillWidth(false);
            DrinkPanel=Stack(true,2,MachineHelper.WrapInIntake(vessel),drinkInfo,sealDrink);
#endif
        }

        private void Notice(string message)
        {
            statusUntil=Time.unscaledTime+3;
            UpdateText(status,Compact(message,12));
        }
#if COOKING_WALL
        private void SealBottle()
        {
            if(sealing)return;
            sealing=true;
            try{Notice(CookingGameplay.SealDrinkInPlace(Item,vessel,Drive));}
            finally{sealing=false;Refresh();}
        }
#endif
        private void Package(bool all)
        {
            if(slot.childItem is not { } wok)return;
            CookingGameplay.TryFinish(wok,true,Item,out string message,all);
            Notice(message);Refresh();
        }

        internal override void Refresh()
        {
            var wok=slot.childItem;
            bool ready=GeneralHelper.IsItemEffectivelyOwned(Item) && CookingGameplay.IsPackagerOnCounter(Item);
            int available=wok==null?0:CookingGameplay.AvailablePortionCount(wok);
            bool locked=wok!=null && CookingGameplay.HasPendingServings(wok);
            int choice=wok==null?0:CookingGameplay.SealChoice(wok);
            if(selector.GetInt()!=choice)selector.SetInt(choice,false);
            bool disabled=!ready || available<=0 || locked;
            if(selector.isDisabled!=disabled)selector.SetDisabled(disabled);
            UpdateText(portions,wok==null?"分装":locked?$"余 {available} 份":choice==0?$"自动 · {available} 份":$"{available} 份");
            string? warn=!ready?"请放到柜台或工作台":null;
            string? cannotSeal=warn??(wok==null?"先放入锅具":available<=0?"锅内暂无成品":null);
            string? batchError=null;
            string oneTip="封装一份，余份留在锅中。";
            string allTip="将锅内所有余份逐袋封装。";
#if COOKING_WALL
            var bottle=vessel.childItem;
            var reason=CookingGameplay.DrinkSealProblem(Item,vessel,Drive);
            UpdateText(drinkInfo,bottle==null?" ":CookingGameplay.IsDrinkBottle(bottle)?"已封装":
                $"{WaterHelper.GetCurrentCapacityUL(bottle)/1000m:0.##}mL {CookingGameplay.BottleDegrees(bottle):0}°");
            int seal=CookingGameplay.MachineDrive.SealBonus(Drive.Quality);
            string info=$"作业 {Drive.Rate}% · 封口品相 {seal:+0;-0;0}%";
            var error=Drive.Problem();
            cannotSeal??=error;
            batchError=available>1?Drive.Problem(available):null;
            oneTip+="\n"+Drive.EnergyQuote()+" · "+info;
            if(available>1)allTip+="\n"+Drive.EnergyQuote(available)+" · "+info;
            Command(sealDrink,sealing?"封装中":reason,"原瓶封口，锁定当前温度。\n"+Drive.EnergyQuote()+" · "+info);
            warn??=error??(bottle!=null && !CookingGameplay.IsDrinkBottle(bottle)?reason:null);
#endif
            Command(packageAll,cannotSeal??(available<=1?"仅剩一份，请用「封一份」":batchError),allTip);
            Command(package,cannotSeal,oneTip);
            if(Time.unscaledTime>=statusUntil)
                UpdateText(status,Compact(warn??(wok!=null && available==0?"锅内暂无成品":" "),12));
        }
    }
}
