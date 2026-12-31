#if COOKING_WALL
using ProbablyStolenCooking.Core;
using System.Runtime.CompilerServices;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static readonly ConditionalWeakTable<GameItem, MachineDrive> kitchenDrives=new();

    // Append the physical nodes, preserving every old save's childItemInventoryNode.
    // Native helpers address battery and module bay as logical nodes 0 and 1.
    [HarmonyLib.HarmonyPatch(typeof(MachineHelper),nameof(MachineHelper.GetBodyStorage))]
    private static class KitchenMachineOrder
    {
        private static void Prefix(GameItem machine,ref int index)
        {
            if (machine!=null && kitchenDrives.TryGetValue(machine,out var drive))
                index=drive.StorageIndex(index);
        }
    }

    internal sealed class MachineDrive
    {
        internal const int StandardSealPower=10;
        internal const string Stage0="10000010001000001110000010001000001";
        internal const string Stage1="10000010000000000000000000001000001";
        internal const string Stage2="00000000000000000000000000000000000";
        private const string DriveVersion=ModEntry.Id+".drive.v1";
        private const string Upgrade="MODULE_UPGRADE_STAGE_INT";
        private readonly GameItem owner;
        private readonly int oldSlots,basePower;
        internal readonly GameSlotInventory Battery;
        internal readonly GameGridInventory Modules;
        internal int Rate => Math.Clamp(owner.ReadTagInt("CURRENT_PROCESSING_SPEED_TAG"),0,1000);
        internal int Quality => owner.ReadTagInt("TOTAL_PERCENTAGE_QUALITY_BONUS_INT");
        // All machines complete on click. Performance means work per power unit;
        // efficiency modifies the native draw first. Even extreme bonuses cost >= 1.
        internal int Power => Rate<=0 ? 0 : Math.Max(1,(int)Math.Ceiling(100d*
            Math.Clamp(MachineryHelper.GetMachinePowerUsage(owner),1,1000000)/Rate*
            (owner.identifier==TemperId ? TemperPhysics.EnergyFactor(Quality) : 1d)));

        internal MachineDrive(GameItem machine,int oldSlots,int power)
        {
            owner=machine;
            this.oldSlots=oldSlots;
            basePower=power;
            kitchenDrives.Add(machine,this);
            MachineryHelper.InitMachinery(machine,power,false);
            machine.EnableTag("STANDARD_MACHINE_TAG",false);
            machine.EnableTag(DriveVersion,false);
            var key=machine.identifier==TemperId?".temper":machine.identifier==MincerId?".mincer":oldSlots==1?".sealer":machine.identifier==JuicerId?".press":".mixer";
            Battery=new GameSlotInventory(1,2,false,false){identifier=ModEntry.Id+key+"_battery"};
            Modules=new GameGridInventory(Stage0,7){identifier=ModEntry.Id+key+"_modules"};
            MachineHelper.SetupBatterySlot(Battery,machine);
            MachineHelper.SetupModuleBay(Modules,machine,null,new[]{"MODULE_TYPE_UNIVERSAL"});
            machine.onLoaded+=_=>Load();
            Refresh();
        }

        internal int StorageIndex(int index) => index<0 || index>=oldSlots+2 ? index :
            index<2 ? index+oldSlots : index-2;

        private void Load()
        {
            int stage=Math.Clamp(owner.ReadTagInt(Upgrade),0,2);
            // The old 5x5 press could hold modules in cells closed by the stock mask.
            // Grandfather occupied legacy presses without relocating anybody's modules.
            if (!owner.IsTag(DriveVersion) && owner.identifier==JuicerId && Modules.childItems.Count!=0) stage=2;
            if (!owner.IsTag("machinery")) MachineryHelper.InitMachinery(owner,basePower,false);
            owner.EnableTag("STANDARD_MACHINE_TAG",false);
            owner.EnableTag("MACHINE_RECHARGABLE_TAG",false);
            owner.EnableTag(DriveVersion,false);
            owner.ModifyTag(Upgrade,t=>t.Enable().SetInt(stage),false);
            Modules.SetShape(stage==0?Stage0:stage==1?Stage1:Stage2,7);
            Refresh();
            owner.contentWindow?.Validate();
        }

        private void Refresh()
        {
            owner.ModifyTag("BASE_PROCESSING_SPEED_TAG",t=>t.Enable().SetInt(100),false);
            owner.ModifyTag("MACHINERY_DRAWN_POWER_BASE",t=>t.Enable().SetInt(basePower),false);
            ModuleHelper.ComputeModuleEffect(Modules,null,owner);
            ModuleHelper.ApplyBasicModuleEffect(Modules,null,owner);
        }

        internal string? Problem(int cycles=1)
        {
            if (Rate<=0) return "作业速度为零，请更换模组";
            if (Battery.childItem==null) return "请装入电池";
            return PowerHelper.CanDrawPowerSource(Battery.childItem,checked(Power*cycles)) ? null : "电量不足，请换电池";
        }
        internal string EnergyQuote(int cycles=1)
        {
            if (cycles<=0) return "暂无可封装份数";
            var battery=Battery.childItem;
            int cost=checked(Power*cycles);
            string demand=cycles==1?$"耗电 {cost}":$"{cycles} 份 × {Power} = {cost} 电";
            string? error=Problem(cycles);
            if (battery!=null && !CurrentConverterHelper.IsCurrentConverter(battery) &&
                !HypertechBatteryHelper.IsHypertechBattery(battery) && battery.IsTag("power_source_item"))
                demand+=$" · 余电 {battery.ReadTagInt("power_source_item_energy")}";
            return demand+" · "+(error??"可供电");
        }
        internal static bool FitsOutputs(GameGridInventory grid,int count)
        {
            if (count<=0) return true;
            var shape=grid.inventoryShape;
            if (shape==null) return false;
            var items=grid.childItems;
            for (int y=0;y<shape.height;y++)
                for(int x=0;x<shape.width;x++)
                    if(shape.Get(x,y)==0 && !items.Any(i=>i.modifiedShape.Intersects(x,y)) && --count==0)
                        return true;
            return false;
        }
        internal bool Draw(int cycles=1) => cycles>0 && Problem(cycles)==null &&
            PowerHelper.DrawPowerSource(Battery.childItem,checked(Power*cycles));
        internal void Completed()
        {
            // The transfer has committed. A third-party on-use effect must not roll it back.
            try { MachineHelper.OnMachineActioned(owner,Modules); }
            catch(Exception e) { log?.Log("[KITCHEN_MODULE] "+e.Message); }
        }
        internal void MixQuality(DrinkBatch batch,decimal previous)
        {
            const string key="@调制程度";
            var weights=batch.Material.DrinkWeights;
            decimal now=weights.GetValueOrDefault(key);
            if (now>previous)
                weights[key]=Math.Clamp(previous+(now-previous)*(1m+Math.Clamp(Quality,-100,100)/100m),0m,batch.Volume);
        }
        internal static int SealBonus(int quality) => Math.Clamp(quality,-100,100)/4;
        internal static long SealValue(FinishedPortion dish,int bonus)
        {
            var division=dish.Contents.Material.Division;
            var rate=dish.IsSeasoningOnly?1m:CookingScore.Reward(dish.Score).Multiplier;
            return division!=null && division.Matches(dish.PricedCost) && division.Reprice(rate)==dish.Value
                ?division.Reprice(rate,bonus)
                :checked((long)ServingDivision.Seal(dish.Value,bonus));
        }
    }
}
#endif
