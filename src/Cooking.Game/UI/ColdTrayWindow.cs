#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace ProbablyStolenCooking.Integration;

// Receive a click only on the same visible fruit that was pressed. The drag
// handler cancels eligibleForClick as soon as the pointer starts moving a cell.
internal sealed class ColdFruitClick:MonoBehaviour,IPointerDownHandler,IPointerClickHandler
{
    internal Func<Action?>? Capture;
    private Action? apply;
    public void OnPointerDown(PointerEventData e)=>
        apply=e.button==PointerEventData.InputButton.Left?Capture?.Invoke():null;
    public void OnPointerClick(PointerEventData e)
    {
        var change=apply;
        apply=null;
        if(e.button==PointerEventData.InputButton.Left && e.eligibleForClick && !e.dragging &&
           e.pointerCurrentRaycast.gameObject==gameObject)change?.Invoke();
    }
    private void OnDisable()=>apply=null;
}

internal static partial class CookingUi
{
    internal static PixelWindow ColdWindow(GameItem item,CookingGameplay.ColdTray tray)
    {
        var view=new ColdView(item,tray);
        var window=MachineHelper.CreateMachineryWindow(true,
            MachineHelper.Panel("摆盘",view.Board,"cold_food",false),
            MachineHelper.Panel("调味",view.Dressing,"cold_sauce",false),
            MachineHelper.Panel("餐盘",view.Plate,"cold_plate",false));
        window.SetTitle(item.name);
        Attach(window,view);
        return window;
    }
    private sealed class ColdView:WindowView
    {
        internal readonly MachineryStack Board,Dressing,Plate;
        private readonly MachineryButton serve;
        private readonly CookingGameplay.ColdTray tray;
        private readonly Image[] cells=new Image[6], food=new Image[6];
        private readonly SlotBorder[] borders=new SlotBorder[6];
        private readonly bool[] occupied=new bool[6];
        private readonly CustomUITooltipTrigger[] hints=new CustomUITooltipTrigger[6];
        private GameItem? shown,dragging;
        private string last="",start="";
        private bool editable;
        private readonly MachineryText feedback=Small(" ",122,12,8);
        private float until;
        internal ColdView(GameItem owner,CookingGameplay.ColdTray model):base(owner)
        {
            tray=model;
            MachineryStack Cell(int n)
            {
                var cell=NativeSlot(tray.Cells[n]);
                if(n<6)
                {
                    var layer=cells[n]=Tile(cell.rectTransform,32,true);
                    layer.color=Color.clear;
                    food[n]=Tile(layer.rectTransform,26,false);
                    var edge=borders[n]=new SlotBorder(Tile(layer.rectTransform,32,false));
                    var action=layer.gameObject.AddComponent<KitchenCellDrag>();
                    action.SourceImage=food[n];
                    action.SourceIdentity=()=>shown;
                    hints[n]=layer.gameObject.AddComponent<CustomUITooltipTrigger>();
                    layer.gameObject.AddComponent<ColdFruitClick>().Capture=()=>PressFruit(n);
                    action.CanStart=()=>editable && occupied[n] && Window.IsVisible();
                    action.Started=()=>{dragging=shown;start=last;};
                    action.BindGridMove(hit=>Move(n,hit));
                    action.Highlight=on=>edge.Hover(on && occupied[n]);
                    action.HoverTarget=hit=>Preview(n,hit);
                    layer.gameObject.SetActive(false);
                }
                return cell;
            }
            Board=Stack(true,1,Stack(false,1,Cell(0),Cell(1),Cell(2)),Stack(false,1,Cell(3),Cell(4),Cell(5)),feedback);
            Dressing=Cell(6);
            serve=new MachineryButton("装盘",()=>{
                string error=tray.Serve();
                until=error==""?0:Time.unscaledTime+2;
                UpdateText(feedback,error==""?" ":Compact(error,15));
                Refresh();
            },40,18).SetFillWidth(false);
            Plate=Stack(true,3,Cell(7),serve);
        }
        private static Image Tile(RectTransform parent,int size,bool intercept)
        {
            var r=(RectTransform)new GameObject("ColdPiece",typeof(RectTransform)).transform;
            r.SetParent(parent,false);
            r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);
            r.anchoredPosition=Vector2.zero;
            r.sizeDelta=new Vector2(size,size);
            var image=r.gameObject.AddComponent<Image>();
            image.raycastTarget=intercept;
            return image;
        }
        private Action? PressFruit(int n)
        {
            var item=shown;
            var stamp=last;
            if(item==null||!editable||!Window.IsVisible()||!DoughCapture.HandFree)return null;
            return ()=>
            {
                if(!editable||!Window.IsVisible()||!DoughCapture.HandFree||!ReferenceEquals(item,shown)||
                    CookingGameplay.OvernightLedger(item)!=stamp)return;
                if(CookingGameplay.DressFruit(Item,tray,item,n))Refresh();
            };
        }

