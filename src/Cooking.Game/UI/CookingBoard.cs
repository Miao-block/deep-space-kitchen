using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string CutTag = ModEntry.Id + ".cut.v1";

    // Old pans must still match their saved cut record. New preparation ignores
    // obsolete knife grades on powders, pastes and liquids.
    internal static CutLevel ReadCut(GameItem item) =>
        item.IsTag(CutTag) && NonSolid(item) ? CutLevel.Whole : StoredCut(item);

    private static CutLevel StoredCut(GameItem item) =>
        (CutLevel)Math.Clamp(item.ReadTagInt(CutTag), (int)CutLevel.Whole, (int)CutLevel.VeryFinelyMinced);

    internal static bool CanBoardIngredient(GameItem item) =>
        IsFood(item) && !IsSeasoning(item) && !NonSolid(item) &&
        item.identifier is not ("cooking_dough_piece" or BoardId or PlateId or PlatedFoodId or PackagedFoodId or "cooking_stolen_paste");

    internal static bool HasKnife()
    {
        static bool Knife(GameItem item) => item.identifier is KnifeId or "kitchen_knife" or "kitchen_cleaver";
#if COOKING_WALL
        if (WallPreview.ReceivingInKitchen)
            foreach (var grid in WallPreview.UtensilGrids())
            {
                var items = grid.childItems;
                if (items.Any(i => Knife(i) && GeneralHelper.IsItemEffectivelyOwned(i))) return true;
            }
#endif
        return OwnedItems().Any(Knife);
    }

    internal enum CutStatus { Ready, Busy, Unowned, Empty, Invalid, Pinned, Locked, JuiceOnly, AtTarget, NoKnife }

    internal static bool TryCutIngredient(GameItem board, GameSlotInventory slot) =>
        boards.TryGetValue(board, out var line) && ReferenceEquals(line.Center, slot) && line.CutOnce();

    private const string BoardTargetTag = ModEntry.Id + ".board_target.v1";
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameItem, BoardLine> boards = new();
    internal static int BoardCount(GameItem item) => boards.TryGetValue(item, out var line) ? line.Count : 0;

    internal static bool TryLoadBoardGroup(GameSlotInventory slot, List<GameItemElement> items)
    {
        var board = slot.GetParentItem();
        if (board == null || !boards.TryGetValue(board, out var line) || !line.Active || !line.IsInput(slot) ||
            !GeneralHelper.MayPlayerInsertInto(board) || slot.IsInsertLocked() ||
            items.Any(i => ReferenceEquals(i, board))) return false;
        foreach (var food in items)
        {
            int free = Pan.IngredientCapacity - line.Count;
            if (free <= 0) break;
            if (!KitchenDropTargets.CanTake(food) ||
                ReferenceEquals(food.parentInventory.GetParentItem(), board) || !BoardStock(food)) continue;
            GraphUtils.TryAcceptAll(board, food, Math.Min(free, food.unitCount));
        }
        return true;
    }

    internal static string BoardResult(GameItem board)
    {
        int remaining = BoardCount(board);
        return remaining > 0 ? $"备菜板还剩 {remaining} 份" : "已全部下锅";
    }

    internal sealed partial class BoardLine
    {
        private readonly GameItem board;
        internal readonly GameSlotInventory Center;
        internal readonly GameSlotInventory[] Waiting, Ready;
        private GameSlotInventory? destination;
        private bool busy;
        private bool changed = true;

        internal bool IsInput(GameSlotInventory slot) => Array.IndexOf(Waiting, slot) >= 0;
        internal bool Active = true;
        private bool OnCuttingBoard(GameItem food) => food.parentInventory is GameSlotInventory source &&
            (ReferenceEquals(Center, source) || IsInput(source) || Array.IndexOf(Ready, source) >= 0);

        internal BoardLine(GameItem board)
        {
            this.board = board;
            Center = Slot(".board_slot", false);
            Waiting = new GameSlotInventory[Pan.IngredientCapacity];
            Ready = new GameSlotInventory[Pan.IngredientCapacity];
            for (int i = 0; i < Waiting.Length; i++)
            {
                Waiting[i] = Slot(".board_in_" + i, false);
                Ready[i] = Slot(".board_out_" + i, true);
            }
        }

        private GameSlotInventory Slot(string suffix, bool output)
        {
            var slot = new GameSlotInventory(2, 2, false, false) { identifier = ModEntry.Id + suffix };
            bool Accepts(GameItem food)
            {
                // Native shape revalidation also checks the item already in this slot.
                if (ReferenceEquals(slot.childItem, food)) return true;
                if (slot.childItem != null) return false;
                if (ReferenceEquals(destination, slot)) return output ? BoardPortion(food) : BoardStock(food);
                if (!Active || busy || output || !BoardStock(food)) return false;
#if COOKING_WALL
                if (!PearShipment.AllowsCut(food)) return false;
#endif
                return Count < Pan.IngredientCapacity || OnCuttingBoard(food);
            }
            slot.mayInventoryAddItemFunc = (food, _) => Accepts(food);
            slot.maxSlotAddItemFunc = (food, _, _) => Accepts(food) ? 1 : 0;
            slot.maxSlotAmountItemFunc = (_, _, _) => 1;
            slot.onSlotAddItemLateFunc += (_, _, _) => changed = true;
            slot.onSlotRemoveItemLateFunc += (_, _, _) => changed = true;
            return slot;
        }

        internal int Count => (Center.childItem == null ? 0 : 1) + Occupied(Waiting) + Occupied(Ready);
        internal static int Occupied(GameSlotInventory[] slots)
        {
            int n = 0;
            foreach (var slot in slots) if (slot.childItem != null) n++;
            return n;
        }

        internal int Target => board.IsTag(BoardTargetTag) ? Math.Clamp(board.ReadTagInt(BoardTargetTag), 1, 6) : 4;
        internal void SetTarget(int value)
        {
            if (busy || value < 1 || value > 6 || !GeneralHelper.IsItemEffectivelyOwned(board)) return;
            board.ModifyTag(BoardTargetTag, t => t.Enable().SetInt(value), false);
            changed = true;
            Advance();
        }

        private static bool Available(GameItem food) =>
            food.unitCount == 1 && food.parentInventory is { } from && !from.IsRemoveLocked() &&
            !ItemPinHelper.IsPinned(food) && GeneralHelper.IsItemEffectivelyOwned(food) && food.MayRemove() && food.MaxNumRemove() >= 1;

        private bool Shift(GameItem food, GameSlotInventory? slot)
        {
            if (slot == null || slot.childItem != null || !Available(food)) return false;
            destination = slot;
            try { return MoveItem(food, slot); }
            finally { destination = null; }
        }

        // Inventory callbacks only mark dirty. Moving in the middle of a native
        // accept/expel (or save restoration) would invalidate its slot marker.
        internal void Advance()
        {
            if (busy || !changed || ItemMouseDragHandler.current?.IsDraggingItem == true ||
                !GeneralHelper.IsItemEffectivelyOwned(board)) return;
            busy = true;
            try
            {
                int target = Target;
                for (int i = 0; i < Pan.IngredientCapacity; i++)
                {
                    if (Center.childItem == null)
                    {
                        var next = Waiting.FirstOrDefault(s => s.childItem is { } queued && BoardStock(queued))?.childItem;
                        if (next == null || !Shift(next, Center)) break;
                    }
                    var active = Center.childItem;
                    if (active == null || !CanBoardIngredient(active) || (int)ReadCut(active) < target ||
                        !Shift(active, Ready.FirstOrDefault(s => s.childItem == null))) break;
                }
                changed = false;
            }
            finally { busy = false; }
        }

        // The view may reuse its short-lived knife lookup. A click always checks
        // the live inventory and the current item before changing its cut level.
        internal bool CanSeason(GameSlotInventory slot,GameItem food) =>
            Active && !busy && board.identifier==BoardId && !KitchenDropTargets.Pinned(board) &&
            GeneralHelper.IsItemEffectivelyOwned(board) && ReferenceEquals(slot.GetParentItem(),board) &&
            ReferenceEquals(slot.childItem,food) && ReferenceEquals(slot,food.parentInventory) &&
            OnCuttingBoard(food) && Available(food) && !slot.IsInsertLocked() && CanBoardIngredient(food);

        internal bool Receive(GameItem food)
        {
            if(!Active || busy || board.identifier!=BoardId || KitchenDropTargets.Pinned(board) ||
                !GeneralHelper.IsItemEffectivelyOwned(board) || Count>=Pan.IngredientCapacity ||
                !CanBoardIngredient(food))return false;
            var to=Center.childItem==null?Center:Waiting.FirstOrDefault(s=>s.childItem==null && !s.IsInsertLocked());
            return to!=null && !to.IsInsertLocked() && ReferenceEquals(to.GetParentItem(),board) &&
                MoveItem(food,to);
        }

        internal CutStatus CheckCut(bool? knife = null)
        {
            if (!Active || busy || ItemMouseDragHandler.current?.IsDraggingItem == true) return CutStatus.Busy;
            if (board.identifier != BoardId || !ReferenceEquals(Center.GetParentItem(), board) ||
                !GeneralHelper.IsItemEffectivelyOwned(board)) return CutStatus.Unowned;
            var food = Center.childItem;
            if (food == null) return CutStatus.Empty;
            if (LastSlice(food)) return CutStatus.AtTarget;
            if (!ReferenceEquals(food.parentInventory, Center) || food.unitCount != 1 ||
                !BoardStock(food)) return CutStatus.Invalid;
            if (!Available(food)) return ItemPinHelper.IsPinned(food) ? CutStatus.Pinned : CutStatus.Locked;
#if COOKING_WALL
            if (!PearShipment.AllowsCut(food)) return CutStatus.JuiceOnly;
#endif
            if (SpecialCut(food)==Patties)return CutStatus.Ready;
            if ((int)ReadCut(food) >= Target) return CutStatus.AtTarget;
            return (knife ?? HasKnife()) ? CutStatus.Ready : CutStatus.NoKnife;
        }

        internal bool CutOnce()
        {
            if (CheckCut() != CutStatus.Ready) return false;
            var food = Center.childItem!;
            if(DirectAction(SpecialCut(food)))return false;
            int next = (int)ReadCut(food) + 1;
            food.ModifyTag(CutTag, tag => tag.Enable().SetInt(next), false);
            if(food.IsTag(BladeTag))food.ModifyTag(BladeTag,t=>t.Disable(),false);
            UpdateCutArtwork(food);
            CookingAudio.PlayChop();
            return true;
        }

        internal bool Chop()
        {
            if (!CutOnce()) return false;
            changed = true;
            Advance();
            return true;
        }

        private IEnumerable<GameSlotInventory> PourOrder()
        {
            foreach (var slot in Ready) yield return slot;
            yield return Center;
            foreach (var slot in Waiting) yield return slot;
        }

        internal bool CanPour => !busy && Count > 0 && board.unitCount == 1 && !ItemPinHelper.IsPinned(board);
        internal bool Pour(GameItem wok)
        {
            if (!CanPour) return false;
            busy = true;
            bool moved = false;
            try
            {
                foreach (var slot in PourOrder())
                {
                    var food = slot.childItem;
                    if (food == null || !BoardPortion(food)) continue;
                    // Use the ordinary one-portion transaction, including recovery
                    // metadata and native ownership. Stop on the first refusal.
                    if (!Available(food) || !TryDrop(wok, food)) break;
                    moved = true;
                }
                return moved;
            }
            finally { busy = false; changed = true; }
        }
    }
}

