#if COOKING_WALL
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    internal static PixelWindow CreateMincerWindow(GameItem owner,CookingGameplay.MincerMachine mincer)
    {
        var view=new MincerView(owner,mincer);
        var window=MachineHelper.CreateMachineryWindow(true,new[]{1,2,0,3},
            MachineHelper.Panel("入料口",view.InputPanel,"mincer_input",false),
            MachineHelper.PowerPanel(mincer.Battery),
            MachineHelper.Panel("模组",mincer.Modules,"modules",true),
            MachineHelper.Panel("出料区",mincer.OutputGrid,"mincer_output",true));
        window.SetTitle(owner.name);
        Attach(window,view);
        return window;
    }

    private sealed class MincerView : WindowView
    {
        private readonly CookingGameplay.MincerMachine mincer;
        private readonly MachineryButton run;
        private readonly MachineryText status=Small(" ",122,13,8);
        internal readonly MachineryStack InputPanel;
        private float until;
        internal MincerView(GameItem owner,CookingGameplay.MincerMachine machine):base(owner)
        {
            mincer=machine;
            var grid=SlotRows(mincer.Inputs,3);
            run=new MachineryButton("绞馅",()=>{
                mincer.Act("start");until=Time.unscaledTime+2;Refresh();
            },122,20).SetFillWidth(false);
            InputPanel=Stack(true,4,grid,run,status);
        }
        internal override void Refresh()
        {
            var reason=mincer.Error??mincer.PowerError;
            string? blocked=reason??(mincer.InputCount==0?"放入食材":!mincer.FitsOutput?"出料区空间不足":null);
            var label=mincer.HasTrashModule?"绞馅 / 粉碎":"绞馅";
            if(run.text!=label)run.SetText(label);
            string hint=mincer.Drive.EnergyQuote()+" · 可绞肉、菜、果及成品菜，空盘留在原格。"+
                (mincer.HasTrashModule?"已装垃圾模组，可粉碎杂物。":"粉碎杂物需垃圾搅拌模组。");
            Command(run,blocked,hint);
            UpdateText(status,Compact(reason??(Time.unscaledTime<until?mincer.Message:
                mincer.InputCount==0?" ":$"待绞 {mincer.InputCount} 件"),15));
        }
    }
}
#endif
