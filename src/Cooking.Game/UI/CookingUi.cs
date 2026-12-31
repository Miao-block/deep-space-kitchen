using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using ProbablyStolenCooking.Core;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    // Save writes a fresh string for a committed action, including the second
    // dose from an existing packet, replacing a lid and taking a serving.
    // GameItem.ReadTagString returns that exact object. Heating and evaporation
    // only advance the live Pan. Don't reserialize it or key a click to a tick.
    internal static object PanActionStamp(GameItem pot)=>pot.ReadTagString(PanStateTag);
}

internal static partial class CookingUi
{
    private const int ColumnHeight = 16;
    private const int LayerCount = Pan.IngredientCapacity;
    private static readonly string[] HeatNames = { "关火", "小火", "中火", "大火" };
    private static readonly string[] CutNames = { "原样", "四分程度", "粗切", "简单细切", "仔细细切", "切末", "极细末" };
    private static readonly List<WindowView> OpenWindows = new();

    internal static void Initialize(ModManifest manifest) => InstallDropHook(manifest.ID);

    internal static void Shutdown()
    {
        RemoveDropHook();
#if COOKING_WALL
        CookingGameplay.EndPour();
        KitchenCellDrag.ReleasePreview();
        DoughPad.ReleaseHands();
#endif
        WokView.CancelTransfer();
        foreach (var view in OpenWindows.ToArray())
        {
            ReleaseView(view);
            view.Window.Hide();
        }
    }

    internal static PixelWindow CreateWokWindow(GameItem wok, GameGridInventory storedItems)
    {
        var view = new WokView(wok,storedItems);
        var stock = MachineHelper.Panel(string.Empty, storedItems, "cooking_storage", false).SetHidden(true);
        var window = MachineHelper.CreateMachineryWindow(true,
            MachineHelper.Panel("食材",Stack(true,2,view.Body,view.Serving),"cooking_ingredients",false),
            MachineHelper.Panel("调料杂物",view.Spices,"cooking_spices",false).SetHidden(wok.identifier==CookingGameplay.SteamerId),
            MachineHelper.Panel("油水",view.Liquids,"cooking_liquids",false).SetHidden(wok.identifier==CookingGameplay.SteamerId),
            stock);
        window.SetTitle(wok.name);
        Attach(window, view);
        return window;
    }

    internal static PixelWindow CreateStoveWindow(GameItem stove, GameSlotInventory stoveSlot)
    {
        var view = new StoveView(stove);
        var window = MachineHelper.CreateMachineryWindow(true,
            MachineHelper.Panel("锅位", stoveSlot, "cooking_mount", true).SetMinWidth(72),
            MachineHelper.Panel("火力", view.Controls, "cooking_heat", false).SetMinWidth(170));
        window.SetTitle("烹饪灶");
        Attach(window, view);
        return window;
    }

    internal static void Open(GameItem wok)
    {
        if (wok.contentWindow is { } window)
        {
            window.Show();
            window.ToFront(true);
        }
    }

    private static void Attach(PixelWindow window, WindowView view)
    {
        view.Window = window;
        var react = window.rectTransform.gameObject.AddComponent<CookingWindowRefresh>();
        if (view is WokView pot)
        {
            react.GuardPointer = pot.GuardLiquidHover;
            react.Changed=()=>window.IsVisible() && pot.Changed();
        }
        if (view is BoardView board) react.GuardPointer = board.PollCut;
        react.Refresh = () =>
        {
            if (window.IsVisible())
                view.Refresh();
        };
        // Show calls SetActive(true) before its open callback. Hide only
        // deactivates the object. A disabled parent, however, leaves this
        // window's activeSelf intact and won't fire either native callback.
        bool resume=false;
        void ShowView()
        {
            resume=!window.rectTransform.gameObject.activeInHierarchy;
            if(resume)return;
            if(!OpenWindows.Contains(view))
            {
#if COOKING_WALL
                if(view is WokView || view is PackagerView)WallPreview.PanOpened(window);
#endif
                OpenWindows.Add(view);
                if(view is WokView wok)wok.OpenLiquidHints();
            }
            view.Refresh();
        }
        void CloseView()
        {
            resume=false;
            ReleaseView(view);
        }
        react.Suspended=()=>
        {
            resume=OpenWindows.Contains(view) && window.IsVisible();
            ReleaseView(view);
        };
        react.Resumed=()=>{if(resume && window.IsVisible())ShowView();};
        react.Disposed=CloseView;
        window.openCallback+=ShowView;
        window.closeCallback+=CloseView;
    }

    private static void ReleaseView(WindowView view)
    {
        if(!OpenWindows.Remove(view))return;
#if COOKING_WALL
        if(view is WokView || view is PackagerView)WallPreview.PanClosed(view.Window);
#endif
        if(view is BoardView boardView)boardView.StopCut();
        if(view is WokView wok)
        {
            wok.ReleaseDisplay();
            WokView.CancelTransfer(wok);
        }
    }

    private static MachineryText Text(string initial = " ", int width = 84, int fontSize = 9,
        HorizontalAlignmentOptions alignment = HorizontalAlignmentOptions.Left)
    {
        var item = new MachineryText(initial, fontSize, alignment, false);
        item.SetMinHeight(ColumnHeight);
        item.ResizePixels(width, ColumnHeight);
        return item;
    }

    private static MachineryStack Vertical(params PixelElement[] parts)
    {
        var stack = new MachineryStack(true, 2);
        foreach (var part in parts)
            stack.Add(part);
        return stack;
    }

    private static MachineryStack Horizontal(params PixelElement[] parts) => MachineryStack.Horizontal(parts);

    private static string Amount(long microliters)
    {
        if (microliters == 0)
            return "0 mL";
        if (microliters < 1000)
            return Invariant(microliters) + " μL";
        return (microliters / 1000d).ToString("0.###", CultureInfo.InvariantCulture) + " mL";
    }

