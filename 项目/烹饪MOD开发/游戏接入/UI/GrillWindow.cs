#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static Sprite? GrillArt(string name)
    {
        foreach(var pair in PantryFoods)
            if(pair.Value.Name==name)
            {
                var sprites=ModLoader.Mods.Find(m=>m.Manifest.ID==ModEntry.Id)?.Sprites;
                if(sprites!=null && (sprites.TryGetValue(pair.Key+"_large",out var icon) ||
                    sprites.TryGetValue(pair.Key,out icon)))return icon;
                break;
            }
        return null;
    }
}

internal static partial class CookingUi
{
    internal static PixelWindow CreateGrillWindow(GameItem item,CookingGameplay.GrillMachine m)
    {
        var view=new GrillView(item,m);
        var window=MachineHelper.CreateMachineryWindow(true,MachineHelper.PowerPanel(m.Battery),
            MachineHelper.Panel("烤位",view.Rack,"grill_rack",false),
            MachineHelper.Panel("蘸酱",view.Sauce,"grill_sauce",false));
        window.SetTitle(item.name);
        Attach(window,view);
        var driver=window.rectTransform.GetComponent<CookingWindowRefresh>();
        if(driver!=null)driver.Changed=()=>window.IsVisible() && view.Animating;
        return window;
    }

    private sealed class GrillView : WindowView
    {
        private readonly CookingGameplay.GrillMachine m;
        private readonly GrillSpot[] spots=new GrillSpot[4];
        private readonly MachineryText temp=Small(" ",62,14,8),notice=Small(" ",167,12,8);
        private readonly MachinerySlider power;
        internal readonly MachineryStack Rack,Sauce;
        private float noticeUntil,animateUntil;
        internal bool Animating=>Time.unscaledTime<animateUntil;
        private void Turn(int index)
        {
            bool occupied=m.Loaded(index);
            string result=m.Flip(index);
            if(result=="" && occupied && m.Loaded(index))
            {
                spots[index].BeginTurn();
                animateUntil=Time.unscaledTime+.34f;
            }
            Report(result);
        }
        private void PreviewMove(int from,Transform? front)
        {
            foreach(var spot in spots)
            {
                var color=RenderHandler.BackgroundColor.None;
                if(front!=null && spot.Index==from)color=RenderHandler.BackgroundColor.Blue;
                else if(front!=null && spot.Contains(front))
                    color=spot.Index<0 || m.Loaded(spot.Index)?
                        RenderHandler.BackgroundColor.Red:RenderHandler.BackgroundColor.Green;
                spot.Edge.Preview(color);
            }
        }
        private void Move(int from,Transform front)
        {
            if(!Window.IsVisible() || !front.IsChildOf(Window.rectTransform) ||
                Item is GameItemElement owner && owner.IsDestroyed() || !m.Loaded(from))return;
            for(int to=0;to<3;to++)
            {
                if(to==from || !spots[to].Contains(front))continue;
                Report(m.Move(from,to));
                return;
            }
        }
        internal GrillView(GameItem owner,CookingGameplay.GrillMachine machine):base(owner)
        {
            m=machine;
            var row=Stack(false,4);
            for(int i=0;i<3;i++)
            {
                spots[i]=new GrillSpot(this,i);
                row.Add(spots[i].Column);
            }
            spots[3]=new GrillSpot(this,-1);
            power=new MachinerySlider(0,98).SetFillWidth(false).SetWidth(98).SetRange(0,3,1);
            power.description="关火 / 小火 / 中火 / 大火。三处烤位共用电池和炉温。";
            power.onChanged+=x=>Report(m.SetHeat((int)Math.Round(x)));
            Rack=Stack(true,3,row,Stack(false,7,temp,power),notice);
            Sauce=spots[3].Column;
        }

