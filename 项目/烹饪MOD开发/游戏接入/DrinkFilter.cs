#if COOKING_WALL
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;
internal static partial class CookingGameplay
{
    internal sealed partial class BeverageMachine
    {
        internal readonly GameSlotInventory FilterSlot;
        internal string FilterLabel=>FilterSlot.childItem is { } f ? "韧棉 "+DurabilityHelper.GetRealDurability(f)+"/1000" : "放韧棉织物";
        private GameSlotInventory MakeFilterSlot()
        {
            var slot=new GameSlotInventory(3,1,false,false){identifier=ModEntry.Id+".drink_filter"};
            bool Fits(GameItem f)=>ReferenceEquals(slot.childItem,f) || (slot.childItem==null && !busy && Powered &&
                f.identifier=="kotton_fabric" && f.IsTag("WATER_FILTER") && DurabilityHelper.GetRealDurability(f)>0);
            slot.mayInventoryAddItemFunc=(i,_)=>Fits(i);
            slot.maxSlotAddItemFunc=(i,_,_)=>Fits(i)?1:0;
            slot.maxSlotAmountItemFunc=(_,_,_)=>1;
            return slot;
        }

        // Native filtering charges whole quanta. Stage a single separated residue before committing any wear.
        private static (long volume,int wear) Quote(string key,long available,int mesh)
        {
            var liquid=Liquid.Liquids.FirstOrDefault(l=>l.identifier==key);
            if (liquid==null || liquid.particleSize<mesh || liquid.filterVolumeRemoved<=0 ||
                liquid.filterDurabilityUsage<=0 || available<=0 || key=="microbe") return default;
            return MachineQuote.Filter(available,liquid.filterMinimumPurity,liquid.filterVolumeRemoved,liquid.filterDurabilityUsage);
        }

        private static (int Index,string Key,long Volume,int Wear)? FilterSelection(DrinkBatch next,int mesh)
        {
            int index=next.Sediment.FindIndex(x=>x.Kind=="residue" && x.Amount>0);
            if(index>=0)
            {
                var spent=next.Sediment[index];
                long amount=checked((long)decimal.Ceiling(spent.Amount*DrinkTuning.DefaultYield));
                string key=spent.Tags.ContainsKey("咖啡豆")?"coffee_mush":"plant_matter";
                var cost=Quote(key,amount,mesh);
                return cost.volume==amount ? (20+index,key,amount,cost.wear) : null;
            }
            // The dry remainder is a solid dose, not dissolved sugar in the
            // liquid. Quote it by the amount of water that would dissolve it.
            int dry=next.Seasonings.FindIndex(x=>x.Amount>0);
            if (dry>=0)
            {
                long amount=checked((long)decimal.Ceiling(DrinkTuning.Stable(next.Seasonings[dry].Amount*DrinkTuning.WaterPerPowder)));
                var cost=Quote("plant_matter",amount,mesh);
                return cost.volume==amount ? (12+dry,"plant_matter",amount,cost.wear) : null;
            }
            foreach(var p in next.Parts)
            {
                var cost=Quote(p.Key,p.Value,mesh);
                if(cost.volume<=0 || cost.volume>=next.Volume) continue;
                return (-1,p.Key,cost.volume,cost.wear);
            }
            return null;
        }

        private DrinkBatch? quotedBatch;
        private int quotedMesh;
        private (int Index,string Key,long Volume,int Wear)? quotedPick;

        internal (string Hint,bool Ready) FilterOffer()
        {
            var filter=FilterSlot.childItem;
            int mesh=filter?.ReadTagInt("FILTER_SIZE_TAG")??150;
            if(!ReferenceEquals(quotedBatch,Batch) || quotedMesh!=mesh)
            {
                quotedPick=FilterSelection(Batch,mesh);
                quotedBatch=Batch;
                quotedMesh=mesh;
            }
            var pick=quotedPick;
            if(pick==null)
            {
                if(Batch.Sediment.Any(DrinkBatch.CanInfuse))
                {
                    string need=PendingWater(Batch);
                    return ((need.Length>0?need+"，":"")+"先调制，待泡的原料不能当湿渣滤出",false);
                }
                if(Batch.HasPulp())
                    return ("混入的果渣不能再单独滤回",false);
                return ("没有可截留的滤渣",false);
            }
            var choice=pick.Value;
            string amount;
            if(choice.Index is >=12 and <20)
            {
                var powder=Batch.Seasonings[choice.Index-12];
                amount=$"未溶{powder.Name} {powder.Amount:0.#####} 份";
            }
            else
            {
                string name=choice.Index>=20 ? Batch.Sediment[choice.Index-20].Name :
                    NativeLiquidProfiles.All.TryGetValue(choice.Key,out var profile) ? profile.Name : choice.Key;
                amount=$"{name} {choice.Volume} µL";
            }
            int left=filter==null?0:DurabilityHelper.GetRealDurability(filter);
            string summary=$"{amount} · 滤孔 {mesh} · 耗韧棉 {choice.Wear}（余 {left}）";
            if(Batch.Sediment.Any(DrinkBatch.CanInfuse))
            {
                summary+="\n仅取湿渣，待泡的粉和茶仍留在槽里。"+PendingWater(Batch);
                if(choice.Index>=20 && Batch.Sediment.Any(p=>DrinkBatch.CanInfuse(p) &&
                    DrinkBatch.SameGrounds(p,Batch.Sediment[choice.Index-20])))
                    summary+="\n先续泡再过滤，同一份粉的湿渣可一起取。";
            }
            string? problem=filter==null || filter.identifier!="kotton_fabric" || !filter.IsTag("WATER_FILTER") || !Accessible(filter,FilterSlot)
                ? "请放入未锁定的韧棉织物" : left<choice.Wear ? "滤布耐久不足" : !FilterSpace ? "出渣口已满" : null;
            return (problem==null?summary:problem+" · "+summary,problem==null);
        }
        private bool FilterSpace => Juicer ? PulpGrid.HasFreeCell() : Output.childItem==null;

