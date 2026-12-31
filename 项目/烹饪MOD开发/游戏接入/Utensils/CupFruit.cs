#if COOKING_WALL
using System.Runtime.CompilerServices;
using ProbablyStolenCooking.Core;
#if COOKING_DINER
using ProbablyStolenCooking.Dining;
#endif
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // One actual item, never a fruit tag on the liquid. The native item graph
    // handles ownership, saves, child pricing and finally destruction on exit.
    private static readonly ConditionalWeakTable<GameItem,CupRim> cupRims=new();
    private static GameItem? CupFruit(GameItem cup) =>
        cup.identifier==DrinkCupId && cupRims.TryGetValue(cup,out var rim)?rim.Slot.childItem:null;

    private static bool RimFruit(GameItem fruit) =>
        fruit.identifier is "nutrifruit" or "wine_berry" ||
        PantryFoods.TryGetValue(fruit.identifier,out var food) && food.Tags.Contains("水果");

    private static bool FreshRimFruit(GameItem fruit) =>
        RimFruit(fruit) && FreshForKitchen(fruit) && PearShipment.AllowsCut(fruit) &&
        !fruit.IsTag(PartTag) && !fruit.IsTag(PulpTag) && !fruit.IsTag(RecoveredTag) &&
        fruit.contentWindow==null && fruit.examineWindow==null;

#if COOKING_DINER
    private static string CupFruitRefusal(GameItem fruit,Meal? request)
    {
        if(fruit.unitCount!=1 || !FreshRimFruit(fruit))return "请换掉杯沿的水果";
        if(ItemPinHelper.IsPinned(fruit))return "杯沿的水果已锁定";
        var tags=PantryFoods.TryGetValue(fruit.identifier,out var food)?food.Tags:NativeFoodProfiles.Tags(fruit,false);
        if(tags.Any(Soup.IsRiskTag))return "杯沿的水果不能吃";
        if(request==null)return "";
        if(request.Legal && ContrabandHelper.IsContraband(fruit))return "不收违禁的杯沿水果";
        if(request.Avoid!="")
        {
            var tastes=food==null?NativeFoodProfiles.Tastes(fruit.identifier,false):food.Tastes;
            if(tags.Contains(request.Avoid) || tastes?.GetValueOrDefault(request.Avoid)>0)
                return "杯沿忌"+request.Avoid;
        }
        if(request.AvoidLiquid!="" && tags.Contains(request.AvoidLiquid))return "杯沿忌"+request.AvoidLiquid;
        return "";
    }
