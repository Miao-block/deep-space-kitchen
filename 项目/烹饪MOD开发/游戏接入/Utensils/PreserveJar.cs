#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;
internal static partial class CookingGameplay
{
    internal const string PreserveJarId="cooking_preserve_jar";
    internal const string PreserveRecord=ModEntry.Id+".preserve.product.v1";
    private const string PreserveSeal=ModEntry.Id+".preserve.seal.v1";

    private static GameItem MakePreserveJar()
    {
        var item=MakeTool(PreserveJarId,"封存罐","蔬菜配酸料，或太空酸奶配植脂乳粉。扣盖后隔夜取出。").SetValue(32);
        item.SetStack(1);
        item.SetContentWindow(CookingUi.PreserveWindow(item,new PreserveJar(item)));
        return item;
    }

    internal sealed class PreserveJar
    {
        private readonly GameItem owner;
        internal readonly GameSlotInventory Main,Side;
        private bool busy;
        private int shownDay;
        private bool showLatch,showLabel;
        internal PreserveJar(GameItem owner)
        {
            this.owner=owner;
            Main=Slot(true);
            Side=Slot(false);
            owner.onLoaded+=_=>
            {
                Lock(owner.IsTag(PreserveSeal));
                RefreshIcon(StoreStation.GetDayCounter());
            };
            var prior=owner.getItemSpriteModifierForItemFunc;
            owner.getItemSpriteModifierForItemFunc=item=>
                IconLayers(prior?.Invoke(item));
            // The owner already receives a native second tick. Only re-read a
            // sealed batch at a day boundary, without scanning other items.
            owner.onOneSecondItemFunc+=(item,_,_)=>
            {
                if(busy || !item.IsTag(PreserveSeal))return;
                int day=StoreStation.GetDayCounter();
                if(day!=shownDay)RefreshIcon(day);
            };
            Main.onSlotRemoveItemLateFunc+=(_,_,_)=>{if(!busy)RefreshIcon(StoreStation.GetDayCounter());};
            Main.onSlotAddItemLateFunc+=(_,_,_)=>{if(!busy)RefreshIcon(StoreStation.GetDayCounter());};
        }

        private List<ItemSpriteModifier>? IconLayers(List<ItemSpriteModifier>? prior)
        {
            if(!showLatch && !showLabel || CustomUIManager.Instance is not {} ui || ui==null)return prior;
            var pieces=prior==null?new List<ItemSpriteModifier>(2):new List<ItemSpriteModifier>(prior);
            void Add(string key)
            {
                if(ui.GetModSprite(ModEntry.Id,key,true) is {} icon && icon!=null)
                    pieces.Add(new ItemSpriteModifier(icon,default,0,false,pieces.Count,false,UnityEngine.Color.white));
            }
            if(showLatch)Add("cooking_preserve_latch");
            if(showLabel)Add("cooking_preserve_ready");
            return pieces;
        }