internal static partial class CookingUi
{
    internal static PixelWindow CreateBoardWindow(GameItem board, CookingGameplay.BoardLine line)
    {
        var view = new BoardView(board, line);
#if COOKING_WALL
        return CombinedBoard(board,view);
#else
        // The original slot remains storage node zero for old saves. Only the
        // display order places the input column to its left.
        var window = MachineHelper.CreateMachineryWindow(true, new[] { 1, 0, 2 },
            MachineHelper.Panel("切配", view.Controls, "cooking_board_slot", false).SetMinWidth(164),
            MachineHelper.Panel("待切", view.Input, "cooking_board_in", false),
            MachineHelper.Panel("已切好", view.Output, "cooking_board_out", false));
        window.SetTitle("备菜板");
        Attach(window, view);
        return window;
#endif
    }

    private sealed class BoardView : WindowView
    {
        private readonly CookingGameplay.BoardLine line;
        private readonly MachineryText ingredient = Text(width: 156);
        private readonly MachineryText grade = Text(width: 156);
        private readonly MachineryText target = Text(width: 88);
        private readonly MachineryText help = Text(width: 156);
        private readonly MachineryText waiting = Text(width: 84);
        private readonly MachineryText ready = Text(width: 84);
        private readonly CutButton cut;
        private readonly MachineryButton less, more;
        private float nextKnifeCheck;
        private float coatingUntil=0;
        private string coating="";
#if COOKING_WALL
        internal void Coat(GameSlotInventory slot,GameItem food,GameItem pack)
        {
            if(!Working || !Window.IsVisible())return;
            coating=CookingGameplay.SeasonBoard(line,slot,food,pack);
            coatingUntil=UnityEngine.Time.unscaledTime+2.5f;
            Refresh();
        }
#endif
        private bool hasKnife;
        internal bool Working
        {
            get => line.Active;
            set { line.Active = value; if (!value) StopCut(); }
        }

