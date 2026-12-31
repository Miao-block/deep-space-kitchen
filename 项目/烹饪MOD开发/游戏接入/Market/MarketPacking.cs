#if COOKING_WALL
using HarmonyLib;
using ProbablyStolenCooking.Core;
namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const string Invoice=MarketKey+".invoice";
    internal static void ClearMarketReceipt(GameItem item)
    {
        item.state.dict.Remove(Invoice);
        item.modifiedState?.dict.Remove(Invoice);
    }
    internal static string MarketSource(GameItem? item)=>
        ReadMarketInvoice(item,out var good,out _,out _)?good!.Place.ToString().ToLowerInvariant():"";
    internal static decimal? MarketCost(GameItem? item)=>
        ReadMarketInvoice(item,out _,out var cost,out var units)?(decimal)cost/units:null;

    private static bool ReadMarketInvoice(GameItem? item,out MarketGood? good,out int cost,out int units)
    {
        good=null;cost=units=0;
        if(item==null || !item.IsTag(Invoice))return false;
        var parts=item.ReadTagString(Invoice)?.Split('|');
        return parts?.Length==5 && (good=MarketCatalog.Find(parts[0]))!=null && good.Item==item.identifier &&
            int.TryParse(parts[3],out cost) && cost>0 && int.TryParse(parts[4],out units) &&
            units>0 && units<=MarketCatalog.MaxUnits;
    }

    private static bool MarketAvailable(MarketGood good)=>DirectoryMaster.GetFactory<GameItem>(good.Item)!=null;

    // A split keeps the tag, but a merge must never transfer a receipt to a
    // different lot. Ordinary items and same-lot stacks keep their native rules.
    [HarmonyPatch(typeof(GameItem),nameof(GameItem.MayStack))]
    private static class ReceiptStack
    {
        private static void Postfix(GameItem __instance,GameItem __0,ref bool __result)
        {
            if(!__result || __0==null)return;
            bool a=__instance.IsTag(Invoice),b=__0.IsTag(Invoice);
            if(a || b)__result=a && b && __instance.ReadTagString(Invoice)==__0.ReadTagString(Invoice);
        }
    }

    private sealed class MarketPacking
    {
        private sealed class Piece
        {
            internal readonly GameItem Item;
            internal readonly int Id;
            internal readonly string Tag;
            internal GameGridInventory? Target;
            internal GridShape? Shape;
            internal Piece(GameItem item,int id,string tag){Item=item;Id=id;Tag=tag;}
        }
        private readonly List<Piece> pieces=new();
        internal bool Confirmed;

        private bool Spawn(PlayerStore store,MarketGood good,MarketParcel receipt)
        {
            GameItem item=good.Item=="nutrifruit"?PreBuiltItemHelper.CreateNutrifruitNormal():ModHelper.SpawnItem(good.Item);
            if(item==null || item.parentInventory!=null || pieces.Any(x=>ReferenceEquals(x.Item,item)))return false;
            if(item.uniqueId<=0)item.uniqueId=store.GetUniqueID();
            string tag=$"{good.Code}|{receipt.Id}|{receipt.Day}|{receipt.Cost}|{receipt.Units}";
            var piece=new Piece(item,item.uniqueId,tag);
            pieces.Add(piece);
            if(item.identifier!=good.Item || item.unitCount!=1 || item.uniqueId<=0 || item.modifiedShape==null)return false;
            ModHelper.SetItemOwnerShip(item,true);
            switch(good.Code)
            {
                case "wine":
                    if(!CookingGameplay.IsImportedWine(item))return false;
                    break;
                case "water":
                    const int purity=9800;
                    if(WaterHelper.GetFreeCapacity(item)!=2000000)return false;
                    WaterHelper.AddWater(item,WaterFeatureHelper.GetPurityArrayIndex(purity),
                        2000000,true,purity,purity,true);
                    if(WaterHelper.GetFreeCapacity(item)!=0 || WaterHelper.GetWaterPurity(item)!=purity ||
                        WaterFeatureHelper.GetCurrentWaterDisplay(item)!=WaterFeatureHelper.GetWaterDisplayName(purity))
                        return false;
                    break;
                case "pear": case "gf5":
                    CookingGameplay.PearShipment.Mark(item,null!,receipt.Day);
                    break;
                case "cargo":
                    if(!string.IsNullOrEmpty(item.ReadTagString("MEAT_TYPE_TAG")))return false;
                    item.ModifyTag(MeatOrigin.CargoCut,t=>t.Enable(),false);
                    break;
                case "smuggled":case "stolen":case "cache":
                    StolenHelper.InitStolenItem(item,0);
                    break;
            }
            item.ModifyTag(Invoice,t=>t.Enable().SetString(tag),false);
            return GeneralHelper.IsItemOwned(item) && item.ReadTagString(Invoice)==tag;
        }

        // Preflight every piece against the live grid and earlier reservations.
        // Inventory callback code sees nothing at all if even the last item
        // would fail. Reserve larger footprints first to avoid fragmenting rows.
        internal bool Prepare(PlayerStore store,MarketPlan plan,GameGridInventory[] targets,out string reason)
        {
            reason="请腾出空间，整批货物未入库。";
            if(targets.Length==0)return false;
            var ids=new HashSet<int>(EmporiumEntry.Instance.GetAllItems().Select(i=>i.uniqueId));
            foreach(var receipt in plan.Goods)
            {
                var good=receipt.Product();
                for(int i=0;i<receipt.Units;i++)
                    if(!MarketAvailable(good) || !Spawn(store,good,receipt) || !ids.Add(pieces[^1].Id))
                    {reason=good.Name+" 暂时无法交付，未扣款。";return false;}
            }
            pieces.Sort((a,b)=>
            {
                var x=a.Item.modifiedShape;var y=b.Item.modifiedShape;
                int size=(y.width*y.height).CompareTo(x.width*x.height);
                return size!=0?size:a.Id.CompareTo(b.Id);
            });
            var layouts=targets.Select(t=>new Layout(t)).ToArray();
            foreach(var piece in pieces)
                if(!layouts.Any(t=>t.TryPlace(piece)))return false;
            return true;
        }

        private sealed class Layout
        {
            private readonly GameGridInventory grid;
            private readonly List<GridShape> reserved=new();
            private readonly List<GameItem> ignore=new();
            private readonly HashSet<string> full=new();
            internal Layout(GameGridInventory target)=>grid=target;
            internal bool TryPlace(Piece piece)
            {
                var item=piece.Item;
                if(grid.IsInsertLocked() || full.Contains(item.identifier))return false;
                // Use the native admission checks first, including mayAdd hooks.
                var native=grid.TryFindOneValidInventorySlot(item);
                if(native?.inventory!=grid || native.item!=item || native.numTransfer<item.unitCount)return false;
                var surface=grid.inventoryShape;
                var form=native.itemGridShape??item.modifiedShape;
                var builder=new GridShapeBuilder(form);
                for(int y=0;y<=surface.height-form.height;y++)
                for(int x=0;x<=surface.width-form.width;x++)
                {
                    var shape=builder.SetPosition(surface.minX+x,surface.minY+y).Build();
                    if(reserved.Any(g=>g.Intersects(shape,null)) ||
                        !grid.CheckShapePlacement(item,shape,ignore))continue;
                    piece.Target=grid;piece.Shape=shape;reserved.Add(shape);
                    return true;
                }
                full.Add(item.identifier);return false;
            }
        }

        internal bool PutAway()
        {
            var ignore=new List<GameItem>();
            foreach(var piece in pieces)
            {
                var item=piece.Item;
                if(piece.Target is not { } grid || piece.Shape is not { } shape ||
                    item.parentInventory!=null || grid.IsInsertLocked() ||
                    !grid.CheckShapePlacement(item,shape,ignore))return false;
                item.modifiedShape=shape;
                if(!grid.UncheckedAccept(item))return false;
            }
            return Complete();
        }

        internal bool Complete()=>pieces.All(p=>p.Target!=null && p.Item.parentInventory==p.Target &&
            p.Target.childItems.Contains(p.Item) && p.Item.uniqueId==p.Id && p.Item.unitCount==1 &&
            GeneralHelper.IsItemOwned(p.Item) && p.Item.ReadTagString(Invoice)==p.Tag);

        internal void Discard()
        {
            // No native stack was modified. Only detach the items this receipt created.
            for(int i=pieces.Count-1;i>=0;i--)
            {
                GameItem item=pieces[i].Item;
                try
                {
                    if(item.parentInventory is { } bin)bin.Expel(item);
                }
                catch(Exception ex){UnityEngine.Debug.LogError("[CookingMarket] return: "+ex);}
                try {item.Destroy();}
                catch(Exception ex){UnityEngine.Debug.LogError("[CookingMarket] release: "+ex);}
            }
        }
    }
}
#endif