        private void RefreshIcon(int today)
        {
            shownDay=today;
            var status=Inspect(today);
            bool latch=status is Status.Waiting or Status.Mature or Status.Damaged;
            bool label=status is Status.Product or Status.Mature;
            if(latch==showLatch && label==showLabel)return;
            showLatch=latch;showLabel=label;
            if(owner is GameItemElement view && !view.IsDestroyed() && CustomUIManager.Instance!=null)
                view.HandleInnateModSprite();
        }
        private GameSlotInventory Slot(bool main)
        {
            var slot=new GameSlotInventory(3,3,false,false){identifier=ModEntry.Id+(main?".preserve.main":".preserve.side")};
            bool Accept(GameItem i)=>ReferenceEquals(i,slot.childItem) || (!busy && !owner.IsTag(PreserveSeal) &&
                slot.childItem==null && ((main?i.identifier is "cooking_leaf_cabbage" or "cooking_cucumber":
                i.identifier is "cooking_vinegar" or "cooking_acid_grass") ||
                (i.identifier==(main?PreserveBatch.Yogurt:PreserveBatch.MilkPowder) && Cellar.CanSetCurd)));
            slot.mayInventoryAddItemFunc=(i,_)=>Accept(i);
            slot.maxSlotAddItemFunc=(i,_,_)=>Accept(i)?1:0;
            slot.maxSlotAmountItemFunc=(_,_,_)=>1;
            return slot;
        }
        private void Lock(bool locked)
        {
            Main.overrideLockRemove=Side.overrideLockRemove=locked;
            Main.overrideLockInsert=Side.overrideLockInsert=locked;
        }
        private bool Owned=>owner.parentInventory!=null && !(owner is GameItemElement view && view.IsDestroyed()) &&
            !ReferenceEquals(owner.parentInventory,EmporiumEntry.Instance?.soldElement) && GeneralHelper.IsItemEffectivelyOwned(owner);
        internal enum Status { Missing, CanSeal, Waiting, Mature, Product, Damaged, NoDay }
        private PreserveBatch? Read()
        {
            if(!owner.IsTag(PreserveSeal))return null;
            try { return JsonConvert.DeserializeObject<PreserveBatch>(owner.ReadTagString(PreserveSeal)); }
            catch(JsonException) { return null; }
        }
        internal Status Inspect(int today)
        {
            var main=Main.childItem;
            var side=Side.childItem;
            if(!owner.IsTag(PreserveSeal) && main?.IsTag(PreserveRecord)==true)return Status.Product;
            if(today<=0)return Status.NoDay;
            string recipe=PreserveBatch.ProductFor(main?.identifier??"",side?.identifier??"");
            bool valid=recipe!="" && main!.unitCount==1 && side!.unitCount==1 &&
                ReferenceEquals(main.parentInventory,Main) && ReferenceEquals(side.parentInventory,Side) &&
                FreshForKitchen(main) && FreshForKitchen(side) &&
                (side.identifier!="cooking_vinegar" || SpiceLeft(side)>0);
            if(!owner.IsTag(PreserveSeal))
                return valid && (recipe!=PreserveBatch.Curd || Cellar.CanSetCurd)?Status.CanSeal:Status.Missing;
            var seal=Read();
            if(!valid || seal==null || seal.Day<=0 || seal.Day>today || seal.Product!=recipe ||
                seal.MainIdentity!=main!.uniqueId || seal.SideIdentity!=side!.uniqueId)return Status.Damaged;
            return seal.Ready(today)?Status.Mature:Status.Waiting;
        }
        internal string Hint(int today)=>Inspect(today) switch
        {
            Status.CanSeal=>"扣盖封存", Status.Waiting=>"明早可取", Status.Mature=>"开罐", Status.Product=>"可取出",
            Status.Damaged=>"封存记录异常，点击解扣取回配料", Status.NoDay=>"等营业日确定后再开罐", _=>PairHint()
        };
        private string PairHint()
        {
            var main=Main.childItem;
            var side=Side.childItem;
            if(main==null||side==null)return "缺料";
            if(!FreshForKitchen(main))return "换新主料";
            if(PreserveBatch.ProductFor(main.identifier,side.identifier)=="")
                return main.identifier switch
                {
                    "cooking_cucumber"=>"换配给醋",
                    "cooking_leaf_cabbage"=>"换酸填料草",
                    PreserveBatch.Yogurt=>"换植脂乳粉",
                    _=>"更换主料"
                };
            if(side.identifier=="cooking_vinegar"&&SpiceLeft(side)<=0)return "醋已用完";
            if(!FreshForKitchen(side))return "换新辅料";
            if(main.identifier==PreserveBatch.Yogurt&&!Cellar.CanSetCurd)return "凝乳未开放";
            return "检查配料";
        }
        internal string Act(int today)
        {
            if(!Owned || busy)return "请先放好封存罐";
            busy=true;
            try
            {
                var status=Inspect(today);
                if(status==Status.Damaged)
                {
                    owner.DisableTag(PreserveSeal,false);
                    Lock(false);
                    return "已解扣，请取回配料";
                }
                if(status is not (Status.CanSeal or Status.Mature))return Hint(today);
                var main=Main.childItem!;
                var side=Side.childItem!;
                if(!GeneralHelper.IsItemEffectivelyOwned(main) || !GeneralHelper.IsItemEffectivelyOwned(side) ||
                    ItemPinHelper.IsPinned(main) || ItemPinHelper.IsPinned(side))return "请检查配料";
                string product=PreserveBatch.ProductFor(main.identifier,side.identifier);
                if(status==Status.Mature)return Finish(main,side,product);
                if(Main.IsRemoveLocked() || Side.IsRemoveLocked())return "配料已锁定";
                var seal=new PreserveBatch {Day=today,MainIdentity=main.uniqueId,SideIdentity=side.uniqueId,Product=product};
                owner.ModifyTag(PreserveSeal,t=>t.Enable().SetString(JsonConvert.SerializeObject(seal)),false);
                Lock(true);
                return "明早可取";
            }
            finally{busy=false;RefreshIcon(today);}
        }