        // The native button still owns click, sound and deselection. Never arm
        // again when the cursor merely re-enters with an old press held down.
        private sealed class CutButton : MachineryButton
        {
            private readonly BoardView board;
            private bool armed, repeated;
            internal GameItem? specialFood;
            internal string special="";
            internal static bool Shift=>UnityEngine.Input.GetKey(KeyCode.LeftShift)||UnityEngine.Input.GetKey(KeyCode.RightShift);
            private bool SameGesture()
            {
                if(specialFood==null)return true;
                return (CookingGameplay.DirectAction(special) || Shift) && ReferenceEquals(specialFood,board.line.Center.childItem) &&
                    CookingGameplay.SpecialCut(specialFood)==special;
            }
            private float next;
            private PointerEventData? pointer;

            internal CutButton(BoardView board) : base("切一刀", board.Cut, 108, 21) => this.board = board;

            internal void Stop()
            {
                specialFood=null;
                special="";
                armed = false;
                pointer = null;
            }

            private bool AtButton()
            {
                var events = EventSystem.current;
                if (events == null || !board.Working || isDisabled || isHidden ||
                    !board.Window.IsVisible() || !Application.isFocused || Time.timeScale <= 0 ||
                    ChemicalHelper.IsNightSimulationRunning || KeyBindHelper.SuppressHotkeys ||
                    StoreUIManager.IsAnyTyping() || GameOptionUIManager.Instance?.IsOpen == true ||
                    ItemPinHelper.BlocksClicks || ItemMouseDragHandler.current?.IsDraggingItem == true ||
                    ItemMultiSelectHandler.current?.IsGroupDragging == true) return false;
                var selected = events.currentSelectedGameObject;
                if (selected != null && (selected.GetComponentInParent<UnityEngine.UI.InputField>() != null ||
                    selected.GetComponentInParent<TMPro.TMP_InputField>() != null)) return false;

                pointer ??= new PointerEventData(events);
                pointer.position = KitchenInput.Position;
                PointerHits.Clear();
                events.RaycastAll(pointer,PointerHits);
                if (PointerHits.Count == 0) return false;
                var node = PointerHits[0].gameObject.GetComponent<TreeNodeRender>();
                return node != null && ReferenceEquals(node.FindParentElement(),this);
            }

