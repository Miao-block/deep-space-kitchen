#if COOKING_WALL && COOKING_PLAYTEST
using ProbablyStolenCooking.Core;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    internal static void CheckKitchenComponents()
    {
        if (!InKitchen || failed || !ready || movingParts.Count!=0 || root==null ||
            !root.gameObject.activeInHierarchy || !AtShop() || Dragging || ChemicalHelper.IsNightSimulationRunning)
            return;
        CookingGameplay.RunKitchenProbe();
    }
}

internal static partial class CookingGameplay
{
    // Only these two object references get a temporary power source and tool inventory.
    // No exchange of room inventories, input simulation, saved IDs or cross-frame state.
    private static KitchenProbe? activeProbe;
    internal static bool IsProbeStove(GameItem item) =>
        activeProbe is { } p && ReferenceEquals(item,p.Stove) && ReferenceEquals(item.parentInventory,p.Grid);
    private static GameGridInventory? ProbeGridFor(GameItem wok) =>
        activeProbe is { } p && ReferenceEquals(wok,p.Pot) ? p.Grid : null;

    internal static void RunKitchenProbe()
    {
        if (activeProbe!=null || HeldItem()!=null) return;
        var probe=activeProbe=new KitchenProbe();
        bool passed=false;
        try
        {
            probe.Write("BEGIN native components only, no pointer events");
            probe.Run();
            passed=true;
        }
        catch (Exception e) { probe.Write($"FAIL step={probe.Step} {e}"); }
        finally
        {
            activeProbe=null;
            bool cleaned=probe.Cleanup();
            probe.Write($"END result={(passed && cleaned ? "PASS" : "FAIL")} cleanup={cleaned} mouse=NOT_TESTED");
        }
    }

    private sealed class KitchenProbe
    {
        internal GameItem? Stove, Pot;
        internal GameGridInventory Grid=null!;
        private PixelWindow? window;
        private readonly List<GameItem> created=new();
        internal string Step="setup";
        internal void Write(string text) => log?.Log("[COOKING_KITCHEN_SMOKE] "+text);

        private GameItem Spawn(string id)
        {
            // DirectoryMaster.Item and ModHelper.SpawnItem allocate a PlayerStore ID.
            // Use the registered factory directly, before that bookkeeping.
            int localId=-1001-created.Count;
            var item=id==BowlId ? MakeBowl(localId) : DirectoryMaster.Create<GameItem>(id);
            if (item==null || item.parentInventory!=null || item.uniqueId!=(id==BowlId ? localId : 0))
                throw new InvalidOperationException($"Expected detached {id}, ID={item?.uniqueId}, parent={item?.parentInventory?.identifier}");
            item.uniqueId=localId;
            created.Add(item);
            ModHelper.SetItemOwnerShip(item,true);
            if (item.identifier!=id || item.unitCount!=1 || !MoveItem(item,Grid))
                throw new InvalidOperationException("Cannot place "+id);
            return item;
        }

        private void Check(bool condition)
        {
            if (!condition) throw new InvalidOperationException(Step);
            Write("PASS step="+Step);
        }

