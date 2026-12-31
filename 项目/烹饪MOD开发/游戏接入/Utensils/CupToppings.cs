#if COOKING_WALL
using System.Runtime.CompilerServices;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private static readonly ConditionalWeakTable<GameInventory,BeverageMachine> CupOutlets=new();
    private static bool IsCupTopping(GameItem item)=>item.identifier is
        "cooking_tapioca_pearl" or "cooking_taro" or "cooking_coconut" or "cooking_popping";

    // Only a cup in the mixer's output socket accepts solids. Preserve the
    // native callbacks for water, pots and all other liquid-container actions.
    private static void BindCupToppings(GameItem cup)
    {
        var may=cup.mayItemTargetThisFunc;
        var can=cup.canItemTargetThisFunc;
        var act=cup.onItemTargetThisFunc;
        bool Tool(GameItem src,GameItem dst)=>src.identifier is LadleId or SpatulaId &&
            dst.parentInventory is { } port && CupOutlets.TryGetValue(port,out _);
        bool Routed(GameItem src,GameItem dst)=>IsCupTopping(src)||Tool(src,dst)||
            (RimFruit(src) && dst.parentInventory is { } port && CupOutlets.TryGetValue(port,out _));
        bool Accept(GameItem src,GameItem dst)=>dst.parentInventory is { } slot &&
            CupOutlets.TryGetValue(slot,out var mixer) &&
            (IsCupTopping(src)?mixer.CanTop(src,dst):RimFruit(src)?mixer.CanHang(src,dst):mixer.LayerOffer(src,dst).Ready);
        cup.mayItemTargetThisFunc=(src,dst)=>Routed(src,dst)?Accept(src,dst):
            may?.InvokeAllReduce(src,dst,InvokeFuncExtensions.BoolReduceOR) ??
            (src.mayThisTargetItemFunc!=null || src.mayItemTargetItemFunc!=null);
        cup.canItemTargetThisFunc=(src,dst)=>Routed(src,dst)?Accept(src,dst):
            can?.InvokeAllReduce(src,dst,InvokeFuncExtensions.BoolReduceOR) ??
            (src.canThisTargetItemFunc!=null || src.canItemTargetItemFunc!=null);
        cup.onItemTargetThisFunc=(src,dst)=>
        {
            if(!Routed(src,dst))act?.Invoke(src,dst);
            else if(dst.parentInventory is { } slot && CupOutlets.TryGetValue(slot,out var mixer))
            {
                if(IsCupTopping(src))mixer.TopCup(src,dst);
                else if(RimFruit(src))mixer.HangFruit(src,dst);
                else mixer.LayerCup(src,dst);
            }
        };
    }

    internal sealed partial class BeverageMachine
    {
        private static bool ToolReady(GameItem tool) =>
            tool.unitCount==1 && tool.parentInventory is { } origin && !origin.IsRemoveLocked() &&
            GeneralHelper.IsItemEffectivelyOwned(tool) && !ItemPinHelper.IsPinned(tool) &&
            tool.MayRemove() && tool.MaxNumRemove()>=1;

        internal (long Amount,string Hint,bool Ready) LayerOffer(GameItem tool,GameItem cup)
        {
            if(Juicer || busy || Error!=null || tool.identifier is not (LadleId or SpatulaId) ||
                !ReferenceEquals(Vessel.childItem,cup) || cup.identifier!=DrinkCupId ||
                !Accessible(cup,Vessel) || !CanUseDrinkPort(cup,false) || !ToolReady(tool))
                return (0,"检查杯口、工具和锁定",false);
            var drink=LooseDrinkBatch(cup);
            if(drink==null || !CupLayer.Tea(drink.Material.DrinkWeights))
                return (0,"右口放未封的茶饮",false);
            bool capped=CupLayer.Volume(drink.Material.DrinkWeights)>0;
            if(tool.identifier==SpatulaId)
                return (0,capped?"只把这杯奶盖搅入茶底":"这杯没有待拌奶盖",capped);
            if(capped)return (0,"这杯已有奶盖，用炒勺拌入",false);
            if(Inlet.childItem is not { } milk || !Accessible(milk,Inlet) || !CanUseDrinkPort(milk,true) ||
                WaterHelper.GetFilterItem(milk)!=null || LooseDrinkBatch(milk) is not { } source || !CupLayer.CanWhip(source))
                return (0,"左口放未封的咸乳液",false);
            long amount=Math.Min(InputDose,source.Volume);
            if(amount<=0)return (0,"用左口滑条选奶量",false);
            if(amount>WaterHelper.GetFreeCapacity(cup))return (0,"杯内余位不足，左口减量",false);
            return (amount,$"左咸乳{amount/1000m:0.###}mL·盖未拌",true);
        }

        internal void LayerCup(GameItem tool,GameItem cup)
        {
            var offer=LayerOffer(tool,cup);
            if(!offer.Ready){Message=offer.Hint;return;}
            var milk=Inlet.childItem;
            long before=WaterHelper.GetCurrentCapacityUL(cup);
            bool ready=false;
            busy=true;
            try
            {
                void Verify(long added)
                {
                    if(!ReferenceEquals(Vessel.childItem,cup) || !Accessible(cup,Vessel) ||
                        !ToolReady(tool) || WaterHelper.GetCurrentCapacityUL(cup)!=before+added || IsDrinkBottle(cup))
                        throw new InvalidOperationException("杯子或工具已移动");
                }
                if(tool.identifier==SpatulaId)
                {
                    var snapshot=new NativeVesselSnapshot(cup);
                    var saved=ReadVessel(cup,snapshot);
                    if(saved==null || !CupLayer.Stir(saved.Material.DrinkWeights))return;
                    using var writing=new KitchenVesselWrite(cup);
                    try {SaveVessel(cup,saved); Verify(0);ready=true;}
                    finally {if(!ready)snapshot.Restore(cup);}
                    return;
                }
                long n=offer.Amount;
                long remaining=WaterHelper.GetCurrentCapacityUL(milk)-n;
                var cap=new DrinkBatch{Capacity=n};
                void VerifyMilk()
                {
                    if(!ReferenceEquals(Inlet.childItem,milk) || !Accessible(milk,Inlet) ||
                        WaterHelper.GetCurrentCapacityUL(milk)!=remaining || IsDrinkBottle(milk))
                        throw new InvalidOperationException("咸乳液已移动");
                }
                ready=DrinkTransfer(cap,milk,true,n,()=>
                {
                    Verify(0);
                    VerifyMilk();
                    if(cap.Volume!=n || !CupLayer.Whip(cap) ||
                        !DrinkTransfer(cap,cup,false,n,()=>{ Verify(n);VerifyMilk(); }))
                        throw new InvalidOperationException("奶盖未加入");
                });
            }
            catch(Exception e){log?.Log("[CUP] "+e.Message);}
            finally
            {
                busy=false;
                Message=!ready?"这杯未改，请检查两口":
                    tool.identifier==SpatulaId?"奶盖已拌入这一杯":"这杯已加盖，炒勺拖杯拌匀";
            }
        }

        internal bool CanTop(GameItem src,GameItem cup)
        {
            if(Juicer || busy || Error!=null || !IsCupTopping(src) || !FreshForKitchen(src) ||
                src.unitCount!=1 || src.parentInventory is not { } origin || origin.IsRemoveLocked() ||
                !GeneralHelper.IsItemEffectivelyOwned(src) || ItemPinHelper.IsPinned(src) ||
                !src.MayRemove() || src.MaxNumRemove()<1 || !ReferenceEquals(Vessel.childItem,cup) ||
                cup.identifier!=DrinkCupId || !Accessible(cup,Vessel) || !CanUseDrinkPort(cup,false) ||
                WaterHelper.GetFreeCapacity(cup)<=0) return false;
            return WaterHelper.GetCurrentCapacityUL(cup)>0
                ? LooseDrinkBatch(cup)!=null : OutputDose>0 && Batch.Volume>0 && Batch.MainAmount>0;
        }

        internal void TopCup(GameItem src,GameItem cup)
        {
            if(!CanTop(src,cup) || Portion(src,"food") is not { } topping)return;
            var origin=src.parentInventory;
            var shape=src.modifiedShape;
            long before=WaterHelper.GetCurrentCapacityUL(cup);
            bool done=false;
            busy=true;
            try
            {
                void Add()
                {
                    if(!ReferenceEquals(Vessel.childItem,cup) || !Accessible(cup,Vessel) ||
                        LooseDrinkBatch(cup) is not { } one || !one.AddCupTopping(topping))
                        throw new InvalidOperationException("出杯口的饮料已变");
                    var account=new VesselState();
                    account.Receive(one.Withdraw(one.Volume)!);
                    SaveVessel(cup,account);
                }
                if(!origin.Expel(src))return;
                if(before==0)
                {
                    var next=Stage();
                    long dose=Math.Min(OutputDose,Math.Min(next.Volume,WaterHelper.GetFreeCapacity(cup)));
                    done=DrinkTransfer(next,cup,false,dose,()=>{Add();Commit(next);});
                }
                else
                {
                    var previous=ReadVessel(cup,new NativeVesselSnapshot(cup));
                    try { Add();done=true; }
                    finally { if(!done)SaveVessel(cup,previous); }
                }
            }
            catch(Exception ex){log?.Log("[DRINK_TOPPING] "+ex.Message);}
            finally
            {
                busy=false;
                Message=done?"已加到这杯，余槽不加料":"未加料，请检查杯子";
                if(!done && src.parentInventory==null)
                {
                    src.modifiedShape=shape;
                    if(!origin.UncheckedAccept(src))throw new InvalidOperationException("无法退回杯中小料");
                }
            }
            if(done)src.Destroy();
        }
    }
}
#endif