            protected override void OnPress()
            {
                base.OnPress();
                if (!KitchenInput.GetMouseButtonDown(0) || !AtButton()) { Stop(); return; }
                var food=board.line.Center.childItem;
                string candidate=CookingGameplay.SpecialCut(food);
                special=Shift || CookingGameplay.DirectAction(candidate)?candidate:"";
                specialFood=special==""?null:food;
                armed = true;
                repeated = false;
                next = Time.unscaledTime + .38f;
            }

            protected override void OnSelect()
            {
                bool click = armed && !repeated && AtButton() && SameGesture();
                if(!click) { Stop(); Deselect(); return; }
                try { base.OnSelect(); }
                finally { Stop(); }
            }

            protected override void OnDefocus() { Stop(); base.OnDefocus(); }
            protected override void OnReset() { Stop(); base.OnReset(); }
            protected override void OnHide() { Stop(); base.OnHide(); }
            protected override void OnDisable() { Stop(); base.OnDisable(); }

            internal void Poll()
            {
                if (!armed) return;
                if (!AtButton() || !SameGesture()) { Stop(); return; }
                // The native release may run after this tick. Give a short tap
                // to OnSelect, and never synthesize an extra cut on release.
                if (!KitchenInput.GetMouseButton(0) || KitchenInput.GetMouseButtonUp(0))
                {
                    if (!KitchenInput.GetMouseButtonUp(0)) Stop();
                    return;
                }
                float now = Time.unscaledTime;
                if (now < next) return;
                repeated = true;
                next = now + .16f;
                board.Cut();
            }
        }

        internal void PollCut() => cut.Poll();
        internal void StopCut() => cut.Stop();

        internal BoardView(GameItem board, CookingGameplay.BoardLine line) : base(board)
        {
            this.line = line;
            less = new MachineryButton("−", () => Select(-1), 23, 18);
            more = new MachineryButton("+", () => Select(1), 23, 18);
            cut = new CutButton(this);
            var work = NativeSlot(line.Center,88,54);
            Controls = Vertical(Horizontal(less, target, more), work, ingredient, grade, cut, help);
            Input = Column(line.Waiting, waiting);
            Output = Column(line.Ready, ready);
        }

