#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal const string DrinkRackId = "cooking_drink_rack";
    internal const int DrinkRackCapacity = 8;
    private const long DrinkRackPrice = 38;
    internal const string CupRackId="cooking_cup_rack", BottleRackId="cooking_bottle_rack";
    private const string RackStock=ModEntry.Id+".empty_vessel_count.v1";
    internal static int RackLimit(GameItem rack)=>rack.identifier==CupRackId ? 20 : 12;
    internal static int RackQuantity(GameItem rack)=>Math.Clamp(rack.ReadTagInt(RackStock),0,RackLimit(rack));
    private static string RackVessel(GameItem rack)=>rack.identifier==CupRackId ? DrinkCupId : DrinkBottleId;
    internal static string RackArt(string id,int n,int max)=>n>=max?id:id+"_n"+Math.Max(0,n);
    internal static void SetRackQuantity(GameItem rack,int quantity)
    {
        int n=Math.Clamp(quantity,0,RackLimit(rack));
        bool cup=rack.identifier==CupRackId;
        rack.ModifyTag(RackStock,t=>t.Enable().SetInt(n),false);
        rack.SetName((cup?"饮料杯托":"饮料瓶托")+$"（{n}/{RackLimit(rack)}）");
        rack.unitValue=DrinkRackPrice+n*(cup?CupPrice:BottlePrice);
        BottleSprite(rack,RackArt(rack.identifier,n,RackLimit(rack)));
        rack.Validate();
    }

    private static GameItem MakeEmptyRack(bool cups)
    {
        var rack=MakeTool(cups?CupRackId:BottleRackId,cups?"饮料杯托":"饮料瓶托",
            (cups?"收纳 20 只空饮料杯。":"收纳 12 只空饮料瓶。")+"拖入空容器收纳，点击取出一只。").SetStack(1);
        SetRackQuantity(rack,RackLimit(rack));
        rack.onLoaded+=i=>SetRackQuantity(i,RackQuantity(i));
        rack.mayItemTargetThisFunc=CanPackVessel;
        rack.canItemTargetThisFunc=CanPackVessel;
        rack.onItemTargetThisFunc=PackVessel;
        rack.mayActivateSlotItemFunc=(i,_,_)=>RackQuantity(i)>0 && GeneralHelper.IsItemEffectivelyOwned(i);
        rack.canActivateSlotItemFunc=rack.mayActivateSlotItemFunc;
        rack.onActivateSlotItemFunc=(i,inv,_)=>ReleaseVessel(i,inv);
        return rack;
    }

    private static bool CanPackVessel(GameItem carried,GameItem rack)
    {
        if (rack==null || rack.identifier is not (CupRackId or BottleRackId) || carried==null ||
            ReferenceEquals(carried,rack) || carried.unitCount!=1 || RackQuantity(rack)>=RackLimit(rack) ||
            !GeneralHelper.IsItemEffectivelyOwned(rack) || !GeneralHelper.IsItemEffectivelyOwned(carried) ||
            ItemPinHelper.IsPinned(carried)) return false;
        if (carried.identifier==rack.identifier) return RackQuantity(carried)>0;
        return carried.identifier==RackVessel(rack) && !IsDrinkBottle(carried) && CupFruit(carried)==null &&
            !GeneralHelper.HasCustomName(carried) && carried.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) &&
            WaterHelper.GetCurrentCapacityUL(carried)==0 && WaterHelper.GetFilterItem(carried)==null &&
            string.IsNullOrEmpty(carried.ReadTagString(VesselStateTag));
    }

    private static void PackVessel(GameItem carried,GameItem rack)
    {
        if(!CanPackVessel(carried,rack)) return;
        int stock=RackQuantity(rack);
        if(carried.identifier==rack.identifier)
        {
            int count=RackQuantity(carried);
            int n=Math.Min(count,RackLimit(rack)-stock);
            SetRackQuantity(carried,count-n);
            SetRackQuantity(rack,stock+n);
        }
        else
        {
            if (carried.parentInventory is { } origin && !origin.Expel(carried)) return;
            carried.Destroy();
            SetRackQuantity(rack,stock+1);
        }
        PlayRackSound(true);
    }

    private static void ReleaseVessel(GameItem rack,GameInventory? preferred)
    {
        int count=RackQuantity(rack);
        if(count<=0 || !GeneralHelper.IsItemEffectivelyOwned(rack)) return;
        var item=ModHelper.SpawnItem(RackVessel(rack));
        if(item==null) return;
        ModHelper.SetItemOwnerShip(item,true);
        var shop=EmporiumEntry.Instance;
        if ((preferred!=null && preferred!=shop?.frontInvinvElement && MoveItem(item,preferred)) ||
            (shop?.invElement!=null && MoveItem(item,shop.invElement)) ||
            (shop?.backInvinvElement!=null && MoveItem(item,shop.backInvinvElement)))
        {
            SetRackQuantity(rack,count-1);
            PlayRackSound(false);
        }
        else if (item.parentInventory==null)
        {
            item.Destroy();
            EmporiumAudioPlayer.Instance?.audioNegativeTwoBeep?.Play();
        }
    }

    private static GameItem MakeDrinkRack()
    {
        var rack = MakeTool(DrinkRackId,"八孔杯瓶托（旧式）",
            "可放八只饮料杯或饮料瓶，空杯、散装和封好的都能放。拖到托架收纳，打开后逐只取出。")
            .SetValue(DrinkRackPrice);
        rack.SetStack(1);
        rack.flavorText="退休咖啡师把杯孔加深了两厘米。此后再没听人问过，洒在裤子上的那杯算谁的。";
        // One native inventory per well. Preserve object identity, seal, labels,
        // volume and all third-party tags. Never merge into a count or respawn.
        var wells = Enumerable.Range(0,DrinkRackCapacity).Select(n =>
            new GameSlotInventory(1,2,false,false) { identifier=ModEntry.Id+".cup_well_"+n }).ToArray();
        bool Allowed(GameItem cup) => cup!=null && cup.unitCount==1 &&
            cup.identifier is DrinkCupId or DrinkBottleId &&
            GeneralHelper.IsItemEffectivelyOwned(cup) && GeneralHelper.IsItemEffectivelyOwned(rack);
        void Refresh()
        {
            int used=wells.Count(s=>s.childItem!=null);
            BottleSprite(rack,RackArt(DrinkRackId,used,DrinkRackCapacity));
            rack.contentWindow?.SetTitle($"杯瓶托　{used}/{DrinkRackCapacity}");
        }
        foreach (var well in wells)
        {
            bool Fits(GameItem cup) => cup!=null && (ReferenceEquals(well.childItem,cup) ||
                (well.childItem==null && Allowed(cup)));
            well.mayInventoryAddItemFunc=(cup,_)=>Fits(cup);
            well.maxSlotAddItemFunc=(cup,_,_)=>Fits(cup)?1:0;
            well.maxSlotAmountItemFunc=(_,_,_)=>1;
            well.onSlotAddItemLateFunc+=(_,_,_)=>Refresh();
            well.onSlotRemoveItemLateFunc+=(_,_,_)=>Refresh();
        }
        GameSlotInventory? FreeWell(GameItem cup) =>
            Allowed(cup) && !wells.Any(w=>ReferenceEquals(w.childItem,cup))
                ? wells.FirstOrDefault(w=>w.childItem==null) : null;
        rack.mayItemTargetThisFunc=(cup,_)=>FreeWell(cup)!=null;
        rack.canItemTargetThisFunc=rack.mayItemTargetThisFunc;
        rack.onItemTargetThisFunc=(cup,_)=>
        {
            if (FreeWell(cup) is { } well) MoveItem(cup,well);
        };
        rack.SetContentWindow(CookingUi.CupTrayWindow(wells));
        rack.onLoaded+=i=>
        {
            if (!GeneralHelper.HasCustomName(i)) i.SetName("八孔杯瓶托（旧式）");
            Refresh();
        };
        Refresh();
        return rack;
    }
}

internal static partial class CookingUi
{
    internal static PixelWindow CupTrayWindow(GameSlotInventory[] wells)
    {
        var rows=SlotRows(wells,4,24,40);
        return MachineHelper.CreateMachineryWindow(true, MachineHelper.Panel("杯瓶",rows,"cup_tray",false));
    }
}
#endif