#endif

    private static void BindCupRim(GameItem cup)
    {
        // During DecodeNodes the item factory runs before the save graph
        // reconnects its edges. Supply the same slot there, then discard it
        // for empty rims. A normal new cup has no window or default action.
        if(!SaveManager.IsDecoding || cup.contentWindow!=null)return;
        var rim=new CupRim(cup);
        cup.onLoaded+=rim.Loaded;
    }

    private sealed class CupRim
    {
        internal readonly GameSlotInventory Slot=new(3,3,false,false){identifier=ModEntry.Id+".cup_rim"};
        private readonly GameItem cup;
        private readonly PixelWindow window;
        private GameItem? accepting;
        private Func<GameItem,List<ItemSpriteModifier>>? previousIcon;

        internal CupRim(GameItem cup)
        {
            this.cup=cup;
            // Even quick-transfer and a second open inventory cannot use the
            // rim as a bag. The only insertion is the mixer drop below.
            bool Fits(GameItem item)=>ReferenceEquals(item,Slot.childItem) ||
                Slot.childItem==null && ReferenceEquals(item,accepting);
            Slot.mayInventoryAddItemFunc=(i,_)=>Fits(i);
            Slot.maxSlotAddItemFunc=(i,_,_)=>Fits(i)?1:0;
            Slot.maxSlotAmountItemFunc=(_,_,_)=>1;
            bool Pull(GameItem fruit)=>ReferenceEquals(fruit,Slot.childItem) && !IsSoldMeal(cup) &&
                !ItemPinHelper.IsPinned(fruit) && KitchenDropTargets.CanTake(cup);
            Slot.mayInventoryRemoveItemFunc=(i,_)=>Pull(i);
            Slot.maxSlotRemoveItemFunc=(i,_,_)=>Pull(i)?1:0;
            window=MachineHelper.CreateMachineryWindow(true,
                MachineHelper.Panel("杯沿",Slot,"cooking_cup_rim",true).SetMinWidth(84));
            cup.SetContentWindow(window);
            cupRims.Add(cup,this);
            Slot.onSlotRemoveItemLateFunc+=(_,_,_)=>
            {
                Refresh();
                if(cup is GameItemElement view && view.IsDestroyed())
                {
                    cup.onOneSecondItemFunc-=AfterMove;
                    cupRims.Remove(cup);
                    return;
                }
                // A native transfer may still put this very same item back.
                // Destroying the window inside Expel would orphan that rollback.
                cup.onOneSecondItemFunc-=AfterMove;
                cup.onOneSecondItemFunc+=AfterMove;
            };
            Slot.onSlotAddItemLateFunc+=(_,_,_)=>Refresh();
        }

        internal void Loaded(GameItem item)
        {
            item.onLoaded-=Loaded;
            if(Slot.childItem==null)CloseEmpty();else Refresh();
        }

        private void AfterMove(GameItem item,GameInventory inventory,SlotMarker marker)
        {
            item.onOneSecondItemFunc-=AfterMove;
            CloseEmpty();
        }

        internal void CloseEmpty()
        {
            if(Slot.childItem!=null || !ReferenceEquals(cup.contentWindow,window))return;
            cup.onOneSecondItemFunc-=AfterMove;
            cupRims.Remove(cup);
            cup.SetContentWindow(null);
            window.Destroy();
        }

        internal bool Place(GameItem fruit)
        {
            accepting=fruit;
            try {return MoveItem(fruit,Slot) && ReferenceEquals(Slot.childItem,fruit);}
            finally {accepting=null;CloseEmpty();}
        }

        private void Refresh()
        {
            if(Slot.childItem!=null)
            {
                if(cup.getItemSpriteModifierForItemFunc!=Icon)
                {
                    previousIcon=cup.getItemSpriteModifierForItemFunc;
                    cup.getItemSpriteModifierForItemFunc=Icon;
                }
            }
            else if(cup.getItemSpriteModifierForItemFunc==Icon)
            {
                cup.getItemSpriteModifierForItemFunc=previousIcon;
                previousIcon=null;
            }
            if(!SaveManager.IsDecoding && cup is GameItemElement view && !view.IsDestroyed() &&
                view.background!=null && view.fakeBackground!=null && CustomUIManager.Instance!=null)
                view.HandleInnateModSprite();
        }

        private List<ItemSpriteModifier>? Icon(GameItem item)
        {
            var original=previousIcon?.Invoke(item);
            if(Slot.childItem is not { } fruit || CustomUIManager.Instance is not { } ui || ui==null)return original;
            var piece=ui.GetModSprite(ModEntry.Id,"cooking_cold_fruit",true);
            if(piece==null)return original;
            Color32 color=fruit.identifier switch {
                "wine_berry" or "cooking_dream_fruit" or "nutrifruit"=>new(201,130,225,255),
                "cooking_hydro_apple" or "cooking_sour_pear"=>new(156,213,90,255),
                "cooking_stone_fruit"=>new(255,215,113,255),
                _=>new(251,91,66,255)
            };
            var icons=original==null ? new List<ItemSpriteModifier>() : new List<ItemSpriteModifier>(original);
            icons.Add(new ItemSpriteModifier(piece,new Vector2(0,-4),0,false,0,false,color));
            return icons;
        }
    }

    internal sealed partial class BeverageMachine
    {
        // A full drink dropped on the machine still goes to the left inlet.
        // Only a deliberate drop on the right cup holder opts into garnishing.
        private static bool AtFullCupRim(GameItem incoming,GameSlotInventory slot) =>
            incoming is GameItemElement {identifier:DrinkCupId} cup &&
            !string.IsNullOrEmpty(cup.ReadTagString(VesselStateTag)) &&
            CookingUi.VisibleBoardSlot(cup,slot) && LooseDrinkBatch(cup)!=null;

        internal bool CanHang(GameItem fruit,GameItem cup)=>
            !Juicer && !busy && Error==null && ReferenceEquals(Vessel.childItem,cup) &&
            cup.identifier==DrinkCupId && Accessible(cup,Vessel) && CanUseDrinkPort(cup,false) &&
            CupFruit(cup)==null && (cup.contentWindow==null || cupRims.TryGetValue(cup,out _)) &&
            fruit.unitCount==1 && FreshRimFruit(fruit) && KitchenDropTargets.CanTake(fruit) &&
            WaterHelper.GetCurrentCapacityUL(cup)>0 && LooseDrinkBatch(cup)!=null;

        internal void HangFruit(GameItem fruit,GameItem cup)
        {
            if(!CanHang(fruit,cup))return;
            busy=true;
            try
            {
                var rim=cupRims.TryGetValue(cup,out var existing)?existing:new CupRim(cup);
                if(rim.Place(fruit))Message="双击杯子拖出水果";
            }
            finally {busy=false;}
        }
    }
}
#endif
