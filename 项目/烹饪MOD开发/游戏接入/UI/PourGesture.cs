#if COOKING_WALL
using HarmonyLib;
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // The wheel expresses intent, never authority to transfer. Remember the
    // particular bowl and its original cell, then revalidate on the real drop.
    private sealed class PourChoice
    {
        internal readonly GameItem Held, Target;
        internal readonly GameInventory Origin, Destination;
        internal GameItem? Bowl, Filter;
        internal RinsePlan? Rinse;
        private GameInventory? grid;
        private int x,y;
        internal long Requested=long.MaxValue;
        internal string Hint="";
        internal long LastAmount=-1,LastSource=-1;
        internal int Onion;
        private Pan? lastPan;
        private int lastWear;
        private long lastOil=-1;
        private bool lastLock;
        internal bool Lost;

        internal PourChoice(GameItem held,GameItem target)
        {
            Held=held;
            Target=target;
            Origin=held.parentInventory;
            Destination=target.parentInventory;
            if(held.identifier==LadleId)Select(FindBowl(target));
            else if(target.identifier==BowlId)Select(target);
        }

        private void Select(GameItem? bowl)
        {
            Bowl=bowl;
            grid=bowl?.parentInventory;
            if(bowl!=null)
            {
                var pos=bowl.modifiedShape;
                x=pos.minX;
                y=pos.minY;
            }
            Filter=bowl==null?null:MountedCloth(bowl);
            Lost=false;
            LastAmount=-1;
        }

        internal void Cycle(int direction)
        {
            GameItem? first=null,prior=null;
            bool next=false;
            foreach(var bowl in EligibleBowls(Target))
            {
                first??=bowl;
                if(next && direction>0){Select(bowl);return;}
                if(ReferenceEquals(bowl,Bowl))
                {
                    if(direction<0 && prior!=null){Select(prior);return;}
                    next=true;
                }
                prior=bowl;
            }
            Select(direction>0?first:prior);
        }

        // Every target callback and release performs a fresh check. Only a
        // continuing ladle preview has checked this same pair in PreviewAt.
        internal bool Valid() => Matches(false);

        private bool Matches(bool pairChecked)
        {
            if(Lost || !ReferenceEquals(Held.parentInventory,Origin) ||
                !ReferenceEquals(Target.parentInventory,Destination) ||
                !pairChecked && !CanHandlePourPair(Held,Target))return false;
            if(Bowl==null)return Held.identifier!=LadleId;
            if(grid==null || !ReferenceEquals(Bowl.parentInventory,grid))return false;
            if(!PourGridContains(grid,Bowl))return false;
            var position=Bowl.modifiedShape;
            if(position.minX!=x || position.minY!=y)return false;
            return !grid.IsRemoveLocked() && KitchenDropTargets.CanTake(Bowl) && ReferenceEquals(Filter,MountedCloth(Bowl)) &&
                (Filter==null || KitchenDropTargets.CanTake(Filter)) && (Held.identifier!=LadleId ||
                EmptyBowl(Bowl) && AccessibleUtensilGrids(Target,true).Contains(grid));
        }

        internal void Adjust(int direction,long limit)
        {
            if(direction==0 || limit<=0)return;
            long current=Math.Min(Requested,limit);
            // The exact remainder is the last stop, even between two marks.
            long next;
            if(direction>0)
                next=current<5_000 ? 5_000 : current<10_000 ? 10_000 : current<20_000 ? 20_000 :
                    current<50_000 ? 50_000 : current+Math.Min(50_000-current%50_000,limit-current);
            else
                next=current>50_000 ? (current-1)/50_000*50_000 : current>20_000 ? 20_000 :
                    current>10_000 ? 10_000 : 5_000;
            Requested=next>=limit?long.MaxValue:next;
        }

        internal void Show(long total,long max,int scroll,Pan? source,bool pairChecked)
        {
            bool scoop=Held.identifier==LadleId;
            if(scoop && scroll!=0 && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)))
                Cycle(scroll);
            else if(scroll!=0)Adjust(scroll,max);
            long take=Math.Min(Requested,max);
            if(max<=0 || !Matches(pairChecked))
            {
                Lost=true;
                LastAmount=-1;
                Hint=max<=0?"接收容器已满":scoop?"空碗不可用 · Alt + 滚轮换碗":"接收位置已变 · 请重新拖入";
                WallPreview.ShowPour(Held,Hint,null);
                return;
            }
            int durability=Filter==null?0:DurabilityHelper.GetRealDurability(Filter);
            long oil=source?.OilMicroliters??Held.ReadTagInt(Liquid.GetCurrentPartFromId(Liquid.LIQUID_FAT));
            bool blocked=Filter!=null && Bowl!=null && doughStations.TryGetValue(Bowl,out var station) &&
                (station.Output.IsInsertLocked() || station.Output.IsRemoveLocked());
            // Keep only the description, never a detached pan to commit. A
            // changed source, amount, bowl or textile gets another dry run.
            if(LastAmount!=take || LastSource!=total || lastOil!=oil || lastWear!=durability ||
                !ReferenceEquals(lastPan,source) || lastLock!=blocked)
            {
                LastAmount=take;
                LastSource=total;
                lastPan=source;
                lastOil=oil;
                lastWear=durability;
                lastLock=blocked;
                string target=scoop?WallPreview.BowlPlace(grid!)+"碗 "+(x+1)+","+(y+1):
                    IsWok(Target)?"入锅":"入容器";
                string guide=scoop?"滚轮调量  Alt+滚轮换碗":"滚轮调量";
                Hint=target+" 取 "+Ml(take)+" mL\n余 "+Ml(total-take)+" mL  "+guide;
                if(Onion>0 && source!=null)
                {
                    var slot=(IngredientSlot)(Onion-1);
                    var part=source.Ingredients.Single(p=>p.Slot==slot);
                    Hint=Filter!=null?"捞碎葱请用无滤布的碗 · Alt+滚轮换碗":
                        target+" · 葱 "+(part.SolidAmount*take/total).ToString("0.###")+" 份 · 油 "+Ml(take)+" mL\n"+guide;
                }
                else if(oil>0 && oil<total)
                {
                    long fat;
                    if(scoop)fat=(long)((decimal)take*oil/total);
                    else if(source!=null)fat=Math.Min(oil,take);
                    else
                    {
                        var parts=WaterHelper.SplitProportionally(WaterHelper.GetLiquidParts(Held),checked((int)take));
                        int index=Liquid.Liquids.FindIndex(p=>p.identifier==Liquid.LIQUID_FAT);
                        fat=index>=0?parts[index]:0;
                    }
                    string mode=source!=null && !scoop?"先油":"混合";
                    Hint=target+" "+mode+" "+Ml(take)+" mL · 水"+ShortMl(take-fat)+" 油"+ShortMl(fat)+
                        "\n余 "+Ml(total-take)+" mL  "+guide;
                }
                if(Filter!=null && source!=null && source.NativeSolutes.Count>0)
                {
                    try
                    {
                        if(source.TryPreviewLiquid(take,scoop?LiquidTool.Ladle:LiquidTool.Pour,out var sample) &&
                            sample!=null && BeverageMachine.FilterSoup(sample,Filter,out int wear,out var net) is { } residue)
                        {
                            string issue=blocked?"取用格已锁":durability<wear?"滤布耐久不足":"耗布 "+wear;
                            Hint=target+" 净入 "+Ml(net.TotalMicroliters)+" mL · 渣 "+Ml(residue.Water)+" mL"+
                                "\n"+issue+" · 锅余 "+Ml(total-take)+" mL · "+guide;
                        }
                    }
                    catch(Exception){Hint="无法核对过滤量 · 请先检查滤布和原汤";}
                }
            }
            WallPreview.ShowPour(Held,Hint,Bowl);
        }

        private static string Ml(long value)=>(value/1000m).ToString("0.###");
        private static string ShortMl(long value)=>value is >0 and <100 ? "<0.1":(value/1000m).ToString("0.#");
    }

    private static PourChoice? choice;
    internal static void EndPour()
    {
        HideSkewer();
        if(choice==null)return;
        choice=null;
        WallPreview.HidePour();
    }

    private static GameItem? SelectedBowl(GameItem wok,GameItem ladle)
    {
        if(choice==null || !ReferenceEquals(choice.Held,ladle))return FindBowl(wok);
        return ReferenceEquals(choice.Target,wok) && choice.Valid()?choice.Bowl:null;
    }

    private static long ScoopLimit(GameItem wok,GameItem ladle,GameItem bowl)
    {
        if(choice==null || !ReferenceEquals(choice.Held,ladle))return long.MaxValue;
        return ReferenceEquals(choice.Target,wok) && ReferenceEquals(choice.Bowl,bowl) &&
            choice.Valid()?choice.Requested:0;
    }

    static partial void MeasurePour(GameItem from,GameItem to,ref long amount)
    {
        // A bottle leaving a rinse bowl for a pot gets the pot's normal dose.
        if(choice?.Rinse!=null && to.identifier!=BowlId)return;
        if(choice!=null && ReferenceEquals(choice.Held,from))
            amount=ReferenceEquals(choice.Target,to) && choice.Valid()?Math.Min(amount,choice.Requested):0;
    }

    // The standard grid exposes the live index without copying childItems.
    // Keep other inventory types and modded grid policies on their usual path.
    private static class PourSlotProbe
    {
        internal static readonly bool Native =
            Harmony.GetPatchInfo(AccessTools.PropertyGetter(typeof(GameGridInventory),nameof(GameGridInventory.childItems)))==null &&
            Harmony.GetPatchInfo(AccessTools.Method(typeof(GameGridInventory),nameof(GameGridInventory.GetIncompleteItemInventorySlot)))==null;
    }

    private static bool PourGridContains(GameInventory grid,GameItem item) =>
        grid!=null && item!=null && (grid.GetType()==typeof(GameGridInventory) && PourSlotProbe.Native
            ? ((GameGridInventory)grid).GetIncompleteItemInventorySlot(item).index>=0
            : grid.childItems.Contains(item));

    private static bool CanHandlePourPair(GameItem held,GameItem target) =>
        KitchenDropTargets.CanTake(held) && !KitchenDropTargets.LockedPan(target) &&
        GeneralHelper.IsItemEffectivelyOwned(target);

    internal static bool PreviewPour(GameItem held,GameItem target,int scroll)=>PreviewAt(held,target,scroll,0);
    internal static bool PreviewAt(GameItem held,GameItem target,int scroll,int onion)
    {
        if(ReferenceEquals(held,target) || held.parentInventory==null || target.parentInventory==null ||
            !CanHandlePourPair(held,target))return false;
        long total,max;
        Pan? source=null;
        if(target.identifier==BowlId && RinseCarrier(held))return PreviewRinse(held,target,scroll);
        if(held.identifier==LadleId)
        {
            if(!TryGetPan(target,out var pan) || pan.IsCovered || HasPendingServings(target) ||
                Basket(target)!=null || pan.LiquidMicroliters<=0)return false;
            source=pan;
            total=pan.LiquidMicroliters;
            max=Math.Min(total,UtensilRules.BowlMilliliters*1000L);
        }
        else if(held.identifier==BowlId)
        {
            if(!TryGetPan(target,out var pan) || Basket(target)!=null || pan.IsCovered ||
                !CanDrop(target,held) || PendingStarter(held))return false;
            total=WaterHelper.GetCurrentCapacityUL(held);
            long free=pan.LiquidCapacityMicroliters-pan.LiquidMicroliters;
            max=Math.Min(Math.Min(total,free),PourLimit(held,total,free));
        }
        else
        {
            if(!TryGetPan(held,out var pan) || pan.IsCovered || HasPendingServings(held) ||
                Basket(held)!=null || pan.LiquidMicroliters<=0)return false;
            source=pan;
            total=pan.LiquidMicroliters;
            if(IsWok(target))
            {
                if(!TryGetPan(target,out var other) || Basket(target)!=null || other.IsCovered ||
                    HasPendingServings(target))return false;
                max=Math.Min(total,other.LiquidCapacityMicroliters-other.LiquidMicroliters);
            }
            else
            {
                if(!CanFillVessel(held,target) || !KitchenDropTargets.CanTake(target))return false;
                max=Math.Min(total,WaterHelper.GetFreeCapacity(target));
            }
        }
        bool pairChecked=held.identifier==LadleId && scroll==0;
        if(choice==null || !ReferenceEquals(held,choice.Held) || !ReferenceEquals(target,choice.Target))
        {
            choice=new PourChoice(held,target);
            pairChecked=false; // Finding a bowl invokes inventory callbacks.
        }
        if(onion>0 && source!=null)
        {
            total=source.OilMicroliters;
            max=Math.Min(max,total);
        }
        if(choice.Onion!=onion){choice.Onion=onion;choice.LastAmount=-1;}
        choice.Show(total,max,scroll,source,pairChecked);
        return true;
    }
}