    private static string Invariant(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Capacity(int milliliters) =>
        milliliters < 1000 ? Invariant(milliliters) + " mL" :
            (milliliters / 1000d).ToString("0.###", CultureInfo.InvariantCulture) + " L";

    private static string Temperature(double value) =>
        value.ToString("0", CultureInfo.InvariantCulture) + " °C";

    private static void UpdateText(MachineryText control, string text)
    {
        if (control.GetText() != text)
            control.SetText(text);
    }

    internal static void ForgetKitchenWindow(GameItem item)
    {
        WokView.ForgetSelection(item);
        for(int i=OpenWindows.Count-1;i>=0;i--)
            if(ReferenceEquals(OpenWindows[i].Item,item))ReleaseView(OpenWindows[i]);
    }

    private abstract class WindowView
    {
        protected WindowView(GameItem item) => Item = item;
        internal GameItem Item { get; }
        internal PixelWindow Window { get; set; } = null!;
        internal abstract void Refresh();
    }

    private sealed class StoveView : WindowView
    {
        private readonly MachineryText status = Text("将锅放入锅位", 117);
        private readonly MachineryRadioList heat;
        private readonly MachineryButton open;

        internal StoveView(GameItem stove) : base(stove)
        {
            heat = new MachineryRadioList(HeatNames, 0, selected =>
            {
                if (CookingGameplay.FindMountedWok(Item) is { } wok)
                    CookingGameplay.SetHeat(wok, (HeatLevel)selected);
                Refresh();
            });
            open = new MachineryButton("查看锅具", () =>
            {
                if (CookingGameplay.FindMountedWok(Item) is { } wok)
                    Open(wok);
            }, 86, 18);
            Controls = Vertical(status, heat, open);
        }

        internal MachineryStack Controls { get; }

        internal override void Refresh()
        {
            var wok = CookingGameplay.FindMountedWok(Item);
            if (wok is not null && CookingGameplay.FindInstalledStove(wok) != null &&
                CookingGameplay.TryGetPan(wok, out var pan))
            {
                bool serving = CookingGameplay.HasPendingServings(wok);
                UpdateText(status, serving ? "本锅已有成品待取" : !Readable(wok) ? "未监测" : "锅温 " + Temperature(pan.BodyTemperatureCelsius));
                if (heat.selected != (int)pan.Heat)
                    heat.Select((int)pan.Heat, false);
                Command(open,null,"打开"+wok.name+"。");
                string caption = "查看" + Compact(wok.name,10);
                if (open.text != caption)
                    open.SetText(caption);
                for (int index = 0; index < HeatNames.Length; index++)
                    heat.Get(index).SetDisabled(serving && index != (int)HeatLevel.Off);
                return;
            }

#if COOKING_WALL
            UpdateText(status, wok == null ? "拖至厨房二号空灶位" : "先取下锅，再装灶芯");
#else
            UpdateText(status, wok == null ? "将锅放入锅位" : "灶台须放在柜台");
#endif
            if (heat.selected != 0)
                heat.Select(0, false);
            Command(open,status.GetText(),"先装好灶台和锅具，再查看锅内食材。");
            if (open.text != "查看锅具")
                open.SetText("查看锅具");
            for (int index = 0; index < HeatNames.Length; index++)
                heat.Get(index).SetDisabled(true);
        }
    }

    private sealed class PortionSelector
    {
        private readonly MachineryButton[] choices;
        internal MachineryStack Row { get; }

        internal PortionSelector(Func<GameItem?> current, Action refresh)
        {
            choices = Enumerable.Range(0, 5).Select(n => new MachineryButton(
                n == 0 ? "按食材量" : $"{n} 份", () =>
                {
                    if (current() is { } wok)
                        CookingGameplay.SetPortionCount(wok, n);
                    refresh();
                }, n == 0 ? 61 : 38, 18)).ToArray();
            Row = Horizontal(choices);
            foreach (var button in choices)
                button.SetDescription("首次取餐前可改份数，装盘与封装共用同一锅。");
        }

        internal void Disable(bool disabled)
        {
            foreach (var button in choices)
                button.SetDisabled(disabled);
        }
    }

    // A non-inventory image of a stored item. The native hidden grid remains the
    // only owner, so opening the instrument never clones or reparents food.
    private sealed class SlotImage
    {
        internal readonly MachineryText Cell;
        private readonly Image graphic;
        internal Image Picture=>graphic;
#if COOKING_ROOM_LAB && COOKING_PLAYTEST
        private static readonly HashSet<string> checkedIcons = new();
#endif
        internal SlotImage(int size)
        {
            Cell = Small(" ",size,size);
            // Stack positions a text handler but only sizes the inner TMP node.
            // Fit a native render node explicitly, independent of handler bounds.
            var node=TreeNodeRender.Instantiate().SetParent(Cell.handler);
            MachineryStyle.Place(node,0,0,size,size);
            graphic=node.image;
            graphic.type=Image.Type.Simple;
            graphic.color=Color.white;
            graphic.preserveAspect=true;
            graphic.raycastTarget=false;
            graphic.enabled=false;
        }
        internal void Show(GameItem? native)
        {
            var element=native as GameItemElement;
            Sprite? sprite=element?.background?.image?.sprite;
            if (sprite==null && native!=null && !string.IsNullOrEmpty(native.spritePath))
            {
                if (element!=null) sprite=element.ResolveSpriteByName(native.spritePath);
                else if (!native.useSpriteFromMod)
                    sprite=RenderHandler.LoadFromAtlas(native.spriteAtlasPath,native.spritePath);
                else
                    ModLoader.Mods.Find(m=>m.Manifest.ID==native.spriteAtlasPath)?.Sprites.TryGetValue(native.spritePath,out sprite);
            }
            if (graphic.sprite!=sprite) graphic.sprite=sprite;
            graphic.enabled=sprite!=null;
#if COOKING_ROOM_LAB && COOKING_PLAYTEST
            if (native!=null && checkedIcons.Add(native.identifier))
                Debug.Log($"[Cooking] 锅窗图标 {native.identifier} {native.GetType().Name} {native.spritePath} / {sprite?.name} 图 {graphic.rectTransform.rect.size} 文字 {Cell.rectTransform.rect.size} active={graphic.gameObject.activeInHierarchy}");
#endif
        }
        internal void ShowModSprite(string key)
        {
            Sprite? sprite = null;
            ModLoader.Mods.Find(m => m.Manifest.ID == ModEntry.Id)?.Sprites.TryGetValue(key, out sprite);
            if (graphic.sprite != sprite) graphic.sprite = sprite;
            graphic.enabled = sprite != null;
        }
    }

    private static MachineryStack Stack(bool vertical,int spacing,params PixelElement[] elements)
    {
        var stack=new MachineryStack(vertical,spacing);
        foreach(var element in elements) stack.Add(element);
        return stack;
    }

    private static MachineryText Small(string text,int width,int height=14,int font=9)
    {
        var field=new MachineryText(text,font,HorizontalAlignmentOptions.Left,false);
        field.SetMinHeight(height);
        field.SetFillWidth(true);
        field.ResizePixels(width,height);
        field.SetColor(MachineryStyle.BODY_TEXT);
        return field;
    }

    private static bool Readable(GameItem wok)
    {
#if COOKING_WALL
        return WallPreview.CanReadPot(wok);
#else
        return CookingGameplay.FindInstalledStove(wok)!=null;
#endif
    }

    internal static string Compact(string? name,int max)
    {
        if (string.IsNullOrEmpty(name) || max<1) return "";
        if (name.Length<=max) return name;
        if (max==1) return "…";
        int count=max-1;
        if (char.IsHighSurrogate(name[count-1])) count--;
        return name.Substring(0,count)+"…";
    }

    // Only the two existing labels per liquid participate in native TMP hover.
    // No overlay, separate click target or changes to the intake below them.
    private sealed class LiquidTip
    {
        private readonly string key = "ps_cooking_liquid_" + Guid.NewGuid().ToString("N");
        private readonly Func<string> describe;
        private readonly TMPIconHover[] hovers;
        private readonly string icon;
        private bool active;
        private bool enabled = true;

        internal LiquidTip(MachineryText amount, MachineryText heat, Func<string> describe)
        {
            this.describe = describe;
            heat.SetText("");
            heat.WithInfoLink(key, describe);
            icon = heat.GetText();
            amount.SetText("");
            amount.WithInfoLink(key, describe);
            hovers = new[] { amount.rectTransform.GetComponentInChildren<TMPIconHover>(true),
                heat.rectTransform.GetComponentInChildren<TMPIconHover>(true) };
        }

        internal string Amount(string value) => "<link=\"" + key + "\">" + value + "</link>";
        internal string Heat(string value) => value + " " + icon;

        internal void Open()
        {
            TMPIconHover.CustomLinks[key] = describe;
            active = true;
        }

        internal void Close()
        {
            active = false;
            TMPIconHover.CustomLinks.Remove(key);
            EnableHover(false);
        }

        internal void EnableHover(bool allow)
        {
            allow &= active;
            if (enabled == allow) return;
            enabled = allow;
            foreach (var hover in hovers)
            {
                if (hover == null) continue;
                hover.enabled = allow; // Native OnDisable clears this link's tooltip.
                hover.GetComponent<TMP_Text>().raycastTarget = allow;
            }
        }
    }

    private sealed partial class WokView : WindowView
    {
        private static (WokView Source,IngredientSlot Slot,GameItem Ingredient)? transferSelection;
        private readonly LayerRow[] rows=new LayerRow[LayerCount];
        private readonly SlotImage[] spices=new SlotImage[Pan.SeasoningCapacity];
        private readonly HeatGauge[] reactions=new HeatGauge[Pan.SeasoningCapacity];
        private readonly MachineryText[] names=new MachineryText[Pan.SeasoningCapacity];
        private readonly MachineryButton[] recover=new MachineryButton[Pan.SeasoningCapacity];
        private readonly (int Slot,GameItem? Native)[] recoverable=new (int,GameItem?)[Pan.SeasoningCapacity];
        private readonly GameGridInventory storage;
        private readonly MachineryText temperature=Small("未监测",60);
        private readonly MachineryText water=Small("水 0 mL",60);
        private readonly MachineryText oil=Small("油 0 mL",60);
        private readonly MachineryText waterHeat=Small(" ",60,12,8);
        private readonly MachineryText oilHeat=Small(" ",60,12,8);
        private readonly MachineryText capacity=Small(" ",60,12,8);
        private readonly MachineryProgressBar waterBar=new MachineryProgressBar(0f,60).SetWidth(60).SetFillWidth(false);
        private readonly MachineryProgressBar oilBar=new MachineryProgressBar(0f,60).SetWidth(60).SetFillWidth(false);
        private readonly MachineryText servings=Small("食材 0/6",54,14);
        private readonly MachineryText status=Small("拖入食材",75,14);
        private readonly MachineryButton[] choices=new MachineryButton[5];
        private readonly MachineryButton receive;
        private readonly MachineryButton dumpBtn;
        private float reportUntil;
        private bool confirmingDump;
        private object? reportStamp,reportOrigin;
        private string lastTitle="";
        internal MachineryIntake Body { get; }
        internal MachineryIntake Spices { get; }
        internal MachineryIntake Liquids { get; }
        internal MachineryStack Serving { get; }

        private LiquidTip? waterTip, oilTip;
        internal void OpenLiquidHints()
        {
            first=true;
            waterTip ??= new LiquidTip(water, waterHeat, () => Hint(false));
            oilTip ??= new LiquidTip(oil, oilHeat, () => Hint(true));
            waterTip.Open();
            oilTip.Open();
            GuardLiquidHover();
        }

        internal void CloseLiquidHints()
        {
            waterTip?.Close();
            oilTip?.Close();
        }

        internal void GuardLiquidHover()
        {
            bool allow = !KitchenInput.GetMouseButton(0) && !KitchenInput.GetMouseButtonUp(0) &&
                !KitchenInput.GetMouseButton(1) && ItemMouseDragHandler.current?.IsDraggingItem != true;
            waterTip?.EnableHover(allow);
            oilTip?.EnableHover(allow);
        }

        private string Hint(bool isOil)
        {
            if (!Window.IsVisible() || !GeneralHelper.IsItemEffectivelyOwned(Item) ||
                !CookingGameplay.TryGetPan(Item, out var pan)) return "看不清锅里的东西。";
            if (CookingGameplay.HasPendingServings(Item)) return "已经分好，等着装盘。";
            return CookingGameplay.DescribePanLiquid(pan, isOil);
        }

        internal WokView(GameItem wok,GameGridInventory stored) : base(wok)
        {
            storage=stored;
            // The displayed order follows real layers. Letters travel with the food.
            var food=Stack(true,1);
            for(int i=rows.Length-1;i>=0;i--)
            {
                rows[i]=new LayerRow(this,i);
                food.Add(rows[i].Line);
            }
            Body=new MachineryIntake(food,true,false);
            var season=Stack(true,1);
            for(int i=0;i<names.Length;i++)
            {
                spices[i]=new SlotImage(12);
                names[i]=Small(" ",41,12,8);
                int index=i;
                recover[i]=new MachineryButton("捞",()=>
                {
                    var choice=recoverable[index];
                    Recover(choice.Slot,choice.Native);
                },16,13).SetFillWidth(false);
                var spiceRow=Stack(false,1,spices[i].Cell,names[i],recover[i])
                    .SetMainAlign(MachineryStack.Align.Start);
                Display(recover[i],false);
                spiceRow.ResizePixels(71,16);
                LayerCell(spiceRow,0,12,14);
                LayerCell(spiceRow,13,58,14);
                season.Add(spiceRow);
                reactions[i]=new HeatGauge(spiceRow.rectTransform,55,5,16,6);
            }
            Spices=new MachineryIntake(season,true,false);
            waterBar.SetColor(new Color32(90,166,187,255));
            oilBar.SetColor(new Color32(223,154,67,255));
            Liquids=new MachineryIntake(Stack(true,2,temperature,water,waterBar,waterHeat,oil,oilBar,oilHeat,capacity),true,false);
            for(int i=0;i<choices.Length;i++)
            {
                int n=i;
                choices[i]=new MachineryButton(i==0?"按量":i.ToString(),()=>
                {
                    Dismiss();
                    CancelTransfer(this);
                    CookingGameplay.SetPortionCount(Item,n);
                    Refresh();
                },i==0?36:23,16).SetFillWidth(false);
            }
            receive=new MachineryButton("接收",ReceiveOrUncover,56,16).SetFillWidth(false);
            dumpBtn=new MachineryButton("倒空",DumpPan,56,16).SetFillWidth(false);
            // Reserve both lines. A changing portion count, a lid or a second
            // pan must not displace a hot layer or a control under the pointer.
            var choose=Stack(false,1,servings,FixedCommand(choices[0],36),FixedCommand(choices[1],23),
                FixedCommand(choices[2],23),FixedCommand(choices[3],23),FixedCommand(choices[4],23))
                .SetMainAlign(MachineryStack.Align.Start);
            choose.ResizePixels(191,16);
            var extra=Stack(false,1,status,FixedCommand(receive),FixedCommand(dumpBtn))
                .SetMainAlign(MachineryStack.Align.Start);
            extra.ResizePixels(191,16);
            Serving=Stack(true,1,choose,extra);
            Serving.ResizePixels(191,33);
#if COOKING_WALL
            dropEdge=PanBorder(Body.handler,199,109);
#endif
            foreach (PixelElement panel in new PixelElement[] { Body, Spices, Liquids, Serving })
            {
                // A native intake may have no hits between its vents. Keep the
                // invisible receiver behind every real control and inside the window.
                var target = new GameObject("PotDrop", typeof(RectTransform),typeof(Image));
                var rect = (RectTransform)target.transform;
                rect.SetParent(panel.rectTransform,false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                var area = target.GetComponent<Image>();
                area.color = Color.clear;
                area.raycastTarget = true;
            }
        }

        private readonly Dictionary<int,GameItem> bySlot=new(Pan.IngredientCapacity+Pan.SeasoningCapacity);
        private GameItem? Native(int slot) => bySlot.GetValueOrDefault(slot);
        private Pan? shown;
        private long revision=-1;
        private bool hadRead,hadControl,first=true;
        private int storedCount=-1;
        private bool hasLoose;
        private float waterFraction=-1,oilFraction=-1;
        private bool CurrentNotice=>reportStamp!=null && Time.unscaledTime<reportUntil &&
            ReferenceEquals(reportOrigin,Item.parentInventory) &&
            ReferenceEquals(reportStamp,CookingGameplay.PanActionStamp(Item));
        internal bool Changed() => reportStamp!=null && !CurrentNotice ||
            (CookingGameplay.TryGetPan(Item,out var pan)
                ? !ReferenceEquals(shown,pan) || revision!=pan.DisplayRevision : shown!=null);

        internal override void Refresh()
        {
            bool valid=CookingGameplay.TryGetPan(Item,out var pan);
            bool read=valid && Readable(Item);
            bool pending=valid && CookingGameplay.HasPendingServings(Item);
            bool owned=valid && GeneralHelper.IsItemEffectivelyOwned(Item);
            bool usable=owned && !pending && !pan.IsCovered;
            if(reportStamp!=null && (!CurrentNotice || !owned))Dismiss();
            if(transferSelection is { } pendingMove && ReferenceEquals(pendingMove.Source,this) &&
                (!usable || !ReferenceEquals(CookingGameplay.FindTransferableIngredient(Item,pendingMove.Slot),pendingMove.Ingredient)))
                CancelTransfer(this);
            int size=storage.childItems.Count;
            if(first || !ReferenceEquals(shown,pan) || revision!=(pan?.DisplayRevision??-1) ||
                hadRead!=read || hadControl!=usable || storedCount!=size)
            {
                bySlot.Clear();
                foreach(var child in storage.childItems)
                    bySlot.TryAdd(child.ReadTagInt(CookingGameplay.PartTag),child);
                RefreshContents(pan!,valid,read,usable);
                shown=pan;
                revision=pan?.DisplayRevision??-1;
                first=false;
                hadRead=read;
                hadControl=usable;
                storedCount=size;
            }
            RefreshActions(pan!,valid,pending,owned,usable);
        }

        private void RefreshContents(Pan pan,bool valid,bool read,bool usable)
        {
            var positions=valid?pan.Positions:null;
            for(int i=0;i<rows.Length;i++)
            {
                var portion=positions!=null && i<positions.Count ? positions[i]:null;
                rows[i].Update(portion,portion==null?null:Native((int)portion.Slot+1),read,usable,
                    portion!=null && pan.CanTransferIngredient(portion.Slot));
            }
            hasLoose=valid && pan.LooseItems.Count!=0;
            var loose=hasLoose?pan.LooseItems.Keys.OrderByDescending(slot=>slot).ToArray():Array.Empty<int>();
            for(int i=0;i<names.Length;i++)
            {
                var spice=valid && i<pan.Seasonings.Count ? pan.Seasonings[i]:null;
                int ordinal=valid?i-pan.Seasonings.Count:-1;
                int looseSlot=ordinal>=0 && ordinal<loose.Length ? loose[ordinal] : 0;
                var native=spice!=null?Native(-spice.Slot):looseSlot!=0?Native(looseSlot):null;
                recoverable[i]=(looseSlot,native);
                recover[i].SetDisabled(!usable || looseSlot==0 || native==null);
                if (recover[i].rectTransform.gameObject.activeSelf!=(looseSlot!=0))
                    recover[i].rectTransform.gameObject.SetActive(looseSlot!=0);
                if (looseSlot!=0 && native!=null)
                {
                    string tip="捞回"+native.name+" · "+pan.LooseItems[looseSlot];
                    if (recover[i].description!=tip) recover[i].SetDescription(tip);
                }
                spices[i].Show(native);
                string name=spice!=null?Compact(spice.Name,5):native!=null?Compact(native.name,5):valid && ordinal>=loose.Length && ordinal<loose.Length+pan.StarterSlots?"底汤":" ";
                if(spice?.Distribution!=null)
                {
                    string n=spice.Doses<.01m?"<.01":spice.Doses.ToString("0.##");
                    name=Compact(spice.Name,Math.Max(1,5-(n.Length+1)/2))+"×"+n;
                }
                reactions[i].Season(spice);
                if (spice?.IsDreamDust==true) name=Compact(spice.Name,3)+(spice.HasOverheated?"已转":">60");
                UpdateText(names[i],name);
            }
            long w=valid?pan.WaterMicroliters:0;
            long o=valid?pan.OilMicroliters:0;
            long max=valid?pan.LiquidCapacityMicroliters:1;
            UpdateText(temperature,read?$"锅 {pan.BodyTemperatureCelsius:0}°C":"未监测");
            string waterLabel="水 "+ShortAmount(w), oilLabel="油 "+ShortAmount(o);
            string waterTemp=read && w>0 ? Temperature(pan.WaterTemperatureCelsius):"";
            string oilTemp=read && o>0 ? Temperature(pan.OilTemperatureCelsius):"";
            UpdateText(water,waterTip?.Amount(waterLabel) ?? waterLabel);
            UpdateText(oil,oilTip?.Amount(oilLabel) ?? oilLabel);
            UpdateText(waterHeat,waterTip?.Heat(waterTemp) ?? waterTemp);
            UpdateText(oilHeat,oilTip?.Heat(oilTemp) ?? oilTemp);
            UpdateText(capacity,valid?"上限 "+Capacity(pan.WaterCapacityMilliliters):"—");
            if(waterFraction!=(float)w/max) waterBar.SetValue(waterFraction=(float)w/max);
            if(oilFraction!=(float)o/max) oilBar.SetValue(oilFraction=(float)o/max);
        }

        private static MachineryStack FixedCommand(MachineryButton button,int width=56)
        {
            var cell=Stack(true,0,button);
            cell.ResizePixels(width,16);
            Display(button,false);
            return cell;
        }

        internal static void Display(MachineryButton button,bool visible)
        {
            var go=button.rectTransform.gameObject;
            if(go.activeSelf==visible)return;
            // Stock SetHidden also zeroes the button's dimensions. Reset its
            // press state without changing the size or moving another cell.
            if(!visible)button.Reset();
            go.SetActive(visible);
        }

        private void RefreshActions(Pan pan,bool valid,bool pending,bool owned,bool usable)
        {
            bool steam=Item.identifier==CookingGameplay.SteamerId;
            GameItem? picked=transferSelection is { } choiceHere && ReferenceEquals(this,choiceHere.Source)
                ?choiceHere.Ingredient:null;
            foreach(var row in rows)row.MarkSelection(picked);
            int count=valid?CookingGameplay.AvailablePortionCount(Item):0;
            string? unavailable=!valid?"记录异常":!owned?"请先取得厨具":pending?"已分份，先取完余份。":
                pan.IsCovered?"先揭盖或移开蒸笼。":count<=0?"暂无成品":null;
            for(int i=0;i<choices.Length;i++)
            {
                Command(choices[i],unavailable,i==0?"按食材量分份。拖入空盘取一份。":
                    $"分成 {i} 份。拖入空盘取一份。");
                Display(choices[i],count>0 && !pending && !pan.IsCovered);
            }
            bool automatic=count>0 && CookingGameplay.SealChoice(Item)==0;
            UpdateText(servings,pending?$"余 {count} 份":count==0?(valid?$"食材 {pan.Ingredients.Count}/6":" "):automatic?$"按量 {count} 份":$"分 {count} 份");
            bool covered=valid && owned && pan.IsCovered;
            var basket=CookingGameplay.Basket(Item);
            string verb=ReceiveVerb(covered,basket);
            if(receive.text!=verb)receive.SetText(verb);
            string? blockReceive=covered?null:!usable?unavailable??"暂不可用":
                transferSelection is not { } choice?"先选食材。":
                ReferenceEquals(choice.Source,this)?"到另一件厨具接收，再点转出可取消。":
                !CookingGameplay.CanReceiveIngredient(choice.Source.Item,Item)?"请腾出食材位。":null;
            Command(receive,blockReceive,covered?"取下最上层，放回台面或背包。":"接收选中的一份食材。");
            Display(receive,covered || transferSelection is { } other && !ReferenceEquals(other.Source,this));
            bool canDump = owned && valid && !pan.IsCovered && CookingGameplay.CanDumpPan(Item);
            Command(dumpBtn,canDump?null:covered?"先揭盖或移开蒸笼。":!owned?"请先取得厨具":"暂无可倒掉的内容",
                steam?"再点一次倒掉笼内食物，保留蒸笼。":"再点一次倒掉整锅食物与油水。保留空锅，能捞回的杂物自动退回。");
            Display(dumpBtn,canDump);
            if (!canDump && confirmingDump)Dismiss();
            string dumpCaption = confirmingDump ? "确认倒空" : "倒空";
            if (dumpBtn.text != dumpCaption) dumpBtn.SetText(dumpCaption);
            var lower=Item.identifier==CookingGameplay.SteamerId?Item.parentInventory?.GetParentItem():basket!=null?Item:null;
            string? steamState=lower!=null && CookingGameplay.Basket(lower)!=null && CookingGameplay.TryGetPan(lower,out var boiler) ?
                boiler.SteamStatus:null;
            UpdateText(status,!valid?"记录异常":pending?"拖入空盘":steamState!=null?steamState:pan.IsCovered?"已盖":hasLoose?"杂物随菜":
                transferSelection is { } selected && ReferenceEquals(selected.Source,this)?"待转出":count>0?"拖入空盘":"拖入食材");
            if(reportStamp==null)
                Title(valid && pan.Residues.Count>0 ? Item.name+"  残味："+string.Join("、",pan.Residues) : Item.name);
        }

        private static string ShortAmount(long n) => n<1000 ? Amount(n) :
            (n/1000d).ToString("0.#",CultureInfo.InvariantCulture)+" mL";
        private void Title(string title)
        {
            title=Compact(title,Item.identifier==CookingGameplay.SteamerId?23:39);
            if(lastTitle==title) return;
            Window.SetTitle(title);
            lastTitle=title;
        }
        internal void Dismiss()
        {
            if(reportStamp==null)return;
            reportStamp=reportOrigin=null;
            if(confirmingDump)dumpBtn.SetText("倒空");
            confirmingDump=false;
            Title(Item.name);
        }
        internal void Report(string? message)
        {
            Dismiss();
            if (string.IsNullOrWhiteSpace(message))
                return;
            reportStamp=CookingGameplay.PanActionStamp(Item);
            reportOrigin=Item.parentInventory;
            reportUntil=Time.unscaledTime+3.5f;
            Title(Item.name+"  "+Compact(message,Item.identifier==CookingGameplay.SteamerId?14:24));
        }

        internal void ReleaseDisplay()
        {
#if COOKING_WALL
            foreach(var row in rows)row.EndPanDrag();
#endif
            CloseLiquidHints();
            reportStamp=reportOrigin=null;
            confirmingDump=false;
            bySlot.Clear();
            shown=null;
            first=true;
        }
        internal static void ForgetSelection(GameItem item)
        {
            if(transferSelection is { } pick &&
               (ReferenceEquals(pick.Source.Item,item)||ReferenceEquals(pick.Ingredient,item))) transferSelection=null;
        }
        internal static void CancelTransfer(WokView? source=null)
        {
            if(transferSelection is not { } pick || source!=null && !ReferenceEquals(pick.Source,source))return;
            transferSelection=null;
            if(OpenWindows.Contains(pick.Source))pick.Source.Dismiss();
            RefreshTransfers();
        }

        private static void RefreshTransfers()
        {
            // A selection affects every open pot's receive button. This is an
            // action edge, not a per-frame scan of inventory or recipe data.
            foreach(var window in OpenWindows)
            {
                if(window is not WokView pot || !pot.Window.IsVisible())continue;
                if(transferSelection is { } offer && !ReferenceEquals(offer.Source,pot) &&
                    CookingGameplay.CanReceiveIngredient(offer.Source.Item,pot.Item))pot.Dismiss();
                pot.Refresh();
            }
        }

        internal LayerRow? HitRow(Transform front)
        {
            if(!Window.IsVisible() || !Window.rectTransform.gameObject.activeInHierarchy ||
                !front.IsChildOf(Window.rectTransform))return null;
            foreach(var row in rows)if(row.Hit(front))return row;
            return null;
        }

        internal void Recover(int slot,GameItem? native)
        {
            bool recovered=CookingGameplay.TryRecover(Item,slot,native,out string message);
            if (recovered)
                CancelTransfer(this);
            Report(string.IsNullOrWhiteSpace(message)
                ? (recovered ? "已捞回"+native?.name+"。" : "物件仍在锅里。") : message);
            Refresh();
        }

        internal void Select(IngredientSlot slot,bool charcoal)
        {
            Dismiss();
            if (charcoal)
            {
                if(CookingGameplay.TryExtractCharcoal(Item,slot,out string text)) CancelTransfer(this);
                Report(text);
            }
            else if(CookingGameplay.FindTransferableIngredient(Item,slot) is { } item)
            {
                if (transferSelection is { } old && ReferenceEquals(old.Ingredient,item))
                {
                    CancelTransfer(this);
                    Report("已取消转锅。");
                }
                else
                {
                    CancelTransfer();
                    transferSelection=(this,slot,item);
                    Report("在另一件厨具中点「接收」。");
                    RefreshTransfers();
                }
            }
            Refresh();
        }
        private static string ReceiveVerb(bool covered,GameItem? basket)=>
            !covered ? "接收" : basket!=null && !CookingGameplay.CanTakeLid(basket) ? "移开蒸笼" : "揭盖";

        private void ReceiveOrUncover()
        {
            Dismiss();
            bool covered=CookingGameplay.CanTakeLid(Item);
            // The same control changes role. A stale release must never
            // uncover a pot or send a layer on a different command.
            if(!Window.IsVisible() || !OpenWindows.Contains(this) ||
#if COOKING_WALL
               KitchenDropTargets.LockedPan(Item) || DoughCapture.Busy || !DoughCapture.HandFree ||
#endif
               receive.text!=ReceiveVerb(covered,CookingGameplay.Basket(Item)))
            {
                if(receive.text=="接收")CancelTransfer();
                if(OpenWindows.Contains(this))Refresh();
                return;
            }
            if(covered)
            {
                CancelTransfer(this);
                if (!CookingGameplay.TryTakeLid(Item))Report("请腾出台面");
                Refresh();
                return;
            }
            ReceiveIngredient();
        }

        private void ReceiveIngredient()
        {
            if(transferSelection is not { } pick){Refresh();return;}
            CancelTransfer();
            if(!OpenWindows.Contains(pick.Source) || !pick.Source.Window.IsVisible() ||
               !ReferenceEquals(CookingGameplay.FindTransferableIngredient(pick.Source.Item,pick.Slot),pick.Ingredient))
            {
                Report("来源窗口已关闭或食材已变动。");
                return;
            }
            if(!OpenWindows.Contains(this) || !Window.IsVisible() ||
#if COOKING_WALL
               !DoughCapture.HandFree || DoughCapture.Busy || !pick.Source.Offers(pick.Slot,pick.Ingredient) ||
               !CanAccept(pick.Source.Item,Item) ||
#endif
               !CookingGameplay.TryTransferIngredient(pick.Source.Item,pick.Slot,pick.Ingredient,Item))
            {
                Report("食材仍在原处。");
                return;
            }
            pick.Source.Refresh();
            Report("已转入一份食材。");
            Refresh();
        }

        private void DumpPan()
        {
            // A drop, interruption or item replacement can occur between the
            // two clicks, before CookingWindowRefresh has run even once.
            bool confirmed=confirmingDump && CurrentNotice;
            Dismiss();
            CancelTransfer(this);
            if (!Window.IsVisible() || !OpenWindows.Contains(this) ||
#if COOKING_WALL
                KitchenDropTargets.LockedPan(Item) || DoughCapture.Busy || !DoughCapture.HandFree ||
#endif
                !CookingGameplay.CanDumpPan(Item))
            {
                Refresh();
                return;
            }
            if (!confirmed)
            {
                Report("再点一次确认倒空。");
                confirmingDump=true;
                Refresh();
                return;
            }
            CookingGameplay.TryDumpPan(Item, out string msg);
            Report(msg);
            Refresh();
        }

        internal bool IsDropTarget(RaycastResult hit,Vector2 point)
        {
            if (!Window.IsVisible() || !hit.gameObject.transform.IsChildOf(Window.rectTransform)) return false;
            Camera camera=hit.module.eventCamera;
            bool Within(PixelElement e)=>RectTransformUtility.RectangleContainsScreenPoint(e.rectTransform,point,camera);
            return Within(Body)||Within(Spices)||Within(Liquids)||Within(Serving);
        }
    }

    // Use the same flat cell backdrop as GameSlotInventory.SetMachineryStyle.
    // The one real inventory remains the original pot's hidden stock grid.
    private static void LayerCell(MachineryStack row,int x,int width,int height)
    {
        var cell=TreeNodeRender.Instantiate().SetParent(row.handler);
        cell.rectTransform.SetAsFirstSibling();
        MachineryStyle.SetFlat(cell,MachineryStyle.CELL_COLOR);
        MachineryStyle.Place(cell,x,0,width,height);
        cell.image.raycastTarget=false;
    }

    private sealed partial class LayerRow
    {
        private readonly SlotImage icon=new(16);
        private readonly MachineryText slot=Small(" ",9);
        private readonly MachineryText name=Small(" ",46);
        private readonly MachineryText temp=Small(" ",24,14,8);
        private readonly HeatGauge gauge;
        private readonly MachineryButton action;
        private readonly MachineryButton recover;
        private GameItem? original;
        private readonly string empty;
        private IngredientSlot? current;
        private bool coal;
        private bool selected,retrievable;
        internal void MarkSelection(GameItem? picked)
        {
            bool next=picked!=null && ReferenceEquals(picked,original);
            if(selected==next)return;
            selected=next;
            PaintActions();
        }

        private void PaintActions()
        {
#if COOKING_WALL
            bool visible=current!=null && (hovered || selected || drag.IsDragging);
#else
            bool visible=current!=null;
#endif
            WokView.Display(action,visible || coal);
            WokView.Display(recover,visible && retrievable);
        }
        internal MachineryStack Line { get; }
        internal bool Hit(Transform front) => Line.rectTransform!=null &&
            Line.rectTransform.gameObject.activeInHierarchy && front.IsChildOf(Line.rectTransform);
        internal int Slot => current is { } key?(int)key+1:0;
        internal GameItem? Original=>original;
        internal LayerRow(WokView owner,int index)
        {
            empty=index==0?(owner.Item.identifier==CookingGameplay.SteamerId?"笼底":"锅底"):" ";
            UpdateText(name,empty);
            action=new MachineryButton("转出",()=>{
                if(ClickAllowed && current is { } key)owner.Select(key,coal);
            },25,16).SetFillWidth(false);
            recover=new MachineryButton("捞",()=>
            {
                if(ClickAllowed && current is { } key) owner.Recover((int)key+1,original);
            },16,16).SetFillWidth(false);
            recover.SetDescription("捞回这一份。保留刀工、熟度和附味。也可把空碗、备菜板或签拖到这一行。");
            var track=Small(" ",49,14,8);
            Line=Stack(false,1,slot,icon.Cell,name,temp,track,action,recover)
                .SetMainAlign(MachineryStack.Align.Start);
            Line.ResizePixels(191,16);
            action.rectTransform.gameObject.SetActive(false);
            recover.rectTransform.gameObject.SetActive(false);
            gauge=new HeatGauge(track.rectTransform,0,3,49,8);
            LayerCell(Line,10,16,16);
            LayerCell(Line,27,164,16);
#if COOKING_WALL
            WirePanLayer(owner);
#endif
        }
        internal void Update(IngredientPortion? item,GameItem? native,bool read,bool usable,bool canMove)
        {
            current=item?.Slot;
            original=native;
            if (item != null && item.IsPrepared && !item.PreviousPreparation.Any(p=>p.Dough!=null))
                icon.ShowModSprite("cooking_reheat_food");
            else
                icon.Show(native);
            coal=item?.CharcoalReady==true;
            canMove=canMove && native!=null && !CookingGameplay.IsFinishedFood(native);
            retrievable=canMove;
            recover.SetDisabled(!usable || !canMove || native==null);
            action.SetDisabled(!usable || !coal && !canMove);
            PaintActions();
            string caption=coal?"取炭":"转出";
#if COOKING_WALL
            movable=usable && canMove;
#endif
            if(action.text!=caption) action.SetText(caption);
            UpdateText(slot,current?.ToString()??" ");
            string displayName = empty;
            string tip = "";
            if (item != null)
            {
                if(item.PreviousPreparation.FirstOrDefault(p=>p.Dough!=null)?.Dough is { } d)
                {
                    displayName=Compact(d.Broken?"破·"+d.Form:d.Form,5);
                    if(d.Form is "裹浆奶冻" or "奶冻块")
                        tip=d.Form+" · "+(d.Filled?"外糊":"表面")+Sensors.QualitativeDoneness(d.SkinCook)+
                            " · "+CharName(item.Thermal.CharLevel)+(read?$" · 外 {d.Surface:0}°C · 奶冻心 {d.Center:0}°C":"");
                    else tip=d.Form+(read?$" · 面皮 {d.Surface:0}°C {Sensors.QualitativeDoneness(d.SkinCook)}"+(d.Filled?
                        $" · 馅心 {d.Center:0}°C {Sensors.QualitativeDoneness(d.FillCook)} · "+(d.Broken?"已破裂":$"完整 {d.Integrity:0}%"):""):"");
                }
                else if (item.IsPrepared)
                {
                    var srcs = item.Sources.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToArray();
                    displayName = srcs.Length > 0 ? Compact("复:" + string.Join("+", srcs.Take(2)), 5) : "复热菜";
                    string srcFull = srcs.Length > 0 ? string.Join("、", srcs.Take(6)) : item.Name;
                    tip = $"复热菜（{srcFull}）" + (read ?
                        " · " + Sensors.QualitativeDoneness(item.Thermal.Maturity) + " · " + CharName(item.Thermal.CharLevel) : "");
                }
                else
                {
                    displayName = Compact(item.Name, 5);
                    tip = item.Name + " · " + CutNames[(int)item.Cut] + (read ?
                        " · " + Sensors.QualitativeDoneness(item.Thermal.Maturity) + " · " + CharName(item.Thermal.CharLevel) : "");
                }
            }
            UpdateText(name, displayName);
            UpdateText(temp,read&&item!=null?$"{item.Thermal.TemperatureCelsius:0}°":"");
            if(item==null) gauge.Hide(); else gauge.Show(item);
            if(item!=null)
                tip+="\n"+(!usable?"检查锅盖、所有权和待取的成品。":coal?"取出木炭。":
                    canMove?"拖到另一口锅或蒸笼。也可点选后接收，再点一次取消。":"这份食材不能单独转移。");
            if(action.description!=tip) action.SetDescription(tip);
        }

        private bool ClickAllowed =>
#if COOKING_WALL
            !drag.SuppressClick && !DoughCapture.Busy && DoughCapture.HandFree;
#else
            true;
#endif
    }

    private static string CharName(CharLevel state) => state switch
    {
        CharLevel.Light => "微焦", CharLevel.Toasted => "焦香", CharLevel.PartlyCharred => "半焦",
        CharLevel.Charred => "全焦", CharLevel.Carbonized => "焦炭", _ => "无焦"
    };
}

internal sealed class CookingWindowRefresh : MonoBehaviour
{
    internal Action? GuardPointer { get; set; }
    internal Func<bool>? Changed { get; set; }
    internal Action? Refresh { get; set; }
    internal Action? Suspended { get; set; }
    internal Action? Resumed { get; set; }
    internal Action? Disposed { get; set; }
    private float nextRefresh;

    private void Update()
    {
        GuardPointer?.Invoke();
        if (Time.unscaledTime < nextRefresh && Changed?.Invoke()!=true)
            return;
        nextRefresh = Time.unscaledTime + 0.2f;
        Refresh?.Invoke();
    }

    private void OnDisable() => Suspended?.Invoke();
    private void OnEnable() => Resumed?.Invoke();
    private void OnDestroy() => Disposed?.Invoke();
}




