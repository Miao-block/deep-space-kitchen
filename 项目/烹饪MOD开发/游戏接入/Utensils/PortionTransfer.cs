#if COOKING_WALL
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static bool CoatingTool(GameItem item) =>
        IsBatter(item) || IsSpicePack(item.identifier) || spiceJars.TryGetValue(item,out _);

    // This single-piece pan is a detached record, never a real stove or a new
    // serving. A second dose starts with the full record left by the first.
    internal static string SeasonBoard(BoardLine line,GameSlotInventory slot,GameItem food,GameItem tool)
    {
        if(IsBatter(tool))return DipBoardPiece(line,slot,food,tool);
        if(!KitchenDropTargets.CanTake(tool) || !line.CanSeason(slot,food))return "请检查食材和固定状态";
        var dose=tool;
        if(spiceJars.TryGetValue(tool,out var jar))
        {
            if(!JarDose(jar,out var pack) || pack==null)return "调料罐空了";
            dose=pack;
        }
        var state=new Pan(PanKind.Wok);
        if(TryLoadFood(state,food) is not { } piece || !state.EnableBoardTransfer(piece.Slot) ||
            !state.CanSeasonIngredient(piece.Slot) ||
            piece.Name!=IngredientDisplay.Canonical(food.name))
            return "这份食材请在锅里调味";
        if(!CanSeasonIngredient(state,piece.Slot,dose))return "调料不足或已固定";
        string name=Seasonings[dose.identifier].Name;
        var old=food.ReadTagString(RecoveredTag);
        bool ok=TrySeasonIngredient(state,piece.Slot,dose,next=>
        {
            if(!line.CanSeason(slot,food) || old!=food.ReadTagString(RecoveredTag) ||
                ReadCut(food)!=piece.Cut)return false;
            string record=JsonConvert.SerializeObject(next.CaptureState());
            food.ModifyTag(RecoveredTag,t=>t.Enable().SetString(record),false);
            return true;
        });
        return ok?"只给"+food.name+"加了"+name:"未放入，调料已保留";
    }

    internal static GameItem? BowlPiece(GameItem bowl)
    {
        if(bowl.identifier!=BowlId || !doughStations.TryGetValue(bowl,out var station))return null;
        var items=station.Output.childItems;
        if(items.Count!=1 || !items[0].IsTag(RecoveredTag) || !ReferenceEquals(items[0].parentInventory,station.Output))
            return null;
        return items[0];
    }

    static partial void SubstituteBowlSource(ref GameItem carried)
    {
        if(carried==null || BowlPiece(carried) is not { } food || food.unitCount!=1 ||
            !KitchenDropTargets.CanTake(carried) || !KitchenDropTargets.CanTake(food) ||
            WaterHelper.GetCurrentCapacityUL(carried)!=0 || carried.IsTag(WasteSample) ||
            !string.IsNullOrEmpty(carried.ReadTagString(DoughMachineRecord)))return;
        carried=food;
    }

    private static bool SkewerFromPot(GameItem wok,WokBinding binding,Pan staged,IngredientSlot slot,
        GameItem piece,GameItem stick,out string message)
    {
        message="食材仍在原锅。";
        var earlier=ToolData<GrillPlace>(stick,SpitTag);
        if(earlier==null && stick.IsTag(SpitTag))return false;
        var spit=ToolData<GrillPlace>(stick,SpitTag)??new GrillPlace{Skewer=true};
        if(!spit.Skewer || !spit.CanLoad)
        {message="签已满或已经上火。";return false;}
        var to=spit.Read();
        if(!staged.TryTransferIngredient(slot,to) || to.LiquidMicroliters!=0 ||
            !spit.Insert(to,FoodOriginDay(piece)))
        {message="这份食材不能单独穿签。";return false;}
        var before=binding.Pan;
        var expected=binding.ExpectedParts;
        string panRecord=wok.ReadTagString(PanStateTag),identity=wok.ReadTagString(PanPartsTag);
        bool ok=WithRetiredSpices(binding,staged,()=>
        {
            var storage=binding.Storage;
            bool locked=storage.overrideLockRemove,done=false;
            storage.overrideLockRemove=false;
            try
            {
                if(!storage.Expel(piece) || piece.parentInventory!=null)return false;
                WriteTool(stick,SpitTag,spit);
                binding.Pan=staged;
                binding.ExpectedParts=CaptureNativeParts(binding);
                Save(wok,staged);
                if(binding.Unreadable)return false;
                done=true;
            }
            finally
            {
                storage.overrideLockRemove=locked;
                if(!done && piece.parentInventory==null)
                {
                    binding.Pan=before;
                    binding.ExpectedParts=expected;
                    binding.Unreadable=false;
                    RestoreNativeParts(binding,new List<GameItem>{piece});
                    WriteTool(stick,SpitTag,earlier);
                    wok.ModifyTag(PanStateTag,t=>t.Enable().SetString(panRecord),false);
                    wok.ModifyTag(PanPartsTag,t=>
                    {
                        if(string.IsNullOrEmpty(identity))t.Disable();
                        else t.Enable().SetString(identity);
                    },false);
                }
            }
            piece.Destroy();
            return true;
        });
        if(ok)message="已穿"+spit.Surfaces.Count+"/4，汤汁留在锅里。";
        return ok;
    }

    static partial void AppendPortionGuidance(TooltipLines text,GameItem item)
    {
        if(item.identifier==SpatulaId)text.AddLine("拖到锅内一行只翻这一份，送到上层。按住 Shift 可送到底层。");
        if(item.identifier==LadleId)text.AddLine("对准切碎的管葱，滚轮调取油量，按油量带走碎葱。");
        if(IsBatter(item))text.AddLine("拖到备菜板上一块定型奶冻，单独挂糊。");
        if(BladeName(item) is { Length:>0 } shape)text.AddLine("形态　"+shape);
        if(item.IsTag(RecoveredTag) && !item.IsTag(PartTag))
        {
            var state=new Pan(PanKind.Wok);
            if(ReturnIngredient(state,item)==0)
            {
                text.AddLine("这份食材的捞取记录不完整，不能回锅。");
                return;
            }
            var piece=state.Ingredients[0];
            var applied=piece.Contents.Material.AppliedTaste;
            if(applied is {Count:>0})
                text.AddLine("表面调味　"+string.Join("、",applied.Where(k=>k.Value>0).Select(k=>k.Key+" "+k.Value.ToString("0.##"))));
            text.AddLine("可回锅　"+Sensors.QualitativeDoneness(piece.Thermal.Maturity));
            if(piece.ProcessingHistory.Contains("过水"))
                text.AddLine($"过水沥干　{piece.Thermal.TemperatureCelsius:0.#}°C");
        }
        if(item.identifier==LadleId)text.AddLine("拖到锅上舀汤。滚轮调量，按住 Alt 滚轮换碗。");
        if(item.identifier==SkewerId)text.AddLine("拖到锅内一行，只穿这一份，游离汤留在锅中。");
        if(item.identifier==BowlId)
        {
            if(BowlPiece(item) is { } food && NoodlePiece(food))
            {
                if(RinseFood(food) is not { } portion)text.AddLine("面煮熟后，可用冷水过水。");
                else
                {
                    var noodle=portion.Ingredients[0];
                    string state=noodle.ProcessingHistory.Contains("过水")?"已过水":"熟面";
                    text.AddLine($"{state}　{noodle.Thermal.TemperatureCelsius:0.#}°C · 拖水瓶到碗中过水，滚轮调量。");
                }
            }
            else text.AddLine("空碗可接锅里一份食材，或挂韧棉滤汤。盛汤后拖到锅上，滚轮调量。");
        }
        if(item.identifier==BoardId)text.AddLine("把调料拖到一份食材上。备菜板也可拖到锅内一行接回食材。");
    }
}
#endif
