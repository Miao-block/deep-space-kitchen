#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using System.Runtime.CompilerServices;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string DoughRecord=ModEntry.Id+".dough.v1", DoughMachineRecord=ModEntry.Id+".dough_station.v1";
    private const string DoughPieceKey="cooking_dough_piece";
    private static readonly ConditionalWeakTable<GameItem,DoughStation> doughStations=new();

    internal static void AttachDoughStation(GameItem owner,bool advanced=false,bool auto=false)
    {
        var station=doughStations.GetValue(owner,o=>new DoughStation(o,advanced,auto));
        owner.SetStack(1);
        owner.SetContentWindow(CookingUi.CreateDoughWindow(owner,station));
        if(owner.identifier==BowlId)BindRinseBowl(owner);
    }

    internal static DoughStation EnsureBoardDough(GameItem owner) =>
        doughStations.GetValue(owner,o=>new DoughStation(o,false,false));

    internal static bool DoughInBowl(GameItem item) =>
        item.identifier==BowlId && (BowlPiece(item)!=null || !string.IsNullOrEmpty(item.ReadTagString(DoughMachineRecord)));

    private static DoughBatch DecodeDough(string data)
    {
        var batch=JsonConvert.DeserializeObject<DoughBatch>(data) ?? throw new JsonException("空白案记录");
        const int size=DoughBatch.Side*DoughBatch.Side;
        if(batch.Volume<0 || batch.Volume>batch.Capacity || batch.Count<1 || batch.Count>batch.MaxCount ||
           batch.Cost<0 || batch.Calories<0 || batch.Materials.Values.Any(x=>x<0) ||
           batch.SheetOil<0 || batch.SheetOil>batch.Oil || batch.SheetOil>batch.Materials.GetValueOrDefault("oil") ||
           batch.FoldedOil && !batch.HasOilLayers ||
           batch.Materials.Values.Sum()!=batch.Volume || batch.Ingredients.Values.Sum()!=batch.Volume ||
           batch.Depth.Length!=size || batch.Crack.Length!=size || batch.Toast.Length!=size || batch.Bubble.Length!=size)
            throw new JsonException("白案记录与物料不符");
        return batch;
    }

    internal static DoughBatch? ReadDough(GameItem item) =>
        item.IsTag(RecoveredTag) ? null : RawDough(item);

    private static DoughBatch? RawDough(GameItem item)
    {
        if(item.identifier!=DoughPieceKey || !item.IsTag(DoughRecord)) return null;
        try { return DecodeDough(item.ReadTagString(DoughRecord)); }
        catch(Exception e){log?.Log("[DOUGH_PIECE_READ] "+e.Message);return null;}
    }

    private static void DisplayDough(GameItem item,DoughBatch batch)
    {
        var icon=batch.Name switch
        {
            "面皮" or "面片"=>"sheet","面条"=>"noodles","饺子"=>"dumpling","包子"=>"bun",
            "层酥饼" or "面饼" or "馅饼" or "开放式饼坯"=>"pie","层酥卷" or "面卷" or "夹馅面卷"=>"roll","汤圆"=>"ball",
            "混合粉" or "油酥"=>"flour_mix",_=>"piece"
        };
        item.SetSprite(ModEntry.Id,"cooking_dough_"+icon);
        item.useSpriteFromMod=true;
        long price=(long)decimal.Floor(batch.Cost);
        item.SetName(batch.Name+(batch.Count>1?$" ×{batch.Count}":"")).SetValue(price);
        item.unitBaseValue=price;
        FoodItemHelper.SetCalories(item,(int)decimal.Floor(batch.Calories));
        item.shortDescription=string.Empty; // Dynamic hover is rendered by IntermediateSummary.
    }

    internal static void RestoreDoughPiece(GameItem item)
    {
        if(RawDough(item) is { } batch)DisplayDough(item,batch);
    }
    internal static void WriteDough(GameItem item,DoughBatch batch)
    {
        if(batch.IsEmpty || item.identifier!=DoughPieceKey) throw new ArgumentException("面坯物品不匹配");
        var data=JsonConvert.SerializeObject(batch);
        item.ModifyTag(DoughRecord,t=>t.Enable().SetString(data),false);
        DisplayDough(item,batch);
    }

    private const string FilmTag=ModEntry.Id+".dough_film.v1";
    private const int FilmSize=10;
    private static int Sheets(GameItem item)=>item.IsTag(FilmTag)?Math.Clamp(item.ReadTagInt(FilmTag),0,FilmSize):FilmSize;
    private static void FilmLabel(GameItem item)
    {
        int left=Sheets(item);
        item.shortDescription=$"剩余 {left}/{FilmSize} 张。揭膜后可在同一盆面团上反复盖回，取空后换新。";
        long price=(4L*left+FilmSize-1)/FilmSize;
        item.SetValue(price);
        item.unitBaseValue=price;
    }
    private static void SetSheets(GameItem item,int n)
    {
        item.ModifyTag(FilmTag,t=>t.Enable().SetInt(n),false);
        FilmLabel(item);
    }

    internal sealed class DoughStation
    {
        private readonly GameItem owner;
        private bool busy,unreadable;
        private GameItem? inserting;
        private readonly long capacity;
        internal DoughBatch Batch {get;private set;}
        internal bool WasteBlocked=>owner.identifier==BowlId && owner.IsTag(WasteSample);
        internal GameItem? Filter=>owner.identifier==BowlId ?
            Tools.childItems.FirstOrDefault(i=>FilterCloth(i) && ReferenceEquals(i.parentInventory,Tools)):null;
        internal bool HasPortion=>owner.identifier==BowlId && BowlPiece(owner)!=null;
        internal bool CanRinse=>!busy && !unreadable && !WasteBlocked && Batch.IsEmpty && inserting==null &&
            Filter==null && !Output.IsInsertLocked() && !Output.IsRemoveLocked();
        internal bool Ready=>!busy && !unreadable && !WasteBlocked && !HasPortion && Filter==null && GeneralHelper.IsItemEffectivelyOwned(owner);
        internal bool Advanced=>Drive!=null;
        internal bool MaterialsOpen,ToolsOpen,ManualShape;
        internal bool Auto {get;}
        internal bool HasFilling=>Batch.Filling>0;
        internal GameGridInventory Materials,Filling,Tools,Output;
        internal MachineDrive? Drive {get;}
        internal bool WindowActive {get;set;}
        internal int LiquidMl {get;set;}=35;
        private long lastSecond=-1;
        internal DoughStation(GameItem item,bool advanced,bool auto)
        {
            owner=item;
            Auto=auto;
            capacity=item.identifier==BowlId?400000L:advanced||auto?3000000L:1500000L;
            Batch=new(){Capacity=capacity};
            Materials=Grid("materials",5,5);
            Filling=Grid("filling",5,5);
            Tools=Grid("tools",6,4);
            Output=Grid("output",6,5);
            if(owner.identifier==BowlId)
            {
                Output.onSlotRemoveItemLateFunc+=(_,_,_)=>RefreshBowl(owner);
                Tools.onSlotRemoveItemLateFunc+=(_,_,_)=>RefreshBowl(owner);
                Tools.onSlotAddItemLateFunc+=(_,_,_)=>RefreshBowl(owner);
            }
            if(advanced || auto) Drive=new MachineDrive(item,4,auto?12:5);
            owner.onLoaded+=_=>Load();
            owner.onOneSecondItemFunc+=(_,_,_)=>
            {
                if(WindowActive || unreadable || busy || Batch.IsEmpty || ChemicalHelper.IsNightSimulationRunning ||
                    lastSecond==secondSequence)return;
                lastSecond=secondSequence;
                if(Batch.Tick(1))Changed();
            };
        }

        private GameGridInventory Grid(string kind,int w,int h)
        {
            var grid=new GameGridInventory(w,h){identifier=ModEntry.Id+".dough_"+kind};
            grid.maxSlotAmountItemFunc=(_,_,_)=>1;
            // Native slot search visits hidden panels too. Always keep existing contents valid.
            grid.mayInventoryAddItemFunc=(i,_)=>ReferenceEquals(i,inserting) || ReferenceEquals(i.parentInventory,grid) ||
                (WindowActive && !busy && !unreadable && !WasteBlocked && !HasPortion && Filter==null && !ReferenceEquals(owner,i) &&
                 (kind switch
                 {
                     "materials"=>MaterialsOpen && Batch.HandMode && Accept(kind,i),
                     "filling"=>MaterialsOpen && !Batch.HandMode && CanFill(i),
                     "tools"=>ToolsOpen && (Accept(kind,i) || owner.identifier==BowlId && Batch.IsEmpty &&
                         !HasPortion && EmptyBowl(owner) && FilterCloth(i) && DurabilityHelper.GetRealDurability(i)>0),
                     _=>false
                 }));
            return grid;
        }

        private static string Tool(string id)=>id switch
        {
            "cooking_dough_roller"=>"roll", "cooking_dough_scraper"=>"flip","welder"=>"heat",
            KnifeId or "kitchen_knife" or "kitchen_cleaver"=>"cut","cooking_dough_film"=>"film",_=>""
        };
        internal bool HasTool(string key)=>Tools.childItems.Any(i=>Tool(i.identifier)==key && Available(i));
        private static bool Available(GameItem item,bool allowStack=false)=>
            (item.unitCount==1 || (allowStack && item.unitCount>1 && !IsFinishedFood(item) && CanFill(item))) &&
            item.parentInventory!=null &&
            item.MayRemove() && !ItemPinHelper.IsPinned(item) && GeneralHelper.IsItemEffectivelyOwned(item);
        private static string Role(string id)=>id switch
        {
            FlourId or "cooking_dough_wheat_flour" or "cooking_dough_corn_flour"=>"flour",
            "cooking_dough_starch" or "cooking_dough_corn_starch"=>"starch",
            "cooking_dough_rice_flour"=>"glue","cooking_dough_gluten"=>"gluten",
            "cooking_dough_alkali"=>"alkali","cooking_dough_soda"=>"soda",
            "wine_yeast" or "wine_superyeast" or "wine_yeast_red"=>"yeast",
            SaltId or "cooking_potassium_salt"=>"salt","cooking_vinegar"=>"acid",_=>"additive"
        };
        private static bool Accept(string kind,GameItem item)
        {
            if(kind=="tools") return Tool(item.identifier)!="";
            if(kind=="output" || item.IsTag(WasteSample) || IsDrinkBottle(item)) return false;
            if(item.identifier==DoughPieceKey) return kind=="materials" && !item.IsTag(RecoveredTag) && item.IsTag(DoughRecord);
            if(item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))return kind=="materials" && !DoughInBowl(item);
            if(IsFinishedFood(item))return kind=="filling" && ReadProcessableMeal(item)!=null;
            if(item.IsTag(PulpTag))
            {
                var solid=ReadDrinkSolid(item);
                if(solid==null)return false;
                if(solid.Kind!="mince")return kind=="materials";
                return kind=="filling" && solid.CanFillSheet;
            }
            if(item.identifier==MetalDustId)return kind=="materials";
            if(item.contentWindow!=null || IsPantryPack(item) || IsBatter(item))return false;
            return Role(item.identifier)!="additive" || IsFood(item) || IsSeasoning(item);
        }

        private void Load()
        {
            string data=owner.ReadTagString(DoughMachineRecord);
            if(string.IsNullOrEmpty(data))return;
            try
            {
                var saved=DecodeDough(data);
                if(saved.Volume>capacity)throw new JsonException("面团超出设备容量");
                saved.Capacity=capacity;
                saved.ResumeHand();
                Batch=saved;
            }
            catch(Exception e){ unreadable=true;log?.Log("[DOUGH_STATION_READ] "+e.Message); }
        }

        private void Commit(DoughBatch next)
        {
            if(next.Covered)next.HasSheet=true;
            var json=next.IsEmpty?"":JsonConvert.SerializeObject(next);
            owner.ModifyTag(DoughMachineRecord,t=>t.Enable().SetString(json),false);
            bool updateBowl=owner.identifier==BowlId && Batch.IsEmpty!=next.IsEmpty;
            Batch=next;
            if(updateBowl)try{RefreshBowl(owner);}catch(Exception e){log?.Log("[DOUGH_BOWL_ICON] "+e.Message);}
            if(next.IsEmpty) kneadSeen=false;
        }
        private bool kneadSeen;
        private void KneadReaction()
        {
            if(Batch.IsEmpty){kneadSeen=false;return;}
            if(kneadSeen || !Batch.Formed || Batch.Gluten<35 || Batch.Covered)return;
            kneadSeen=true;
            WallPreview.CameraEvent("knead");
        }
        internal void Changed()
        {
            if(unreadable)return;
            Commit(Batch);
            KneadReaction();
        }
        internal void Overnight()
        {
            if(unreadable||!Batch.Covered||Batch.RestSeconds>=DoughBatch.RestDuration)return;
            Batch.Overnight();
            Changed();
        }
        internal string Act(string command,int count,float x=.5f,float y=.5f)
        {
            if(WasteBlocked)return "请先处理或退回碗内废料";
            if(!Ready || Batch.Table.Held || ItemMouseDragHandler.current?.IsDraggingItem==true) return "请先放下手里的东西";
            busy=true;
            try
            {
                var next=DecodeDough(JsonConvert.SerializeObject(Batch));
                if(command=="cover")return Cover(next);
                if(next.Covered)return "先揭膜";
                switch(command)
                {
                    case "mix":return Mix(next,false);
                    case "auto":
                        if(!Auto || Drive==null)return "需要自动揉面机";
                        if(Drive.Problem() is { } problem)return problem;
                        if(next.Flour<=0||next.Water<=0||next.Filling>0)return "先放粉和水，包馅前揉面";
                        if(!next.AutoKnead(Drive.Quality))return $"已达目标 {DoughBatch.AutomaticTarget(Drive.Quality):0} 或水粉比不适合";
                        if(!Drive.Draw())return "电量不足";
                        Commit(next);Drive.Completed();KneadReaction();return "揉面完成";
                    case "out":case "tear":return OutputBatch(next,command=="tear",count);
                    default:return "没有这个操作";
                }
            }
            catch(Exception ex){log?.Log("[DOUGH_ACTION] "+ex.Message);return "加工失败，请检查材料";}
            finally{busy=false;inserting=null;}
        }

        private string Cover(DoughBatch next)
        {
            if(next.IsEmpty)return "盆里没有面团";
            if(next.Covered){next.HasSheet=true;next.Cover(false);Commit(next);return "已揭膜";}
            if(!next.Cover(true))return "无法覆膜";
            if(next.HasSheet){Commit(next);return "已盖回保鲜膜";}
            var roll=Tools.childItems.FirstOrDefault(i=>Tool(i.identifier)=="film" && Available(i) && Sheets(i)>0);
            if(roll==null || Tools.IsRemoveLocked() || roll.MaxNumRemove()<1)return "请把保鲜膜放进工具栏";
            int left=Sheets(roll);
            next.HasSheet=true;
            if(left==1 && !Tools.Expel(roll))return "保鲜膜无法取用";
            try
            {
                if(left>1)SetSheets(roll,left-1);
                Commit(next);
            }
            catch
            {
                if(left>1)SetSheets(roll,left);
                else
                {
                    inserting=roll;
                    if(!Tools.UncheckedAccept(roll))throw new InvalidOperationException("无法退回保鲜膜");
                }
                throw;
            }
            if(left==1)roll.Destroy();
            return "已覆膜，静置三分钟";
        }
        // The bowl already saves its output grid. Store the original object
        // there, so the same item can be withdrawn or dropped into another pan.
        internal bool StoreFromPan(GameItem item)
        {
            if(owner.identifier!=BowlId || !Ready || !Batch.IsEmpty || Output.IsInsertLocked() ||
                Output.IsRemoveLocked() || Output.childItems.Count!=0 || inserting!=null ||
                !EmptyBowl(owner) || !KitchenDropTargets.CanTake(owner))return false;
            inserting=item;
            try{return MoveItem(item,Output);}
            finally{inserting=null;}
        }
        internal bool MountFilter(GameItem cloth)
        {
            if(!Ready || !Batch.IsEmpty || Tools.IsInsertLocked() || Tools.IsRemoveLocked() ||
                ReferenceEquals(cloth.parentInventory,Tools) || inserting!=null)return false;
            inserting=cloth;
            try{return MoveItem(cloth,Tools);}
            finally{inserting=null;}
        }
        internal bool StorePulp(GameItem pulp)=>!busy && !unreadable && !HasPortion &&
            !WasteBlocked && Batch.IsEmpty && inserting==null && Put(pulp);

        private bool Put(GameItem item)
        {
            ModHelper.SetItemOwnerShip(item,true);
            inserting=item;
            try{return MoveItem(item,Output);}
            finally{inserting=null;}
        }
        internal string Cut(float x,float y,float u,float v)
        {
            if(!Ready || !HasTool("cut") || Batch.Covered || ItemMouseDragHandler.current?.IsDraggingItem==true)
                return "请检查厨刀和工作面";
            busy=true;
            try
            {
                var next=DecodeDough(JsonConvert.SerializeObject(Batch));
                var part=next.Cut(x,y,u,v);
                if(part!=null)return Emit(next,part);
                if(!next.Stroke("cut",x,y,u,v))return "请沿面坯划过";
                Commit(next);
                return "已划刀，切穿单份无馅面坯可分离";
            }
            catch(Exception ex){log?.Log("[DOUGH_CUT] "+ex.Message);return "切割失败";}
            finally{busy=false;inserting=null;}
        }
        private string OutputBatch(DoughBatch next,bool tear,int n)
        {
            if(next.IsEmpty || n<=0 || (!tear && n>next.Count))return "检查要取的数量";
            DoughBatch? part;
            if(tear) part=next.Tear(n/100f);
            else if(n==next.Count){part=next;next=new(){Capacity=capacity};}
            else part=next.Split(n);
            if(part==null)return "面团无法分开";
            return Emit(next,part);
        }
        private string Emit(DoughBatch next,DoughBatch part)
        {
            var piece=ModHelper.SpawnItem(DoughPieceKey);
            if(piece==null)return "无法生成面坯";
            bool kept=false;
            try
            {
                part.HasSheet=false;
                WriteDough(piece,part);
                if(!Put(piece))return "请先腾出出品区";
                Commit(next);
                kept=true;
                return "已取出"+piece.name;
            }
            finally
            {
                if(!kept){piece.parentInventory?.Expel(piece);piece.Destroy();}
            }
        }

        private static long Dose(long available,int milliliters)=>
            Math.Min(available,Math.Clamp(milliliters,1,500)*1000L);

        private static long Measure(string role,DrinkInput input)=>role switch
        {
            "flour" or "starch" or "glue"=>100000L,
            "yeast" or "salt" or "alkali" or "soda" or "acid"=>2000L,
            "gluten"=>10000L,
            _ when input.Id==MetalDustId=>10000L,
            _ when input.Kind=="seasoning"=>2000L,
            _=>Math.Max(1L,checked((long)(input.Amount*50000)+input.Water+input.Oil))
        };

        private static bool CanFill(GameItem item) =>
            Accept("filling",item) && (item.IsTag(PulpTag) || IsFinishedFood(item) ||
            (Role(item.identifier)=="additive" && IsFood(item) && !IsSeasoning(item)));

        internal long FillingVolume(GameItem? item)
        {
            if(item==null)return 0;
            if(!CanSelect(item))return -1;
            var input=BeverageMachine.Portion(item,IsSeasoning(item)?"seasoning":"food");
            return input==null?-1:Measure("filling",input);
        }

        internal bool CanSelect(GameItem item) =>
            item!=null && ReferenceEquals(item.parentInventory,Filling) && Filling.childItems.Contains(item) &&
            !Filling.IsRemoveLocked() && Available(item,true) && item.MaxNumRemove()>0 && CanFill(item);

        internal bool CanStoreFilling(GameItem item)=>WindowActive && Ready && MaterialsOpen &&
            !Batch.HandMode && !Batch.Covered && !ReferenceEquals(item,owner) &&
            !ReferenceEquals(item.parentInventory,Filling) && Available(item,true) &&
            !item.parentInventory.IsRemoveLocked() && item.MaxNumRemove()>0 && CanFill(item);

        internal string Form(string shape,int wanted,bool auto,GameItem? selected)
        {
            if(!WindowActive || !Ready || Batch.HandMode || Batch.Table.Held || ItemMouseDragHandler.current?.IsDraggingItem==true)
                return "先放下手里的东西";
            if(Batch.Covered)return "先揭膜";
            if(!Batch.Formed)return "先把面揉成团";
            if(wanted<1 || wanted>Batch.MaxCount)return "请检查分份数量";
            if(selected!=null && (!auto || HasFilling || !CanSelect(selected)))return "请重新选择一份馅料";
            busy=true;
            try
            {
                var next=DecodeDough(JsonConvert.SerializeObject(Batch));
                // The selected item is debited only after both deposition and forming have succeeded.
                if(selected!=null)return Mix(next,true,selected,.5f,.5f,shape,wanted);
                if(!next.Form(shape,wanted,auto))return "请检查馅料和形状";
                Commit(next);
                return $"已定型 {next.Name} ×{next.Count}";
            }
            catch(Exception e){log?.Log("[DOUGH_FORM] "+e);return "定型失败，请检查材料";}
            finally{busy=false;inserting=null;}
        }

        internal static string NeedShape(DoughBatch b)
        {
            if(b.Flour<=0)return "先加面粉和水";
            if(b.Moisture<b.Ideal*.5)return b.Water==0?"干粉 · 请添水":"面太干 · 添水再揉";
            if(b.Moisture>=b.Ideal*1.85)return "面太湿 · 补粉再揉";
            return b.Formed?"已成团 · 点定型放馅":"已加水 · 继续揉成团";
        }

        internal string Drop(GameItem item,float x,float y,string? skin=null,int count=1)
        {
            if(!WindowActive || !(x>=0 && x<=1 && y>=0 && y<=1) ||
                (Batch.HandMode && (x-.5f)*(x-.5f)+(y-.5f)*(y-.5f)>.25001f))
                return "请放在工作面内";
            if(!Ready || Batch.Table.Held || ReferenceEquals(item,owner) || !Available(item,true) ||
                item.parentInventory.IsRemoveLocked() || item.MaxNumRemove()<1)return "材料无法取出";
            busy=true;
            try
            {
                var next=DecodeDough(JsonConvert.SerializeObject(Batch));
                if(next.Covered)return "先揭膜";
                bool filling=ReferenceEquals(item.parentInventory,Filling) || IsFinishedFood(item) ||
                    ((!next.HandMode || !ReferenceEquals(item.parentInventory,Materials)) && CanFill(item));
                if(filling)
                {
                    if(!CanFill(item))return "请换一份馅料";
                    if(next.HandMode)return NeedShape(next);
                    if(next.Filling>0)return "面皮上已有馅";
                    if(skin!=null && !next.Preset(skin,count))return "请检查形状和份数";
                    const int side=DoughBatch.Side;
                    int index=Math.Min((int)(x*side),side-1)+side*Math.Min((int)(y*side),side-1);
                    if(next.Depth[index]<=.02f)return "请把馅放在面皮上";
                }
                return Mix(next,filling,item,x,y,wanted:count,previewSkin:skin);
            }
            catch(Exception e){log?.Log("[DOUGH_DROP] "+e);return "材料未加入";}
            finally{busy=false;inserting=null;}
        }

        private string Mix(DoughBatch next,bool filling,GameItem? direct=null,float x=.5f,float y=.5f,
            string? autoShape=null,int wanted=1,string? previewSkin=null)
        {
            if(filling&&(!next.Formed || direct==null || next.Filling!=0))return "请先和成无馅面团";
            var source=direct?.parentInventory ?? (filling?Filling:Materials);
            if(source.IsRemoveLocked())return "材料无法取出";
            if(!filling && direct==null && next.HandMode && !next.IsEmpty){x=next.Table.CenterX;y=next.Table.CenterY;}
            var items=direct==null?source.childItems.ToArray():new[]{direct};
            var consume=new List<GameItem>();
            var packs=new List<(GameItem item,decimal price,int left)>();
            var bottles=new List<GameItem>();
            var portions=new List<GameItem>();
            int plates=0;
            foreach(var item in items)
            {
                if(!Available(item,filling)||item.MaxNumRemove()<1||!Accept(filling?"filling":"materials",item))return "请检查材料归属、锁定与数量";
                if(item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))
                {
                    if(WaterHelper.GetCurrentCapacityUL(item)>0)bottles.Add(item);
                    continue;
                }
                if(item.identifier==DoughPieceKey)
                {
                    var piece=ReadDough(item);
                    if(piece!=null && next.ExceedsFilledLimit(piece))return $"带馅面坯每批最多 {DoughBatch.MaxPieces} 个，请先取出一部分";
                    if(piece==null || !next.Merge(piece))return "面坯无法合并，请检查余量";
                    consume.Add(item);
                    continue;
                }
                var role=filling?"filling":Role(item.identifier);
                var input=BeverageMachine.Portion(item,item.identifier==MetalDustId?"object":IsSeasoning(item)?"seasoning":"food");
                if(item.identifier==MetalDustId && input!=null)
                {
                    input.Tags["工业"]=1;
                    input.Tastes["金属味"]=1;
                }
                if(input==null)return "这份材料暂时无法使用";
                if(!next.Add(input,role,Measure(role,input),x,y))return "盆里装不下，试着少放一些";
                if(item.identifier==PlatedFoodId)plates++;
                if(IsSpicePack(item.identifier)&&SpiceLeft(item)>1)packs.Add((item,SpicePrice(item),SpiceLeft(item)));
                else consume.Add(item);
            }
            if(filling)
            {
                next.FillX=x;next.FillY=y;
                if(autoShape!=null && !next.Form(autoShape,wanted,true))return "请检查馅料和形状";
            }
            if(!filling&&direct==null&&owner.identifier==BowlId&&!owner.IsTag(WasteSample)&&WaterHelper.GetCurrentCapacityUL(owner)>0)
                bottles.Add(owner);
            if(consume.Count+packs.Count+bottles.Count==0)return filling?"把馅料放进馅料栏":"放入面粉、面坯或水瓶";
            var taken=new List<GameItem>();
            GameItem? stack=null;
            int originalCount=0;
            var liquids=new List<(GameItem item,NativeVesselSnapshot before)>();
            bool done=false;
            long poured=0;
            try
            {
                for(int k=0;k<plates;k++)
                {
                    var plate=ModHelper.SpawnItem(PlateId);
                    if(plate==null)return "无法退盘";
                    portions.Add(plate);
                    if(!Put(plate))return "出品区需要空位退盘";
                }
                foreach(var vessel in bottles)
                {
                    var snapshot=new NativeVesselSnapshot(vessel);
                    var amount=Dose(snapshot.Volume,LiquidMl);
                    if(amount>next.Capacity-next.Volume)return "液体装不下，请调小用量";
                    var drink=new DrinkBatch();
                    snapshot.RememberWaterLabel(vessel);
                    if(!DrinkTransfer(drink,vessel,true,amount))return "无法取液，请检查瓶子和水量";
                    liquids.Add((vessel,snapshot));
                    // Account for the bottle once, even when the dough needs two volume entries.
                    var portion=new DrinkInput{Name=drink.OilVolume==amount?"油":"水相",Cost=drink.Cost,Calories=drink.Calories,
                        Temperature=drink.Temperature,Tags=drink.Tags,Effects=drink.Effects,Tastes=drink.Tastes,
                        Material=drink.Material.Copy(),History=drink.History.ToArray(),Water=drink.WaterVolume,Oil=drink.OilVolume,
                        Solutes=drink.Parts.Where(p=>p.Key is not ("water" or "fat")).ToDictionary(p=>p.Key,p=>p.Value)};
                    portion.Material.BindLiquid(portion);
                    foreach(var p in drink.Parts)
                        if(p.Value>0&&NativeLiquidProfiles.All.TryGetValue(p.Key,out var profile)&&
                           profile.Category is "危险" or "工业")portion.Tags["有毒"]=1;
                    if(drink.WaterVolume>0&&!next.Add(portion,"water",drink.WaterVolume,x,y))return "无法加水";
                    if(direct!=null && drink.WaterVolume==0 && drink.OilVolume>0 &&
                        previewSkin is "round" or "rect" && !next.HandMode && next.Filling==0 &&
                        !next.Preset(previewSkin,wanted))return "检查面皮形状和份数";
                    if(direct!=null && drink.WaterVolume==0 && drink.OilVolume>0 && next.CanOilSheet)
                    {
                        if(!next.OilSheet(portion,drink.OilVolume,x,y))return "对准面皮抹油";
                    }
                    else if(drink.OilVolume>0&&!next.Add(drink.WaterVolume==0?portion:
                        new DrinkInput{Name="油",Amount=0,Temperature=drink.Temperature},"oil",drink.OilVolume,x,y)) return "无法加油";
                    poured+=amount;
                }
                foreach(var item in consume)
                {
                    if(filling && item.unitCount>1)
                    {
                        // Filling is always a single explicit selection. Only debit one unit of a stack.
                        stack=item;
                        originalCount=item.unitCount;
                        item.SetUnitCount(originalCount-1);
                        continue;
                    }
                    if(!source.Expel(item))return "材料被占用，请重试";
                    taken.Add(item);
                }
                foreach(var entry in packs)MarkSpice(entry.item,entry.price,entry.left-1);
                Commit(next);
                done=true;
            }
            finally
            {
                if(!done)
                {
                    if(stack!=null)stack.SetUnitCount(originalCount);
                    foreach(var p in portions){p.parentInventory?.Expel(p);p.Destroy();}
                    foreach(var item in taken)
                    {
                        inserting=item;
                        if(!source.UncheckedAccept(item))throw new InvalidOperationException("无法退回 "+item.identifier);
                        inserting=null;
                    }
                    foreach(var e in liquids)e.before.Restore(e.item);
                    foreach(var e in packs)MarkSpice(e.item,e.price,e.left);
                }
            }
            foreach(var item in taken)item.Destroy();
            if(autoShape!=null)return $"已定型 {next.Name} ×{next.Count}";
            if(direct!=null && poured>0 && next.CanRollSheet)
                return $"皮面油 {next.SheetOil/1000m:0.###} mL · 划过卷起";
            return filling?"已放馅":poured==0?"已加入材料":$"已加入材料，取液 {poured/1000m:0.###} mL";
        }
    }
}
#endif