        private void Preview(int from,Transform? hit)
        {
            bool active=hit!=null && editable && ReferenceEquals(dragging,shown) && last==start;
            for(int i=0;i<cells.Length;i++)
            {
                // Occupied cold slots can exchange places. A grill instead
                // requires the destination to be empty.
                var color=RenderHandler.BackgroundColor.None;
                if(active && i==from)color=RenderHandler.BackgroundColor.Blue;
                else if(active && hit!.IsChildOf(cells[i].rectTransform))color=RenderHandler.BackgroundColor.Green;
                borders[i].Preview(color);
            }
        }

        private void Move(int from,Transform hit)
        {
            var source=dragging;
            dragging=null;
            if(source==null||!editable||!Window.IsVisible()||!hit.IsChildOf(Window.rectTransform)||
               !ReferenceEquals(shown,source)||CookingGameplay.OvernightLedger(source)!=start)return;
            for(int i=0;i<cells.Length;i++)
            {
                if(i==from||!hit.IsChildOf(cells[i].rectTransform))continue;
                if(CookingGameplay.MoveCold(Item,tray,source,from,i))Refresh();
                break;
            }
        }
        internal override void Refresh()
        {
            var current=tray.HasPlate&&tray.ClearBoard?tray.Cells[7].childItem:null;
            var ledger=current==null?"":CookingGameplay.OvernightLedger(current);
            if(!ReferenceEquals(current,shown)||ledger!=last)
            {
                shown=current;
                last=ledger;
                var dish=current==null?null:CookingGameplay.LayoutOnTray(current);
                var codes=dish?.ColdArtwork;
                editable=codes!=null;
                for(int i=0;i<6;i++)
                {
                    occupied[i]=codes!=null && !string.IsNullOrEmpty(codes[i]);
                    cells[i].gameObject.SetActive(editable);
                    if(codes==null)continue;
                    hints[i].tooltipText=Pan.CanShapeFruit(dish!,i)
                        ? codes[i][0]=='b'?"点一下还原整果 · 拖动换位":"点一下留皮做舟 · 拖动换位"
                        :string.IsNullOrEmpty(codes[i])?"":dish!.ColdLayout![i];
                    var icon=CookingGameplay.ServingArtwork.ColdPreview(CustomUIManager.Instance,codes[i],out var ink);
                    food[i].sprite=icon;
                    food[i].color=ink;
                    food[i].enabled=icon!=null;
                }
            }
            var label=tray.HasPlate?"补味":"装盘";
            if(serve.text!=label)serve.SetText(label);
            string? reason=tray.Ready?null:!tray.HasPlate && tray.Cells[7].childItem==null?"放入空盘":
                tray.HasPlate && !tray.ClearBoard?"先移走食材":
                !tray.HasPlate && tray.ClearBoard?"放入食材":
                tray.HasPlate && tray.Cells[6].childItem==null?"放入调料":"暂时无法装盘";
            Command(serve,reason,tray.HasPlate?"加入调料。用勺拌匀后定型。":"装盘后可拖动食材换位。");
            if(Time.unscaledTime>=until)UpdateText(feedback,!tray.HasPlate?" ":
                !tray.ClearBoard?"先收回空盘":editable?"拖动换位":"拌匀已定型");
        }
    }
}
#endif