        internal bool PreviewThread(GameItemElement plate,Transform front)
        {
            if(!Window.IsVisible() || !front.IsChildOf(Window.rectTransform))return false;
            foreach(var spot in spots)
                if(spot.Index>=0 && spot.Contains(front) && m.Skewered(spot.Index))
                    return CookingGameplay.PreviewSkewer(Item,plate,m.ThreadCount(spot.Index));
            return false;
        }
        internal Action? DropAt(GameItemElement held,Transform front)
        {
            if(!Window.IsVisible() || !front.IsChildOf(Window.rectTransform))return null;
            foreach(var spot in spots)
            {
                if(!spot.Contains(front))continue;
                var origin=held.parentInventory;
                bool threaded=spot.Index>=0 && m.Skewered(spot.Index);
                return ()=>{
                    if(held==null || held.IsDestroyed() || !ReferenceEquals(origin,held.parentInventory) ||
                        !Window.IsVisible() || Item is GameItemElement owner && owner.IsDestroyed())return;
                    if(CookingGameplay.IsFinishedFood(held) &&
                        (!KitchenDropTargets.CanTake(held) || KitchenDropTargets.Pinned(Item) ||
                         !GeneralHelper.IsItemEffectivelyOwned(Item) || (spot.Index>=0 && m.Skewered(spot.Index)!=threaded) ||
                         FrontAt(held,KitchenInput.Position) is not { } now || !spot.Contains(now)))return;
                    Report(m.Drop(spot.Index,held));
                };
            }
            return null;
        }
        private void Report(string result)
        {
            noticeUntil=Time.unscaledTime+2;
            UpdateText(notice,string.IsNullOrEmpty(result)?" ":Compact(result,20));
            Refresh();
        }
        internal override void Refresh()
        {
            foreach(var spot in spots)spot.Refresh(m);
            if(power.GetInt()!=m.Heat)power.SetInt(m.Heat,false);
            UpdateText(temp,$"{HeatNames[m.Heat]} {Temperature(m.Temperature)}");
            if(Time.unscaledTime>=noticeUntil)UpdateText(notice,Compact(m.Error??" ",20));
        }
        private sealed class GrillSpot
        {
            internal readonly int Index;
            internal readonly MachineryButton Target;
            internal readonly SlotBorder Edge;
            internal readonly MachineryStack Column;
            private readonly MachineryText label=Small(" ",53,12,8);
            internal bool Contains(Transform front)=>front.IsChildOf(Column.rectTransform);
            private readonly Image layer,inside;
            private readonly HeatGauge? top,bottom;
            private readonly Image[] sauceMarks=new Image[2];
            private string last="";
            private Color tint=Color.white;
            private float turning=-1;
            private readonly Image[] glaze;
            private readonly Image? underside;
            // Pixel strokes are children of the actual food, never separate drag targets.
            private static Image Mark(RectTransform parent,int x,int y,int width,int height)
            {
                var r=(RectTransform)new GameObject("GrillMark",typeof(RectTransform)).transform;
                r.SetParent(parent,false);
                r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);
                r.anchoredPosition=new Vector2(x,y);
                r.sizeDelta=new Vector2(width,height);
                var image=r.gameObject.AddComponent<Image>();
                image.raycastTarget=false;
                image.enabled=false;
                image.color=new Color32(198,79,29,255);
                return image;
            }
            private bool lastDetailed;
            private Image? gleam;
            private readonly Piece?[] pieces=new Piece?[4];
            internal void BeginTurn()=>turning=Time.unscaledTime;
            private sealed class Piece
            {
                private readonly Image upper,lower,upperSauce,lowerSauce;
                internal Piece(RectTransform parent)
                {
                    upper=Mark(parent,0,0,19,9);
                    lower=Mark(upper.rectTransform,0,0,19,9);
                    // The top image provides the dark centre seam. Clip the second
                    // copy to the bottom four rows, keeping native pixel density.
                    lower.type=Image.Type.Filled;
                    lower.fillMethod=Image.FillMethod.Vertical;
                    lower.fillOrigin=(int)Image.OriginVertical.Bottom;
                    lower.fillAmount=4f/9f;
                    upperSauce=Mark(upper.rectTransform,0,2,13,3);
                    lowerSauce=Mark(upper.rectTransform,0,-2,13,3);
                    upperSauce.color=lowerSauce.color=Color.white;
                }
                internal void Hide()
                {
                    if(upper.gameObject.activeSelf)upper.gameObject.SetActive(false);
                }
                internal void Show(CookingGameplay.GrillMachine machine,int index,int n,int count,
                    Sprite shape,Sprite wet,Sprite dry)
                {
                    if(!upper.gameObject.activeSelf)upper.gameObject.SetActive(true);
                    upper.rectTransform.anchoredPosition=new Vector2(n%2==0?-1:1,5+(count-1)*9/2-9*n);
                    upper.enabled=lower.enabled=true;
                    upper.sprite=lower.sprite=shape;
                    string kind=machine.PieceKind(index,n);
                    Color raw=kind switch
                    {
                        "蔬菜"=>new Color32(174,221,111,255),
                        "水果"=>new Color32(242,172,228,255),
                        "肉"=>new Color32(255,124,124,255),
                        _=>new Color32(249,218,145,255)
                    };
                    Color roasted=kind switch
                    {
                        "蔬菜"=>new Color32(174,183,73,255),
                        "水果"=>new Color32(255,159,82,255),
                        _=>new Color32(255,182,100,255)
                    };
                    void Paint(bool down,Image face,Image sauce)
                    {
                        var side=machine.ReadFace(index,n,down);
                        // Keep underdone flesh distinct even at 94 percent, and
                        // preserve the burnt edge when a glaze crosses the centre.
                        Color done=Color.Lerp(raw,roasted,side.Cook<95?
                            .27f*Mathf.Clamp01((float)side.Cook/95):.8f);
                        face.color=Color.Lerp(done,new Color32(74,53,52,255),side.Char>=25?
                            1f:.45f*Mathf.Clamp01((float)side.Char/25));
                        sauce.enabled=side.Wet>0 || side.Glazed;
                        if(sauce.enabled)sauce.sprite=side.Wet>0?wet:dry;
                    }
                    Paint(false,upper,upperSauce);
                    Paint(true,lower,lowerSauce);
                }
            }