internal static partial class CookingUi
{
    internal static bool SurveyPour(ItemMouseDragHandler drag,int scroll=0)
    {
        var held=drag.IsDraggingItem && KitchenRelease.ActiveGroup==null ? drag.GetCurrentItem() as GameItemElement:null;
        if(held!=null && CookingGameplay.RinseCarrier(held))
        {
            var bowl=FrontObjectAt(held,KitchenInput.Position)?.GetComponent<TreeNodeRender>()?.FindParentElement() as GameItemElement;
            if(bowl?.identifier==CookingGameplay.BowlId && CookingGameplay.PreviewPour(held,bowl,scroll))return true;
            CookingGameplay.EndPour();
            return false;
        }
        if(held!=null && scroll==0 && OpenWindows.Count!=0 && CookingGameplay.IsFinishedFood(held) &&
            FrontAt(held,KitchenInput.Position) is { } front)
        {
            foreach(var window in OpenWindows)
                if(window is GrillView view && view.PreviewThread(held,front))return false;
        }
        if(held!=null && held.identifier==CookingGameplay.SkewerId && scroll==0)
        {
            var plate=FrontObjectAt(held,KitchenInput.Position)?.GetComponent<TreeNodeRender>()?.FindParentElement() as GameItemElement;
            CookingGameplay.PreviewSkewer(held,plate);
            return false;
        }
        if(held!=null && (held.identifier==CookingGameplay.LadleId ||
            CookingGameplay.IsWok(held) || held.identifier==CookingGameplay.BowlId &&
            WaterHelper.GetCurrentCapacityUL(held)>0) && FrontObjectAt(held,KitchenInput.Position) is { } hit)
        {
            GameItem? target=null;int onion=0;
            foreach(var view in OpenWindows)
                if(view is WokView pot && view.Window.IsVisible() && hit.transform.IsChildOf(view.Window.rectTransform))
                {
                    target=view.Item;
                    if(held.identifier==CookingGameplay.LadleId && pot.HitRow(hit.transform) is {Slot:>0,Original:{ } food} row &&
                        CookingGameplay.OnionRow(target,row.Slot,food))onion=row.Slot;
                    break;
                }
            target??=WallPreview.PourTarget(hit);
            if(target!=null && CookingGameplay.PreviewAt(held,target,scroll,onion))return true;
        }
        CookingGameplay.EndPour();
        return false;
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventMouseScroll")]
    private static class PourWheel
    {
        private static bool Prefix(ItemMouseDragHandler __instance,Vector2 __0) =>
            __0.y==0 || !SurveyPour(__instance,Math.Sign(__0.y));
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventReset")]
    private static class ResetPour
    {
        private static void Postfix()
        {
            if(!KitchenRelease.Committing)CookingGameplay.EndPour();
        }
    }

    [HarmonyPatch(typeof(ItemMouseDragHandler),"OnEventPress")]
    private static class BeginPour
    {
        private static void Prefix(ISet<KeyCode> __0)
        {
            if(__0.Contains(KeyCode.Mouse0))CookingGameplay.EndPour();
        }
    }
}
#endif