        private static MachineryStack Column(GameSlotInventory[] slots, MachineryText label)
        {
            return Vertical(SlotRows(slots,2),label);
        }

        internal MachineryStack Controls { get; }
        internal MachineryStack Input { get; }
        internal MachineryStack Output { get; }

        private void Cut()
        {
            if(cut.specialFood is { } food)
            {
                string action=cut.special;
                StopCut();
                coating=line.UseBlade(food,action);
                coatingUntil=Time.unscaledTime+1.8f;
                cut.specialFood=null;
            }
            else if (!line.Chop()) { nextKnifeCheck = 0f; StopCut(); }
            Refresh();
        }

        private void Select(int delta)
        {
            StopCut();
            line.SetTarget(line.Target + delta);
            Refresh();
        }

        internal override void Refresh()
        {
            if (!Working) { StopCut(); return; }
            line.Advance();
            var current = line.Center.childItem;
            int goal = line.Target;
            bool owned = GeneralHelper.IsItemEffectivelyOwned(Item);
            Command(less,!owned?"请先取得备菜板":goal<=1?"已是最粗一档":null,"调粗一档。达到目标的食材会移到右边。");
            Command(more,!owned?"请先取得备菜板":goal>=6?"已是最细一档":null,"调细一档。按住切一刀可以连切。");
            UpdateText(target, $"目标 {goal} · {CutNames[goal]}");
            UpdateText(waiting, $"待切 {CookingGameplay.BoardLine.Occupied(line.Waiting)} 份");
            int completed = CookingGameplay.BoardLine.Occupied(line.Ready);
            UpdateText(ready, $"完成 {completed} 份");
            UpdateText(ingredient,current==null?" ":Compact(current.name,17));
            int level = current == null ? 0 : (int)CookingGameplay.ReadCut(current);
            string style=CookingGameplay.BladeName(current);
            string option=CookingGameplay.SpecialCut(current);
            bool direct=CookingGameplay.DirectAction(option);
            string caption=direct || (option!="" && CutButton.Shift) ? option : "切一刀";
            if(cut.text!=caption)cut.SetText(caption);
            UpdateText(grade, option==CookingGameplay.Slice ? "每次切下一小盘" : direct ? "一份馅 · 分成四饼" : current == null ? $"全板 {line.Count}/6" :
                $"{(style==""?CutNames[level]:style)}　{level}/{goal} 档　第 {completed+1}/{line.Count} 份");
            float now = UnityEngine.Time.unscaledTime;
            bool refreshKnife = now >= nextKnifeCheck;
            var state = line.CheckCut(refreshKnife ? null : hasKnife);
            if (direct || state == CookingGameplay.CutStatus.Busy) nextKnifeCheck = 0f;
            else if (refreshKnife && state is CookingGameplay.CutStatus.Ready or CookingGameplay.CutStatus.NoKnife)
            {
                hasKnife = state == CookingGameplay.CutStatus.Ready;
                nextKnifeCheck = now + 0.75f;
            }
            string guidance=state switch
            {
                CookingGameplay.CutStatus.Unowned => "请先取得备菜板",
                CookingGameplay.CutStatus.Empty => completed>0?"已切好，可整板下锅":"放入食材",
                CookingGameplay.CutStatus.Invalid => "请取出无法切配的食材",
                CookingGameplay.CutStatus.Pinned => "请先取消食材固定",
                CookingGameplay.CutStatus.Locked => "食材暂时无法移动",
                CookingGameplay.CutStatus.Busy => "请先放下手中物品",
                CookingGameplay.CutStatus.JuiceOnly => "已不能鲜切，取出压汁",
                CookingGameplay.CutStatus.AtTarget when current!=null && CookingGameplay.LastSlice(current) => "最后 1/4 · 可取出",
                CookingGameplay.CutStatus.AtTarget => "请取出已达标的食材",
                CookingGameplay.CutStatus.NoKnife => "需要一把厨刀或菜刀",
                _ when option==CookingGameplay.Slice => "每次用一只空盘",
                _ when direct => "点一次压饼 · 留三空位",
                _ when option!="" => "按 Shift 点击"+option,
                _ => "长按连切，移开或松手停"
            };
            bool disabled=state!=CookingGameplay.CutStatus.Ready;
            UpdateText(help,now<coatingUntil?Compact(coating,17):disabled || option!=""?Compact(guidance,17):" ");
            if(disabled)StopCut();
            Command(cut,disabled?guidance:null,
                (disabled?"":guidance+"。")+"拖动整块备菜板可以直接下锅。");
        }
    }
}