        private string Finish(GameItem main,GameItem side,string id)
        {
            bool vinegar=side.identifier=="cooking_vinegar";
            int uses=vinegar?SpiceLeft(side):1;
            if(uses<=0)return "缺料";
            var product=MakePreserved(main,side,id);
            if(product==null)return "配料记录异常";
            decimal price=vinegar?SpicePrice(side):0;
            bool done=false;
            Lock(false);
            try
            {
                if(!Main.Expel(main) || (uses==1 && !Side.Expel(side)) || !Main.UncheckedAccept(product))return "罐内没有空位";
                if(uses>1)MarkSpice(side,price,uses-1);
                owner.DisableTag(PreserveSeal,false);done=true;
                main.Destroy();if(uses==1)side.Destroy();
                return "可取出";
            }
            finally
            {
                if(!done)
                {
                    if(product.parentInventory!=null)Main.Expel(product);
                    product.Destroy();
                    if(main.parentInventory==null)Main.UncheckedAccept(main);
                    if(side.parentInventory==null)Side.UncheckedAccept(side);
                    if(uses>1 && SpiceLeft(side)!=uses)MarkSpice(side,price,uses);
                    Lock(true);
                }
            }
        }
    }

    private static GameItem? MakePreserved(GameItem main,GameItem side,string id)
    {
        var inputs=new Pan(PanKind.StewPot);
        if(TryLoadFood(inputs,main)==null)return null;
        if(side.identifier=="cooking_vinegar")
        {
            if(AddSeasoning(inputs,side)==null)return null;
        }
        else if(TryLoadFood(inputs,side)==null)return null;
        var meal=inputs.FinishScored("封存用料",1).Single();
        var product=ModHelper.SpawnItem(id);
        if(product==null)return null;
        var def=PantryFoods[id];
        var single=new Pan(PanKind.StewPot);
        var tastes=new Dictionary<string,decimal>(meal.Tastes);
        if(!tastes.ContainsKey("酸味"))tastes["酸味"]=1;
        var part=single.AddIngredient(def.Name,tags:def.Tags.Concat(meal.Tags.Keys.Where(tag=>Soup.IsRiskTag(tag) || tag is "人类来源" or "动物来源" or "鼠类来源" or "肉源不明")).Append("可取出").Distinct(),
            tastes:tastes,effects:meal.Effects,cost:meal.Cost,calories:meal.Calories)!;
        var material=part.Contents.Material;
        material.SourceAmounts=new Dictionary<string,decimal>(meal.SourceAmounts);
        material.BoundLiquids=new Dictionary<string,decimal>(meal.Contents.Material.BoundLiquids);
        material.ForeignTrace=meal.Contents.Material.ForeignTrace;
        material.DustUnits=meal.Contents.Material.DustUnits;
        material.AddedSaltUnits=meal.Contents.Material.AddedSaltUnits;
        var sources=material.IngredientAmountsById;
        foreach(var pair in meal.IngredientAmountsById)sources[pair.Key]=pair.Value;
        if(side.identifier=="cooking_vinegar")sources[side.identifier]=1m/SpiceUses;
        product.ModifyTag(PreserveRecord,t=>t.Enable().SetString(JsonConvert.SerializeObject(single.CaptureState())),false);
        long value=(long)decimal.Floor(meal.Cost);
        product.SetValue(value);product.unitBaseValue=value;
        product.ModifyTag(FoodItemHelper.CALORIE_VALUE_TAG,t=>t.Enable().SetInt(meal.Calories),false);
        ModHelper.SetItemOwnerShip(product,true);
        return product;
    }
}
#endif