            private static string Warning(string label,GrillOverview side)
            {
                string text="";
                if(side.Cook<95)text=$"第 {side.Least} 块还生";
                if(side.Char>=25)text+=(text==""?"":"，")+$"第 {side.Darkest} 块已焦";
                if(side.Glazed)text+=(text==""?"":"，")+(side.Wet?"酱汁未干":"酱汁已干");
                return text==""?"":"\n"+label+"："+text+"。";
            }
            internal GrillSpot(GrillView host,int index)
            {
                Index=index;
                KitchenCellDrag? drag=null;
                Target=new MachineryButton(" ",()=>{
                    if(index>=0 && DoughCapture.HandFree && drag?.SuppressClick!=true)host.Turn(index);
                },53,53).SetFillWidth(false);
                Image Art(int x,int y,int w,int h)
                {
                    var node=TreeNodeRender.Instantiate().SetParent(Target.handler);
                    MachineryStyle.Place(node,x,y,w,h);
                    var image=node.image;
                    image.type=Image.Type.Simple;
                    image.color=Color.white;
                    image.preserveAspect=true;
                    image.raycastTarget=false;
                    return image;
                }
                layer=Art(0,0,53,53);
                layer.sprite=CookingArt.Sprite(index<0?"grill_sauce":"grill_slot");
                inside=index<0?Art(9,10,35,32):Art(0,0,53,53);
                inside.enabled=false;
                inside.rectTransform.pivot=new Vector2(.5f,.5f);
                inside.rectTransform.anchoredPosition=new Vector2(26.5f,-26.5f);
                glaze=index<0?Array.Empty<Image>():new[]{
                    Mark(inside.rectTransform,-2,3,10,2),Mark(inside.rectTransform,0,1,9,2),
                    Mark(inside.rectTransform,2,-3,10,2),Mark(inside.rectTransform,-4,4,4,1)};
                if(index>=0)underside=Mark(layer.rectTransform,0,-22,10,2);
                Column=Stack(true,1,Target,label);
                var column=Column.rectTransform;
                var hot=Mark(column,0,0,53,index>=0?90:66);
                hot.rectTransform.anchorMin=hot.rectTransform.anchorMax=hot.rectTransform.pivot=new Vector2(0,1);
                hot.rectTransform.SetAsFirstSibling();
                hot.enabled=true;
                hot.raycastTarget=true;
                hot.color=Color.clear;
                drag=column.gameObject.AddComponent<KitchenCellDrag>();
                var frame=Art(0,0,53,53);
                frame.preserveAspect=false;
                Edge=new SlotBorder(frame);
                drag.Highlight=Edge.Hover;
                if(index>=0)
                {
                    drag.CanStart=()=>host.Window.IsVisible() && host.m.Loaded(index);
                    drag.SourceIdentity=()=>host.m.PlaceIdentity(index);
                    drag.SourceImage=inside;
                    // A dressed skewer is drawn from several layers; the
                    // stock kitchen sprite keeps the food visible in transit.
                    drag.CompositeSprite=()=>lastDetailed?CookingArt.Sprite("grill_skewer"):null;
                    drag.HoverTarget=front=>host.PreviewMove(index,front);
                    drag.BindGridMove(front=>host.Move(index,front));
                    drag.WireButton(Target);
                    HeatGauge Side(string side)
                    {
                        var track=Small(side,53,11,8);
                        Column.Add(track);
                        var mark=Mark(track.rectTransform,0,0,9,2);
                        mark.rectTransform.anchorMin=mark.rectTransform.anchorMax=mark.rectTransform.pivot=new Vector2(0,0);
                        sauceMarks[side=="上"?0:1]=mark;
                        return new HeatGauge(track.rectTransform,11,2,42,7);
                    }
                    top=Side("上");bottom=Side("下");
                }
            }
            internal void Refresh(CookingGameplay.GrillMachine m)
            {
                string name=m.Name(Index);
                bool loaded=m.Loaded(Index);
                bool stick=m.Skewered(Index);
                var up=m.Overview(Index,false);
                var down=m.Overview(Index,true);
                bool bare=stick && up.Count==0;
                if(layer.sprite==null)layer.sprite=CookingArt.Sprite(Index<0?"grill_sauce":"grill_slot");
                string tip=Index<0?"拖入调料，再将干净的酱刷拖到这里蘸取。":
                    bare?"把食物拖到签上，点击取回空签。":loaded?
                    "点烤网翻面，拖到空位挪动，湿刷上酱，空盘取餐。"+(stick?
                        "从签尖往下数。"+Warning("朝上",up)+Warning("贴炉",down):
                        "上为朝天面，下为贴炉面。"+(down.Glazed?"下侧已刷酱。":"")):"拖入一份食材或先架上烤签。";
                tip=loaded?name+"\n"+tip:tip;
                if(Target.description!=tip)Target.SetDescription(tip);
                UpdateText(label,loaded?Compact(name,6):Index<0?"酱料":" ");
                inside.enabled=loaded;
                if(Index<0)
                {
                    inside.preserveAspect=false;
                    inside.color=new Color32(148,70,44,255);
                    return;
                }
                void SauceMark(int pos,GrillOverview face)
                {
                    var mark=sauceMarks[pos];
                    mark.enabled=face.Glazed;
                    if(!face.Glazed)return;
                    mark.sprite=CookingArt.Sprite(face.Wet?"grill_wet":"grill_dry");
                    mark.color=Color.white;
                }
                SauceMark(0,up);SauceMark(1,down);
                if(!loaded || bare){top!.Hide();bottom!.Hide();}
                else
                {
                    top!.ShowGrill(up.Cook,up.Char);
                    bottom!.ShowGrill(down.Cook,down.Char);
                }
                float strength=Mathf.Clamp01((float)(m.Temperature-50)/180f);
                layer.color=Color.Lerp(Color.white,new Color(1f,.65f,.47f),strength);
                Sprite? rod=null;
                int shown=0;
                if(stick && !bare && ModLoader.Mods.Find(entry=>entry.Manifest.ID==ModEntry.Id)?.Sprites is {} art &&
                    art.TryGetValue("cooking_skewer",out var stem) && stem!=null &&
                    art.TryGetValue("cooking_wall_grill_piece",out var shape) && shape!=null &&
                    art.TryGetValue("cooking_wall_grill_wet",out var wet) && wet!=null &&
                    art.TryGetValue("cooking_wall_grill_dry",out var dry) && dry!=null)
                {
                    rod=stem;
                    if(gleam==null)
                    {
                        gleam=Mark(inside.rectTransform,0,6,1,35);
                        gleam.color=new Color32(236,216,164,255);
                    }
                    shown=up.Count;
                    for(int n=0;n<shown;n++)
                        (pieces[n]??=new Piece(inside.rectTransform)).Show(m,Index,n,shown,shape,wet,dry);
                }
                for(int n=shown;n<pieces.Length;n++)pieces[n]?.Hide();
                bool detailed=shown>0;
                if(gleam!=null)gleam.enabled=detailed;
                bool coated=!detailed && loaded && !bare && up.Glazed;
                underside!.enabled=!detailed && loaded && !bare && down.Glazed;
                for(int i=0;i<glaze.Length;i++)
                {
                    glaze[i].enabled=coated;
                    if(coated)glaze[i].color=i==3?new Color32(255,207,117,255):
                        up.Char>25?new Color32(115,50,27,255):new Color32(198,79,29,255);
                }
                if(!loaded)
                {
                    turning=-1;last="";inside.rectTransform.localScale=Vector3.one;
                    inside.rectTransform.anchoredPosition=new Vector2(26.5f,-26.5f);
                    return;
                }
                float phase=Mathf.Clamp01((Time.unscaledTime-turning)/.30f);
                float arc=phase>=1?0:Mathf.Sin(Mathf.PI*phase);
                inside.rectTransform.localScale=new Vector3(1f,1f-.9f*arc,1f);
                inside.rectTransform.anchoredPosition=new Vector2(26.5f,-26.5f+Mathf.Round(5f*arc));
                if(last!=name || inside.sprite==null || lastDetailed!=detailed)
                {
                    lastDetailed=detailed;
                    string key=bare?"cooking_skewer":stick?"cooking_wall_grill_skewer":"cooking_wall_grill_meat";
                    string tags=m.FoodId(Index)??"";
                    var icon=stick?rod:CookingGameplay.GrillArt(name);
                    int size=stick || icon==null?53:33;
                    inside.rectTransform.sizeDelta=new Vector2(size,size);

                    if(icon==null)ModLoader.Mods.Find(entry=>entry.Manifest.ID==ModEntry.Id)?.Sprites.TryGetValue(key,out icon);
                    inside.sprite=icon;
                    tint=size==33||bare||tags.Contains("肉")?Color.white:
                        tags.Contains("菜")||tags.Contains("蔬")?new Color(.55f,1f,.52f):
                        tags.Contains("水果")?new Color(.83f,.78f,1f):Color.white;
                    last=name;
                }
                if(detailed){inside.color=Color.white;return;}
                float cook=Mathf.Clamp01((float)up.Cook/100);
                float burn=Mathf.Clamp01((float)up.Char/100);
                inside.color=Color.Lerp(Color.Lerp(tint,new Color(1f,.79f,.58f),cook),new Color(.26f,.24f,.22f),burn);
            }
        }
    }
}
#endif