        internal void Run()
        {
            Grid=new GameGridInventory(24,12) { identifier=ModEntry.Id+".probe" };
            window=new PixelWindow(false);
            window.Attach(Grid);
            window.Hide();
            var stove=Stove=Spawn(StoveId);
            var pot=Pot=Spawn(WokId);
            var spatula=Spawn(SpatulaId);
            var lid=Spawn(LidId);
            var ladle=Spawn(LadleId);
            var a=Spawn(BowlId);
            var b=Spawn(BowlId);
            var food=Spawn("cooking_meat_brick");
            Pan Current() => TryGetPan(pot,out var pan) ? pan : throw new InvalidOperationException("Unreadable pot");
            int Layer() => Current().Positions.ToList().FindIndex(x=>x!=null);
            Check(created.All(i=>ReferenceEquals(i.parentInventory,Grid) && GeneralHelper.IsItemEffectivelyOwned(i)));

            Step="mount";
            Check(BindBurner(stove) && Mount(stove,pot) && ReferenceEquals(FindMountedWok(stove),pot) &&
                ReferenceEquals(FindInstalledStove(pot),stove) && Current().IsOnStove);
            Step="ingredient";
            Check(TryDrop(pot,food) && Current().Ingredients.Count==1 && Layer()>=0);
            int layer=Layer();
            Step="spatula-forward";
            Check(TryDrop(pot,spatula) && Layer()!=layer);
            Step="spatula-reverse";
            Check(TryDrop(pot,spatula,true) && Layer()==layer);
            Step="water-in-600mL";
            WaterHelper.AddLiquid(a,Liquid.LIQUID_WATER,400000);
            WaterHelper.AddLiquid(b,Liquid.LIQUID_WATER,200000);
            Check(TryDrop(pot,a) && TryDrop(pot,b) && Current().LiquidMicroliters==600000 && EmptyBowl(a) && EmptyBowl(b));
            Step="preview-does-not-cover-or-stir";
            Check(CanDrop(pot,lid) && CanDrop(pot,spatula) && CanDrop(pot,ladle) &&
                !Current().IsCovered && Layer()==layer && Current().LiquidMicroliters==600000 && EmptyBowl(a) && EmptyBowl(b));
            Step="cover";
            Check(TryDrop(pot,lid) && Current().IsCovered && woks.TryGetValue(pot,out var binding) &&
                ReferenceEquals(lid.parentInventory,binding.Storage));
            Step="covered-blocks-tools";
            Check(!TryDrop(pot,spatula) && !TryDrop(pot,ladle) && !TryPourOut(pot,a,LiquidTool.Pour));
            Step="uncover";
            Check(TryTakeLid(pot) && !Current().IsCovered && ReferenceEquals(lid.parentInventory,Grid));
            Step="mounted-blocks-pour";
            Check(!pot.canThisTargetItemFunc(pot,a) && !TryPourOut(pot,a,LiquidTool.Pour) && EmptyBowl(a));
            Step="ladle-recheck-on-release";
            Check(CanDrop(pot,ladle));
            var removed=FindBowl(pot)!;
            var receiver=ReferenceEquals(removed,a) ? b : a;
            Check(Grid.Expel(removed));
            Step="ladle-400mL";
            Check(DropWithFeedback(pot,ladle,out _) && Current().LiquidMicroliters==200000 &&
                WaterHelper.GetCurrentCapacityUL(receiver)==400000 && WaterHelper.GetCurrentCapacityUL(removed)==0);
            Step="reject-no-empty-bowl";
            Check(!DropWithFeedback(pot,ladle,out var failure) && failure.Contains("空搪瓷碗") &&
                Current().LiquidMicroliters==200000 && WaterHelper.GetCurrentCapacityUL(receiver)==400000);
            var empty=removed;
            Check(MoveItem(empty,Grid));
            Step="unmount-and-stop";
            Check(EmptyBowl(empty) && SetHeat(pot,HeatLevel.Low) && MoveItem(pot,Grid) &&
                FindMountedWok(stove)==null && !Current().IsOnStove && Current().Heat==HeatLevel.Off &&
                stove.ReadTagInt(HeatTag)==0 && ReferenceEquals(pot.parentInventory,Grid));
            Step="pour-200mL";
            Check(pot.canThisTargetItemFunc(pot,empty));
            Step="native-pour-callback";
            pot.onThisTargetItemFunc(pot,empty);
            Check(Current().LiquidMicroliters==0 && WaterHelper.GetCurrentCapacityUL(empty)==200000);
            Step="native-window-show";
            CookingUi.Open(pot);
            Check(pot.contentWindow?.IsVisible()==true);
            Step="native-window-hide";
            pot.contentWindow!.Hide();
            Check(!pot.contentWindow.IsVisible());
        }

        internal bool Cleanup()
        {
            bool ok=true;
            // Child items first, then the pot, then the stove. Never enumerate a player's inventory.
            for (int i=created.Count-1;i>=0;i--)
            {
                try { created[i].Destroy(); }
                catch (Exception e) { ok=false; Write($"FAIL cleanup index={i} {e.Message}"); }
            }
            try
            {
                if (Grid!=null && Grid.childItems.Count!=0) { ok=false; Write("FAIL cleanup grid not empty"); }
                window?.Destroy();
            }
            catch (Exception e) { ok=false; Write("FAIL cleanup window "+e.Message); }
            return ok;
        }
    }
}
#endif
