#if COOKING_WALL
using TMPro;
using Bake=ProbablyStolenCooking.Integration.CookingGameplay.Oven;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    internal static bool OvenInstalled => wall.Has(Fixture.Oven);
    internal static bool CanUseOven => ready && InKitchen && OvenInstalled && movingParts.Count==0 &&
        ReferenceEquals(owner,PlayerStore.Instance) && !Dragging && root!=null && !FridgeObscured() &&
        Application.isFocused && !KitchenInput.Covered;
    private static OvenPanel? ovenPanel;

    private static void BuildOvenControls(GameObject door)
    {
        DropZones[door]=(-1,Target.Oven);
        ovenPanel=new OvenPanel(door);
        RefreshOvenControls();
    }

    private static void RefreshOvenControls()
    {
        if (OvenInstalled) ovenPanel?.Refresh();
    }

    private static void ToggleOvenDoor()
    {
        if(!CanUseOven)return;
        if(Bake.Open && Bake.BathWater>0 && Bake.Food!=null && ovenPanel?.AtEdge()==true)
        {
            var issue=Bake.ToggleBath();
            OvenNotice(issue==""?Bake.BathInfo:issue);
        }
        else OvenNotice(Bake.Door());
    }

    private static void OvenNotice(string message)
    {
        ovenPanel?.Notice(message);
        nextRead=0;
    }

    private static void OvenDrop(GameItemElement item)
    {
        if (!CanUseOven || item.IsDestroyed()) return;
        if (item.parentInventory is not { } grid || !grid.childItems.Contains(item) ||
            grid.IsRemoveLocked() || ItemPinHelper.IsPinned(item) || !GeneralHelper.IsItemEffectivelyOwned(item)
            || item.unitCount<1 || !item.MayRemove() || item.MaxNumRemove()<1)
        {
            OvenNotice("只能使用可取出的自有物品");
            return;
        }
        if (item.identifier==CookingGameplay.PlateId) ovenPanel?.Serve(item);
        else if(item.IsTag(WaterHelper.LIQUID_CONTAINER_TAG))
        {
            if(RoomDrop.Resolve(KitchenInput.Position,item)?.Target!=Target.Oven)return;
            if(ovenPanel?.AtEdge()!=true){OvenNotice("水瓶请拖到烤盘边");return;}
            string preview=Bake.PreviewBath(item);
            string issue=Bake.TransferBath(item);
            OvenNotice(issue==""?preview:issue);
        }
        else
        {
            string result=Bake.Load(item);
            if(result=="" && item.identifier=="energy_credit")result=Bake.CellText;
            OvenNotice(result);
        }
    }

    // The readouts belong to the door and control strip, not a floating menu.
    private sealed class OvenPanel
    {
        private static readonly Color32 Screen=new(30,32,38,245), Ink=new(242,224,172,255),
            Warm=new(245,179,108,255), Cool=new(154,211,195,255), Key=new(92,86,89,255);
        private static readonly WallRect Site=RoomGeometry.OvenBlank;
        private readonly TMP_Text state, food, detail, help, power, count, degrees, seconds;
        private readonly Slider temp, timer;
        private readonly HeatGauge heat;
        private readonly CustomUITooltipTrigger hint,turnHint;
        private readonly Image run,portionKey,plateKey,turn;
        private readonly TMP_Text serve;
        private readonly RectTransform doorRect;
        internal bool HighlightEdge {get;private set;}
        private int portions=1;
        private string notice="";
        private float until, nextPoll;

        internal OvenPanel(GameObject door)
        {
            doorRect=door.GetComponent<RectTransform>();
            hint=door.AddComponent<CustomUITooltipTrigger>();
            // Operate directly on the food, leaving the outer edge as the door.
            turn=Art("_ovenTurn",Site.X+39,Site.Y+53,146,47,()=>
            {
                if(CanUseOven&&Bake.Open&&Bake.Food!=null)
                {
                    var error=Bake.Flip();
                    OvenNotice(error==""?"已翻面":error);
                }
            });
            DropZones[turn.gameObject]=(-1,Target.Oven);
            turnHint=turn.gameObject.AddComponent<CustomUITooltipTrigger>();
            state=TextAt(new WallRect(11,9,202,19),17,Cool);
            food=TextAt(new WallRect(11,28,202,19),16,Ink);
            detail=TextAt(new WallRect(11,108,202,17),15,Ink);
            heat=new HeatGauge(detail.rectTransform,2,2,198,13);
            help=TextAt(new WallRect(11,125,202,18),16,Cool);
            temp=Track(OvenDials.Heat,17,Warm,out degrees,tick=>
                Bake.Set(OvenDials.Temperature(tick),Bake.Seconds));
            timer=Track(OvenDials.Time,59,Cool,out seconds,tick=>
                Bake.Set(Bake.Target,OvenDials.Seconds(tick)));
            run=KeyAt(OvenDials.Power,out power,()=>
                OvenNotice(Bake.Running ? Bake.Stop() : Bake.Start()));
            portionKey=KeyAt(OvenDials.Portions,out count,()=>
            {
                portions=OvenDials.Next(portions,Bake.Pending);
                Refresh(true);
            });
            plateKey=KeyAt(OvenDials.Plate,out serve,()=>Serve(null));
            serve.text="端盘";
        }

        internal bool AtEdge()
        {
            if(doorRect==null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                doorRect,KitchenInput.Position,null,out var point))return false;
            var rect=doorRect.rect;
            return rect.Contains(point)&&OvenShelf.OnEdge(point.x-rect.xMin+8,rect.yMax-point.y+8);
        }

        internal void Serve(GameItem? plate)
        {
            if (!CanUseOven)return;
            string result=Bake.Unload(portions,plate);
            if(result==""&&!Bake.Loaded)portions=1;
            OvenNotice(result);
        }
        internal void Notice(string message)
        {
            notice=message;
            until=Time.unscaledTime+3f;

            Refresh(true);
        }

        private static TMP_Text TextAt(WallRect r,int pixels,Color32 color)
        {
            var label=Label("",Site.X+r.X,Site.Y+r.Y,r.W,r.H,pixels);
            label.color=color;
            label.enableWordWrapping=false;
            label.enableAutoSizing=true;
            label.fontSizeMin=12;
            label.fontSizeMax=pixels;
            label.overflowMode=TextOverflowModes.Ellipsis;
            return label;
        }

        private static Image Panel(WallRect r,Color32 color,Action? click=null)
        {
            var img=Art("_ovenPanel",Site.X+r.X,Site.Y+r.Y,r.W,r.H,click);
            img.color=color;
            return img;
        }

        private static Image KeyAt(WallRect r,out TMP_Text text,Action action)
        {
            var key=Panel(r,Key,()=>{ if(CanUseOven) action(); });
            key.sprite=CookingArt.Sprite("key");
            if(key.sprite!=null)key.color=new Color32(156,151,157,255);
            text=TextAt(r,19,Ink);
            return key;
        }

        private static Slider Track(WallRect r,int ticks,Color32 tint,out TMP_Text text,Func<int,string> set)
        {
            var plate=Panel(r,Screen);
            plate.raycastTarget=true;
            bool thermal=r.Y==OvenDials.Heat.Y;
            plate.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText=
                thermal?"温度 · 滑动设定 80–250°C":"时间 · 滑动设定 5 秒至 5 分钟";
            var groove=Box("track",plate.transform,7,25,r.W-14,5);
            var line=groove.gameObject.AddComponent<Image>();
            line.color=Key;
            line.raycastTarget=false;
            var handle=Box("slider",groove,0,0,12,10);
            handle.pivot=new Vector2(.5f,.5f);
            var knob=handle.gameObject.AddComponent<Image>();
            knob.color=tint;
            knob.raycastTarget=false;
            var slider=plate.gameObject.AddComponent<OvenSlider>();
            slider.navigation=new Navigation {mode=Navigation.Mode.None};
            slider.targetGraphic=knob;
            slider.wholeNumbers=true;
            slider.maxValue=ticks;
            slider.handleRect=handle;
            slider.onValueChanged.AddListener(value=>
            {
                if (CanUseOven && !Bake.Running) OvenNotice(set((int)value));
            });
            text=TextAt(new WallRect(r.X,r.Y,r.W,21),18,tint);
            return slider;
        }

        // Keep both the batch size and the safety warning before any overflow.
        private static string FoodTitle(string name,string amount,string warning)
        {
            string title=name+amount;
            if(title.Length>12 && amount.Length>0)title=amount.TrimStart()+" "+name;
            if(warning.Length==0)return title;
            return title.Length+warning.Length<=12 ? title+" · "+warning :
                warning+amount+" · "+name;
        }

        internal void Refresh(bool force=false)
        {
            if (state==null) return;
            // The tiny tray edge is a real target. Highlight and release it
            // on the pointer frame, without rebuilding every readout each frame.
            bool waiting=!force && Time.unscaledTime<nextPoll;
            var drag=ItemMouseDragHandler.current;
            bool carrying=drag?.IsDraggingItem==true;
            if(waiting && !HighlightEdge && !carrying)return;
            var held=carrying && Bake.Open ? drag!.GetCurrentItem() as GameItemElement : null;
            bool edge=held!=null && !held.IsDestroyed() && held.IsTag(WaterHelper.LIQUID_CONTAINER_TAG) &&
                AtEdge() && !KitchenInput.Covered && !FridgeObscured() &&
                RoomDrop.Resolve(KitchenInput.Position,held)?.Target==Target.Oven;
            if(waiting && edge==HighlightEdge)return;
            nextPoll=Time.unscaledTime+.2f;
            bool running=Bake.Running;
            int remaining=Bake.Remaining, duration=Bake.Seconds;
            int pending=Bake.Pending;
            bool loaded=Bake.Loaded, open=Bake.Open;
            temp.interactable=timer.interactable=!running && pending==0;
            temp.SetValueWithoutNotify((Bake.Target-80)/10f);
            timer.SetValueWithoutNotify((duration-5)/5f);
            degrees.text=$"{Bake.Target}°C";
            seconds.text=$"{duration/60:00}:{duration%60:00}";
            run.color=running ? new Color32(210,134,93,255) : new Color32(100,184,165,255);
            power.text=running ? "暂停" : Bake.Done ? "再烤一轮" : remaining>0 && remaining<duration ? "续烤" : "启动";
            count.text=pending>0 ? $"余{pending}盘" : $"{portions}份";
            bool canRun=loaded && !open && pending==0;
            bool canServe=loaded && open && !running;
            turn.gameObject.SetActive(canServe && pending==0);
            run.gameObject.SetActive(canRun);
            power.gameObject.SetActive(canRun);
            plateKey.gameObject.SetActive(canServe);
            serve.gameObject.SetActive(canServe);
            portionKey.gameObject.SetActive(canServe);
            portionKey.raycastTarget=canServe&&pending==0;
            count.gameObject.SetActive(canServe);
            state.text=pending>0 ? (open ? "待装盘" : $"待装盘 · 余{pending}盘") : loaded ? $"{Bake.Status}  {Bake.Heat:0}°C  {remaining/60:00}:{remaining%60:00}" :
                $"{Bake.Status}  {Bake.Heat:0}°C";
            string preview=canServe?Bake.SplitPreview(portions):"";
            food.text="";
            var batch=Bake.Batch;
            string caution="";
            detail.text="";
            if(loaded)
            {
                heat.Show(batch);
                if(batch.Filled && batch.Center<100)caution="馅心未熟";
                if(batch.Broken)caution+=(caution.Length>0?" · ":"")+"外皮已裂";
                string readout=$"表面熟度 {Math.Floor(batch.Surface)}%  焦度 {Math.Floor(batch.Brown)}%";
                if(batch.Filled)readout+=$"\n最生馅心 {Math.Floor(batch.Center)}%  焦度 {Math.Floor(batch.CoreChar)}%";
                string amount=Bake.Size;
                food.text=FoodTitle(Bake.Name,amount,canServe?caution:"");
                if(Bake.Faces is {} face)
                {
                    static string Coat(ProbablyStolenCooking.Core.GrillFace side)=>side.Wet>0?"湿酱":side.Glazed?"干酱":"未刷";
                    readout+=$"\n朝上 {Coat(face.A)} · 朝下 {Coat(face.B)}";
                }
                hint.tooltipText=Bake.Name+amount+"\n"+readout+(caution.Length>0?"\n"+caution:"")+
                    (preview.Length>0?"\n"+preview:"");
                if(canServe&&pending==0)hint.tooltipText+="\n点烤料翻面 · 拖酱刷刷面 · 点门边关门";
            }
            else
            {
                heat.Hide();
                hint.tooltipText=open?"拖入面坯或固体食材。":"点击开门。";
            }
            string cell=Bake.CellText;
            if(Bake.BathWater>0)
                hint.tooltipText+="\n"+Bake.BathInfo+(canServe&&pending==0?" · 点盘边升降":"")+" · 空瓶拖盘边取水";
            else if(canServe&&pending==0)hint.tooltipText+="\n水瓶拖至外盘边缘可水浴";
            HighlightEdge=edge;
            if(edge)food.text=Bake.PreviewBath(held!);
            hint.tooltipText+="\n"+cell+" · 停机后拖电池替换";
            turnHint.tooltipText=hint.tooltipText;
            bool alert=until>Time.unscaledTime && !string.IsNullOrEmpty(notice);
            food.color=canServe&&caution.Length>0?Warm:Ink;
            help.color=alert || !canServe&&caution.Length>0 ? Warm : Cool;
            help.text=alert ? notice : canServe ? preview : pending>0 ? "开门取餐" :
                loaded && !open && Bake.Status=="断电" ? "换电后续烤" :
                caution.Length>0 ? caution : loaded && !open && Bake.Done ? "到时 · 开门取餐" : cell;
        }
    }
}
#endif
