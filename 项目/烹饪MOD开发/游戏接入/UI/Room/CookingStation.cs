#if COOKING_WALL
using ProbablyStolenCooking.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static readonly Station?[] stations = new Station?[2];
    private static readonly string[] levels = { "关火","小火","中火","大火" };
    private static float nextRead;
    private static GameObject? orderBannerObj;
    private static TMP_Text? orderBannerHeader, orderBannerBody;
    // A single fixed strip. Camera tail and text end before the order slip.
    // The book tab is between the slip and the start of the extractor.
    private const int OrderLeft=564, OrderWidth=768, BookTabLeft=1172;
    private static CustomUITooltipTrigger? orderDetail;

    private static void BuildOrderBanner()
    {
        orderBannerObj = null;
        orderDetail = null;
        orderBannerHeader = orderBannerBody = null;
        if (!InKitchen || root == null) return;
        if (CookingGameplay.NotebookEnabled) root.gameObject.AddComponent<RecipeNotebook>().Build();
        // The light starts at y=48. Nothing on the sign extends onto the
        // lamp, even for multi-course requests. Hover uses the native tooltip.
        var bg = Art("_orderBanner", OrderLeft, 1, OrderWidth, 44);
        bg.color = new Color32(197,196,174,255);
        bg.raycastTarget = true;
        orderBannerObj = bg.gameObject;
        orderDetail = bg.gameObject.AddComponent<CustomUITooltipTrigger>();

        var topLine = Box("orderBorderTop", bg.rectTransform, 0, 0, OrderWidth, 3).gameObject.AddComponent<Image>();
        topLine.color = new Color32(226,224,202,255);
        topLine.raycastTarget = false;
        var botLine = Box("orderBorderBot", bg.rectTransform, 0, 41, OrderWidth, 3).gameObject.AddComponent<Image>();
        botLine.color = new Color32(83, 67, 78, 255);
        botLine.raycastTarget = false;

        var stamp=Box("orderStamp",bg.rectTransform,4,4,62,36).gameObject.AddComponent<Image>();
        stamp.color=TabletStyle.BARGAIN_RED;
        stamp.raycastTarget=false;
        orderBannerHeader = Box("orderHeader", bg.rectTransform, 5, 4, 60, 36).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) orderBannerHeader.font = font;
        orderBannerHeader.text = "点餐";
        orderBannerHeader.fontSize = 20;
        orderBannerHeader.alignment = TextAlignmentOptions.Center;
        orderBannerHeader.color = new Color32(238,227,203,255);
        orderBannerHeader.richText = false;
        orderBannerHeader.raycastTarget = false;
        orderBannerHeader.enableAutoSizing = true;
        orderBannerHeader.fontSizeMin = 16;
        orderBannerHeader.fontSizeMax = 20;

        orderBannerBody = Box("orderBody", bg.rectTransform, 76, 3, OrderWidth-84, 38).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) orderBannerBody.font = font;
        orderBannerBody.fontSize = 21;
        orderBannerBody.alignment = TextAlignmentOptions.MidlineLeft;
        orderBannerBody.color = TabletStyle.INK;
        orderBannerBody.richText = false;
        orderBannerBody.enableWordWrapping = true;
        orderBannerBody.overflowMode = TextOverflowModes.Ellipsis;
        orderBannerBody.raycastTarget = false;
        orderBannerBody.enableAutoSizing = true;
        orderBannerBody.fontSizeMin = 14;
        orderBannerBody.fontSizeMax = 21;

        UpdateOrderBanner();
    }

    private static void UpdateOrderBanner()
    {
        if (orderBannerObj == null || orderBannerHeader == null || orderBannerBody == null || orderDetail == null) return;
#if COOKING_DINER
        var order = CookingGameplay.CurrentOrderBanner();
        if (order is { } info)
        {
            if (!orderBannerObj.activeSelf) orderBannerObj.SetActive(true);
            string body=info.Requirement.Replace("\r","").Replace("\n","　");
            if (orderBannerBody.text != body) orderBannerBody.text = body;
            orderDetail.tooltipText=info.Header+"\n"+info.Requirement;
            return;
        }
#endif
        if (orderBannerObj.activeSelf) orderBannerObj.SetActive(false);
    }

    private static void BuildStations()
    {
        BuildOrderBanner();
        if (wall.Has(Fixture.Monitor)) Art("fixed",1444,616,176,52);
        for (int i=0;i<2;i++)
            if (wall.CanHeat(i)) stations[i] = new Station(i);
        nextRead = 0;
    }
    private static void ReadStations()
    {
        if (!InKitchen || Time.unscaledTime < nextRead) return;
        nextRead = Time.unscaledTime + .15f;
        UpdateOrderBanner();
        foreach (var station in stations) station?.Read();
        CheckSheet();

    }

    internal static bool AtLowerRim(GameItem pot)
    {
        // In an inventory the lower pot is addressed directly. In the kitchen
        // a top-down stack shares its silhouette with the basket above it.
        if(!ready || !InKitchen)return true;
        for(int i=0;i<stations.Length;i++)
            if(ReferenceEquals(Wok(i),pot))return stations[i]?.OnRim()==true;
        return true;
    }

    private sealed class Station
    {
        private readonly int n;
        private readonly Image lamp;
        private readonly RectTransform dropSurface;
        private bool? checkedMounted;
        private readonly int createdFrame = Time.frameCount;
        private readonly TMP_Text heat, screen, contents, header, footer;
        private const int MaxRows=Pan.IngredientCapacity+Pan.SeasoningCapacity;
        private readonly TMP_Text[] readings=new TMP_Text[MaxRows];
        private readonly HeatGauge[] gauges=new HeatGauge[MaxRows];
        private float messageUntil;
        private GameItem? displayedBasket;
        private bool showUpper;
        private bool selectedLayer;
        private readonly Image toggle;
        private readonly CustomUITooltipTrigger hint;
        private readonly HobPress surfacePress;
        internal bool OverSurface=>surfacePress.Hovered;
        private GameItem? mounted;
        private int openedFrame=-1;
        internal bool OnRim()
        {
            if(!dropSurface.gameObject.activeInHierarchy ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(dropSurface,KitchenInput.Position,null,out var point))return false;
            var r=dropSurface.rect;
            if(!r.Contains(point)||r.width<=0||r.height<=0)return false;
            float x=2*(point.x-r.center.x)/r.width, y=2*(point.y-r.center.y)/r.height;
            return x*x+y*y>=.49f;
        }

        internal Station(int index)
        {
            n=index;
            int x=RoomGeometry.BurnerX(n);
            AttachHob(n,OpenDetails);
            var surface=Art("_hob",x+4,294,272,237);
            surfacePress=WireHob(surface.gameObject,n,OpenDetails,true);
            hint=surface.gameObject.AddComponent<CustomUITooltipTrigger>();
            dropSurface=surface.rectTransform;
            DropZones[surface.gameObject]=(n,Target.Pan);
            contents=Label("",x+6,532,268,64,21);
            contents.enableAutoSizing=true;
            contents.fontSizeMax=21;
            contents.fontSizeMin=16;
            var knob=Art("_knob",x+4,598,84,96);
            WireHob(knob.gameObject,n,TurnKnob);
            knob.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText="炉火 · 关 / 小 / 中 / 大";
            lamp=Art("_lamp",x+75,619,12,11);
            heat=Label("",x+94,616,172,52,25);
            var monitor=Art("monitor",x,724,280,340);
            if(wall.CanMonitor(n))WireHob(monitor.gameObject,n,OpenDetails);
            screen=Label("",x+14,734,252,316,wall.Advanced(n) ? 19 : 21);
            screen.enableAutoSizing=true;
            screen.fontSizeMax=wall.Advanced(n) ? 19 : 21;
            screen.fontSizeMin=16;
            screen.color=new Color32(155,225,190,255);
            TMP_Text Readout(int y,int w,int h,int size)
            {
                var label=Label("",x+14,y,w,h,size);
                label.enableAutoSizing=true;
                label.fontSizeMax=size;
                label.fontSizeMin=11;
                label.color=screen.color;
                label.raycastTarget=false;
                return label;
            }
            header=Readout(734,252,25,19);
            toggle=Art("_steamLayer",x+10,730,260,30);
            toggle.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText="切换蒸笼和下锅";
            WireHob(toggle.gameObject,n,()=>{
                if(displayedBasket==null || !ReferenceEquals(displayedBasket,CookingGameplay.Basket(Wok(n))))return;
                showUpper=!showUpper;
                selectedLayer=true;
                lastTier=-1;
                Read();
            });
            toggle.color=Color.clear;
            toggle.gameObject.SetActive(false);
            footer=Readout(999,252,51,16);
            for(int i=0;i<MaxRows;i++)
            {
                var line=readings[i]=Readout(760+17*i,131,17,16);
                line.alignment=TextAlignmentOptions.MidlineLeft;
                gauges[i]=new HeatGauge(line.rectTransform,134,2,117,13);
            }
        }

        private Pan? lastPan;
        private long lastRevision;
        private int lastTier=-1;
        private string summary="";
        private void Monitor(Pan? pan,int tier)
        {
            long revision=pan?.DisplayRevision??-1;
            if(ReferenceEquals(lastPan,pan) && lastTier==tier && lastRevision==revision) return;
            lastPan=pan;
            lastTier=tier;
            lastRevision=revision;
            summary=pan==null ? "" : pan.IsCovered ? "已盖锅" :
                string.Join(" · ",pan.Ingredients.Take(3).Select(i=>i.Name));
            header.text=pan==null?"":Sensors.Header(pan,n,tier);
            footer.text=pan==null?"":Sensors.Footer(pan,tier);
            int row=0;
            if(pan!=null)
            {
                screen.text="";
                int rows=pan.IngredientCount;
                foreach(var spice in pan.Seasonings)if(spice.TracksDoneness || spice.IsDreamDust)rows++;
                int pitch=Math.Min(29,238/Math.Max(1,rows));
                for(int i=0;i<rows;i++)readings[i].rectTransform.anchoredPosition=new Vector2(
                    RoomGeometry.BurnerX(n)+14,-760-i*pitch);
                var positions=pan.Positions;
                for(int i=positions.Count-1;i>=0;i--)
                {
                    var part=positions[i];
                    if(part==null) continue;
                    string name=part.Name.Length<=5?part.Name:part.Name.Substring(0,4)+"…";
                    string temp=tier>0?$" {part.Thermal.TemperatureCelsius:0}°":"";
                    readings[row].text=$"{part.Slot} {name}{temp}";
                    gauges[row++].Show(part);
                }
                foreach(var spice in pan.Seasonings)
                {
                    if(!spice.TracksDoneness && !spice.IsDreamDust) continue;
                    string marker=spice.IsDreamDust?(spice.HasOverheated?" 已转化":" >60°"):"";
                    string temp=tier>0?$" {spice.Thermal.TemperatureCelsius:0}°":"";
                    readings[row].text=spice.Name+temp+marker;
                    gauges[row++].Season(spice);
                }
                if(row==0)screen.text=pan.LooseItems.Count>0?"有杂物":pan.Seasonings.Count>0?"已调味":
                    pan.LiquidMicroliters>0?"待下料":"空锅";
            }
            for(;row<MaxRows;row++)
            {
                readings[row].text="";
                gauges[row].Hide();
            }
        }

        private void OpenDetails()
        {
            if (ItemSelectHandler.current is { IsEquipped: true } selector)
            {
                var eq = selector.GetEquippedItem();
                if (eq != null && (eq.identifier == CookingGameplay.SpatulaId || CookingGameplay.IsOilBottle(eq)
                    || eq.IsTag(WaterHelper.LIQUID_CONTAINER_TAG)))
                {
                    // Avoid double-triggering if ItemSelectHandler.OnEventPress already targeted the wok sprite on MouseDown.
                    if (Time.frameCount - CookingGameplay.LastDropFrame > 2)
                    {
                        bool reverse = eq.identifier == CookingGameplay.SpatulaId &&
                            (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
                        RoomDrop.Apply(eq, n, reverse);
                        Read();
                    }
                }
                return;
            }
            if(Wok(n)==null || openedFrame==Time.frameCount)return;
            openedFrame=Time.frameCount;
            // Unmodified click follows the visible tier. Shift still opens
            // the lower pan unless a layer was explicitly selected.
            bool shift=Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            Details(n,showUpper && (selectedLayer || !shift) ? displayedBasket : null);
        }

        private void TurnKnob()
        {
            if (Wok(n) is not { } wok || !CookingGameplay.TryGetPan(wok,out var pan))
            { Report("请先放锅"); return; }
            bool serving=CookingGameplay.HasPendingServings(wok);
            var nextHeat = serving ? HeatLevel.Off : (HeatLevel)(((int)pan.Heat+1)%4);
            if (!CookingGameplay.SetHeat(wok, nextHeat))
                Report("请检查锅内状态");
            else
            {
                CookingAudio.PlayIgnite(nextHeat);
                if (serving) Report($"已关火，还有 {CookingGameplay.AvailablePortionCount(wok)} 份");
            }
            Read();
        }

        internal void Report(string text)
        {
            messageUntil=Time.unscaledTime+3.2f;
            contents.text=text;
        }

        internal void Read()
        {
            var wok=Wok(n);
            if(!ReferenceEquals(mounted,wok))
            {
                mounted=wok;
                messageUntil=0;
            }
            bool monitored=wall.CanMonitor(n) && KitchenPower;
            if (wok==null || !CookingGameplay.TryGetPan(wok,out var pan))
            {
                hobs[n]?.Align(false);
                displayedBasket=null;
                toggle.gameObject.SetActive(false);
                Monitor(null,0);
                screen.text=monitored ? n==0?"K01  就绪":"K02  就绪" : "";
                hint.tooltipText="把锅拖到灶圈上，再下料、点火。";
                heat.text="关火";
                lamp.color=Color.clear;
                if(Time.unscaledTime>=messageUntil)contents.text="";
            }
            else
            {
                hobs[n]?.Align(pan.IsCovered);
                heat.text=levels[(int)pan.Heat];
                // The heater indicator breathes faster on the higher settings.
                int power=(int)pan.Heat;
                float pulse=.5f+.5f*Mathf.Sin(Time.unscaledTime*(1.6f+power)+n);
                bool firing=power>0 && KitchenPower && pan.IsOnStove;
                float warmth=Mathf.Clamp01(((float)pan.BodyTemperatureCelsius-45f)/115f);
                lamp.color=firing ? new Color(1f,.35f+.08f*power+.1f*pulse,.15f,.63f+.37f*pulse) :
                    new Color(1f,.32f,.09f,.85f*warmth);
                if(!firing && warmth>0)heat.text=power==0?"余热":levels[power]+"·余热";
                int tier = monitored ? (wall.Advanced(n) ? 2 : 1) : 0;
                var basket=CookingGameplay.Basket(wok);
                if (!ReferenceEquals(displayedBasket,basket))
                {
                    displayedBasket=basket;
                    selectedLayer=false;
                    showUpper=basket!=null;
                    lastTier=-1;
                }
                bool stacked=basket!=null;
                if(toggle.gameObject.activeSelf!=(stacked && monitored))toggle.gameObject.SetActive(stacked && monitored);
                hint.tooltipText=stacked?"点把手取笼，沿下锅边缘添水。":"点锅查看，拖动取锅。";
                if(!monitored)
                {
                    Monitor(null,0);
                    screen.text="";
                }
                else if (basket!=null && CookingGameplay.TryGetPan(basket,out var upper))
                {
                    var current=showUpper?upper:pan;
                    Monitor(current,tier);
                    string degree=tier>0 ? $"  {current.BodyTemperatureCelsius:0}°" : "";
                    header.text=(showUpper ? "【蒸笼】 / 下锅" : "蒸笼 / 【下锅】")+degree;
                    footer.text=Sensors.LowerPan(pan,tier>0)
                        +"\n"+(upper.IsCovered?"笼盖合上":"笼盖揭开");
                    summary="蒸笼 "+upper.IngredientCount+"/6  ·  下锅 "+pan.IngredientCount+"/6";
                    if(showUpper && upper.IngredientCount==0) screen.text=CookingGameplay.HasPendingServings(basket)?"待装盘":"空笼";
                }
                else Monitor(pan,tier);
                if (Time.unscaledTime>=messageUntil)
                    contents.text=CookingGameplay.HasPendingServings(wok) ? $"待装盘  {CookingGameplay.AvailablePortionCount(wok)} 份" :
                        monitored?summary:"";
            }
            // A newly installed hob has no canvas geometry until Unity has
            // rendered it. Only defer the diagnostic, not the drop handler.
            if (Time.frameCount!=createdFrame && movingParts.Count==0 &&
                checkedMounted!=(wok!=null) && dropSurface.gameObject.activeInHierarchy)
            {
                checkedMounted=wok!=null;
                RoomDrop.CheckSurface(n,dropSurface);
            }
        }
    }

    // A pot owns its native window and hidden inventory throughout its life.
    // A change of facing may hide the view, but must never destroy this window.
    private static readonly GameItem?[] inspected = new GameItem?[2];

    internal static bool CanReadPot(GameItem wok)
    {
        if (!ready) return false;
        for(int i=0;i<2;i++)
            if (ReferenceEquals(Wok(i),wok) || ReferenceEquals(CookingGameplay.Basket(Wok(i)),wok)) return wall.CanMonitor(i);
        return CookingGameplay.FindInstalledStove(wok)!=null;
    }

    internal static int MonitorTierForPan(GameItem wok)
    {
        if (!ready) return 0;
        for (int i = 0; i < 2; i++)
            if (ReferenceEquals(Wok(i), wok) || ReferenceEquals(CookingGameplay.Basket(Wok(i)),wok))
                return wall.CanMonitor(i) ? (wall.Advanced(i) ? 2 : 1) : 0;
        if (wall.Has(Fixture.Sensor1) || wall.Has(Fixture.Sensor2)) return 2;
        if (wall.Has(Fixture.Monitor)) return 1;
        return 0;
    }

    private static void CheckSheet()
    {
        for(int i=0;i<2;i++)
        {
            if (inspected[i] is not { } item) continue;
            if (item.contentWindow is not { } win || win.rectTransform==null || !win.IsVisible())
                inspected[i]=null;
            else if (!ReferenceEquals(Wok(i),item) && !ReferenceEquals(CookingGameplay.Basket(Wok(i)),item))
            {
                inspected[i]=null;
                win.Hide();
            }
        }
    }

    private static void CloseSheet()
    {
        for(int i=0;i<2;i++)
        {
            var win=inspected[i]?.contentWindow;
            inspected[i]=null;
            if (win?.rectTransform!=null && win.IsVisible()) win.Hide();
        }
    }

    private static void Details(int n,GameItem? selected)
    {
        if (Wok(n) is not { } wok || wok.contentWindow is not { } win)
        { ReportAt(n,"请先放锅"); return; }
        var target=selected!=null && ReferenceEquals(CookingGameplay.Basket(wok),selected) &&
            selected.contentWindow!=null && CookingGameplay.TryGetPan(selected,out _) ? selected : wok;
        if(inspected[n] is { } prior && !ReferenceEquals(prior,target) && prior.contentWindow is { } old && old.IsVisible())
            old.Hide();
        if(target.contentWindow?.IsVisible()!=true)CookingUi.Open(target);
        else target.contentWindow.ToFront(true);
        inspected[n]=target;
    }
}
#endif
