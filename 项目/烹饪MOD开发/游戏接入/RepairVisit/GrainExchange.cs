#if COOKING_WALL
using ProbablyStolenCooking.Core;
namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal sealed class GrainReceipt
    {
        public Cellar.Part[] Ingredients=Array.Empty<Cellar.Part>();
        public int BrewedDay, Vintage, Age, Quality; public long SourceBottle,OutputBottle;
        public long InputValue;
    }
    internal static bool TryVerifyGrainSpirit(GameItem? item,out string why,out int? brewedDay)
    {
        brewedDay=null;
        if(item?.identifier!=DrinkBottleId || ReadSeal(item) is not {Grain:{} r} seal)
#if COOKING_DISABLE_GRAIN_EXCHANGE
            why="需要原封的高度粮食酒。";
#else
            why="只收原封高度粮食酒。后柜台只放一瓶纯麦原酒，拨维修站电话找退休厨师寄换。";
#endif
        else if(seal.Day<=0 || r.BrewedDay<0 || r.BrewedDay>seal.Day || r.Vintage<=0 || r.Quality<=0 ||
            r.Age<0 || r.SourceBottle<=0 || item.uniqueId!=r.OutputBottle || r.OutputBottle<=0 || r.InputValue<0 || r.Ingredients==null || r.Ingredients.Any(p=>p==null || p.Units<=0) ||
            // Only old, yeast-backed receipts predate recorded brewing days.
            !r.Ingredients.Any(p=>!p.IsYeast) || (r.BrewedDay==0 && !r.Ingredients.Any(p=>p.IsYeast)) ||
            r.Ingredients.Where(p=>!p.IsYeast).Any(p=>p.Id!=Cellar.GrainId || p.Origin!="产地未登记"))
            why="原酒品质、麦粒来源或酿成记录不全。";
        else if(item.unitCount!=1 || item.contentWindow?.childElement is GameInventory bin && bin.childItems.Any() ||
            item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) || WaterHelper.GetLiquidParts(item).Any(n=>n!=0) ||
            ReadDrinkBottle(item) is not {} d || d.WaterMicroliters!=500000 || d.OilMicroliters!=0 || d.SolidAmount!=0 || d.LooseItems.Count!=0 || d.Effects.Count!=0 || d.Contents.Material.ForeignTrace ||
            d.IngredientAmountsById.Count!=1 ||
            d.NativeSolutes.Count!=1 || d.NativeSolutes.GetValueOrDefault("alcohol")!=225000 ||
            d.IngredientAmountsById.GetValueOrDefault(Cellar.GrainId)!=r.Ingredients.Where(p=>!p.IsYeast).Sum(p=>(decimal)p.Units))
            why="封口或实装不符，须为 500 mL、酒精 45% 的原交货瓶。";
        else {why="";brewedDay=r.BrewedDay==0?null:r.BrewedDay;return true;}
        return false;
    }
    internal static GameItem? GrainBottle(GameItem source,int day)
    {
        if(!Cellar.GrainSource(source,out var parts,out int brewed,out int quality) || day<brewed ||
            source.identifier!="wine_bottle" || source.unitCount!=1 || source.uniqueId<=0 ||
            source.ReadTagInt("ALCOHOL_VALUE")<=0)return null;
        var item=ModHelper.SpawnItem(DrinkBottleId);
        if(item==null)return null;
        try
        {
            var batch=new DrinkBatch{Capacity=500000};
            if(!batch.Receive(new(){["water"]=275000,["alcohol"]=225000},20))throw new InvalidOperationException();
            batch.Cost=source.unitValue;
            decimal units=parts.Where(p=>!p.IsYeast).Sum(p=>(decimal)p.Units);
            batch.Material.IngredientAmountsById[Cellar.GrainId]=units;
            batch.Material.SourceAmounts["发芽麦粒"]=units;
            var serving=batch.Fill(500000,"高度粮食酒")!.CaptureState();
            var seal=new DrinkSealState {Day=day,EmptyName=item.name,EmptyValue=BottlePrice,EmptyDescription=item.shortDescription,
                Serving=serving,Grain=new(){Ingredients=parts,BrewedDay=brewed,Vintage=source.ReadTagInt(Cellar.Vintage),
                Age=AgableHelper.GetAge(source),Quality=quality,SourceBottle=source.uniqueId,OutputBottle=item.uniqueId,InputValue=source.unitValue}};
            WriteDrinkSeal(item,seal);
            if(!TryVerifyGrainSpirit(item,out var reason,out _))throw new InvalidOperationException(reason);
            return item;
        }
        catch(Exception e){item.Destroy();log?.Log($"[GRAIN_EXCHANGE] {e.Message}");return null;}
    }

    internal static GameItem? GrainSpiritSample()
    {
        var source=Cellar.GrainSample();
        if(source==null)return null;
        try{return GrainBottle(source,StoreStation.GetDayCounter());}
        finally{source.Destroy();}
    }
    internal static Func<string> GrainOrder()
    {
        var back=EmporiumEntry.Instance?.backInvinvElement;
        var offered=back?.childItems.Where(i=>i.identifier=="wine_bottle").Take(2).ToArray();
        var held=offered?.Length==1?offered[0]:null;
        return ()=>ExchangeGrain(held);
    }
    private static string ExchangeGrain(GameItem? offered)
    {
        var shop=EmporiumEntry.Instance;
        var back=shop?.backInvinvElement;var bag=shop?.invElement;
        if(back==null || bag==null || ReferenceEquals(back,bag) || back.IsRemoveLocked() || bag.IsInsertLocked())
            return "请腾出背包取货格，并解锁后柜台。";
        var wines=back.childItems.Where(i=>i.identifier=="wine_bottle").ToArray();
        if(wines.Length!=1)return "请在后柜台只放一瓶原封的纯麦原酒。";
        var original=wines[0];
        if(!ReferenceEquals(original,offered))return "原瓶已移动，请重新拨号。";
        bool Available()=>back.childItems.Count(i=>i.identifier=="wine_bottle")==1 && !back.IsRemoveLocked() && !bag.IsInsertLocked() && ReferenceEquals(original.parentInventory,back) && original.unitCount==1 &&
            GeneralHelper.IsItemEffectivelyOwned(original) && !ItemPinHelper.IsPinned(original) && original.MayRemove() && original.MaxNumRemove()>=1;
        if(!Available())return "原酒归属或锁定状态不符。";
        var result=GrainBottle(original,StoreStation.GetDayCounter());
        if(result==null)return "只收酿成且品质合格的纯麦原酒，果酒与混酿请留用。";
        bool done=false;
        try
        {
            ModHelper.SetItemOwnerShip(result,true);
            if(!MoveItem(result,bag))return "背包需要一块 1×2 的取货空位，原酒仍在后柜台。";
            if(!Available() || !back.Expel(original))return "原瓶已移动，请重新拨号。";
            done=true;original.Destroy();return "退休厨师收到了纯麦原酒。高度粮食酒已放入背包。";
        }
        finally {if(!done){result.parentInventory?.Expel(result);result.Destroy();}}
    }
}
#endif