        private static DrinkInput? Collect(DrinkBatch next,int mesh,out int wear)
        {
            var chosen=FilterSelection(next,mesh);
            wear=chosen?.Wear??0;
            if(chosen is not { } choice) return null;
            if(choice.Index>=0) return next.Scoop(choice.Index);
            var p=new KeyValuePair<string,long>(choice.Key,next.Parts[choice.Key]);
            long v=choice.Volume;

            next.CalorieCarry=0;
            if(v==p.Value) next.Parts.Remove(p.Key);
            else next.Parts[p.Key]-=v;
            var residue=new DrinkInput{Kind="residue",Name="粗滤渣",Id="cooking_pulp",
                Amount=v/(decimal)DrinkTuning.DefaultYield,Water=v,Temperature=next.Temperature};
            residue.Solutes[p.Key]=v;
            residue.Tags["榨汁残渣"]=residue.Amount;
            // Only move the intrinsic flavour that was recorded at raw intake.
            // Recipe flavour sharing its name stays in the mixing tank.
            decimal origin=next.Material.NativeTasteUl?.GetValueOrDefault(p.Key)??0;
            decimal takenUl=origin*v/p.Value;
            if (takenUl<=0) return residue;
            residue.Material.NativeTasteUl=new(){[p.Key]=takenUl};
            if (origin==takenUl) next.Material.NativeTasteUl!.Remove(p.Key);
            else next.Material.NativeTasteUl![p.Key]=origin-takenUl;
            foreach(var flavour in NativeLiquidProfiles.Tastes(new Dictionary<string,int>{{p.Key,1000}}))
            {
                decimal existing=next.Tastes.GetValueOrDefault(flavour.Key);
                decimal taken=Math.Sign(existing)==Math.Sign(flavour.Value) ?
                    Math.Sign(existing)*Math.Min(Math.Abs(existing),Math.Abs(flavour.Value)*takenUl/1000m) : 0;
                if(taken==0) continue;
                residue.Tastes[flavour.Key]=taken;
                next.Tastes[flavour.Key]=existing-taken;
            }
            return residue;
        }

        private string Scoop()
        {
            var offer=FilterOffer();
            if (!offer.Ready) return offer.Hint;
            var previous=Batch;
            var next=Stage();
            var filter=FilterSlot.childItem;
            var part=Collect(next,filter?.ReadTagInt("FILTER_SIZE_TAG")??150,out int wear);
            if(part==null || wear<=0) return "没有可截留的滤渣";
            if(filter==null || filter.identifier!="kotton_fabric" || !filter.IsTag("WATER_FILTER") || !Accessible(filter,FilterSlot))
                return "请放入未锁定的韧棉织物";
            int before=DurabilityHelper.GetRealDurability(filter);
            if(before<wear) return "韧棉耐久不足，需要"+wear;
            var pulp=MakeDrinkResidue(part);
            if(pulp==null) return "取渣失败";
            bool kept=false;
            try
            {
                ejecting=pulp;
                if(!MoveItem(pulp,Juicer?(GameInventory)PulpGrid:Output)) return "出渣口被占用";
                if(!ReferenceEquals(Batch,previous) || !ReferenceEquals(FilterSlot.childItem,filter) ||
                    !Accessible(filter,FilterSlot) || before!=DurabilityHelper.GetRealDurability(filter)) return "请检查滤布";
                try
                {
                    kept=TryCommit(next,()=>
                    {
                        DurabilityHelper.ChangeDurability(filter,-wear);
                        if(DurabilityHelper.GetRealDurability(filter)!=before-wear)
                            throw new InvalidOperationException("滤布耐久未扣除");
                        return true;
                    });
                }
                catch
                {
                    int delta=before-DurabilityHelper.GetRealDurability(filter);
                    if(delta!=0) DurabilityHelper.ChangeDurability(filter,delta);
                    throw;
                }
                return "已过滤，韧棉耐久 −"+wear;
            }
            finally
            {
                ejecting=null;
                if(!kept){pulp.parentInventory?.Expel(pulp);pulp.Destroy();}
            }
        }
    }
}
#endif
