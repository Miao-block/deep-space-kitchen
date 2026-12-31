#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

// A real EventSystem drag target. Never poll a held mouse button over inventories.
// A drag that started on another control cannot become a dough gesture.
internal sealed partial class DoughPad : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
    IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    private RawImage image=null!;
    private CookingGameplay.DoughStation line=null!;
    private Action<string> report=null!;
    private Texture2D? texture;
    private DoughPixels? raster;
    internal const int Display=228;
    private HandPixels? bowl;
    private bool liveHand;
    private float ripple;
    private DoughBatch? held,drawn;
    internal DoughBatch? Preview,Result;
    private RawImage? seamImage,opening;
    private Sprite? seamOpen,seamClosed;
    private bool triedSeams;
    private void HideSeam()
    {
        if(opening!=null){opening.enabled=false;opening.texture=null;}
        if(seamImage==null)return;
        seamImage.enabled=false;
        seamImage.texture=null;
    }
    internal static string SealText(DoughBatch b)
    {
        if(b.Closure=="")return "先合拢面皮";
        int percent=(int)Math.Floor(b.Seam);
        return b.Seam<60?$"未合 {percent}% · 沿缝捏":b.Seam<100?$"已合 {percent}% · 可续捏":"封紧 100%";
    }

    // The outer lips retain their full width. Only the exposed filling shrinks.
    internal static int Opening(int row,double seam)=>seam>=60?0:
        Math.Max(2,(int)Math.Ceiling((row==1?9:24)*(1-seam/60)));

    private RawImage Layer(string key)
    {
        var t=(RectTransform)new GameObject(key,typeof(RectTransform)).transform;
        t.SetParent(image.rectTransform,false);
        t.anchorMin=t.anchorMax=new Vector2(0,1);
        t.pivot=new Vector2(.5f,.5f);
        var layer=t.gameObject.AddComponent<RawImage>();
        layer.raycastTarget=false;
        return layer;
    }

    // Each sheet has three 112 x 64 patches, in order from the top. Their
    // centre is the same filling pixel used by DoughPixels.Paint.
    private bool ShowSeam(DoughBatch b)
    {
        int row=b.Closure switch {"fold"=>0,"gather"=>1,"wrap"=>2,_=>-1};
        if(row<0 || b.Filling==0 || b.Covered)
        {HideSeam();return false;}
        if(!triedSeams)
        {
            seamOpen=CookingArt.Sprite("dough_seam_open");
            seamClosed=CookingArt.Sprite("dough_seam_closed");
            triedSeams=true;
        }
        const int width=112,height=64;
        const float scale=Display/(float)DoughPixels.Size;
        if(seamClosed==null || seamOpen==null || seamClosed.texture==null || seamOpen.texture==null ||
            seamClosed.rect.width!=width || seamClosed.rect.height!=3*height ||
            seamOpen.rect.width!=width || seamOpen.rect.height!=3*height)
        {HideSeam();return false;}
        // The reverse and current gesture retain the progress marks on the board.
        if(b.Reversed || held!=null && current!="seal"){HideSeam();return b.Reversed;}
        int cx=DoughPixels.Margin+(int)(b.FillX*DoughPixels.Area);
        int cy=DoughPixels.Margin+(int)(b.FillY*DoughPixels.Area);
        void Show(RawImage layer,Sprite source,int half)
        {
            var rect=source.rect;
            var map=source.texture;
            layer.rectTransform.anchoredPosition=new Vector2(cx*scale,-cy*scale);
            layer.rectTransform.sizeDelta=new Vector2(half*2*scale,height*scale);
            layer.uvRect=new Rect((rect.x+width/2-half)/map.width,(rect.y+(2-row)*height)/map.height,
                half*2f/map.width,height/(float)map.height);
            layer.texture=map;
            layer.enabled=true;
        }
        if(seamImage==null)seamImage=Layer("DoughSeam");
        Show(seamImage,seamClosed,width/2);
        int gap=Opening(row,b.Seam);
        if(gap>0)
        {
            if(opening==null)opening=Layer("DoughOpening");
            Show(opening,seamOpen,gap);
        }
        else if(opening!=null)opening.enabled=false;
        return true;
    }
    internal void SnapVisibleEdge(ref Vector2 uv)
    {
        // Raster interpolation can span the neighbouring empty grid cell.
        // Constrain the correction to an actual sheet pixel, never bare board.
        if(line.Batch.HandMode)return;
        var sheet=Preview??line.Batch;
        if(dirty || !ReferenceEquals(sheet,drawn))
        {
            // The press and release may precede the next repaint of the actual
            // sheet. An enlarged shortcut illustration cannot extend the target.
            (raster??=new DoughPixels()).Paint(sheet,"",0,0,0,0);
            dirty=true;
        }
        if(raster?.HasSurface(uv.x,uv.y)==true)Snap(sheet,ref uv);
    }
    private Vector2 start,point,rawStart;
    private bool dirty=true,unsaved;
    private float saveAge,frame;
    private readonly List<Vector2> track=new(24);
    private int finger;
    private string chosen="hand",current="";
    internal string Tool="hand";

    internal void Bind(RawImage target,CookingGameplay.DoughStation station,Action<string> message)
    {
        image=target;
        line=station;
        report=message;
    }

    internal bool Acting=>held!=null;
    internal void Invalidate()=>dirty=true;
    // Only the optional lab host may own one background stroke. Never transfer
    // a capture to a new path, another input component or the physical mouse.
    private const int LabPointer=-79051;
    private BaseInput? lab;
    private PointerEventData? stroke;
    private bool FocusValid => stroke==null ? Application.isFocused :
        !Application.isFocused && lab!=null && ReferenceEquals(lab,KitchenInput.Source) &&
        lab.gameObject.name=="WhitebenchPointerLab";
    private bool Free => FocusValid && DoughCapture.HandFree;
    private bool Allowed => line!=null && line.WindowActive && line.Ready && !line.Batch.IsEmpty &&
        !line.Batch.Covered && Free && ItemSelectHandler.current?.IsEquipped!=true;
    private bool Position(PointerEventData e,out Vector2 uv,bool moving=false)
    {
        uv=default;
        if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(image.rectTransform,e.position,e.pressEventCamera,out var p))return false;
        return Map(p,out uv,moving);
    }
    internal bool Map(Vector2 p,out Vector2 uv,bool moving)
    {
        uv=default;
        var r=image.rectTransform.rect;
        // Capture may graze the lip during a knead. Allow one physical cell
        // while held, never on a new press or a release outside the surface.
        if(!r.Contains(p))
        {
            const float lip=Display*DoughPixels.Area/(float)(DoughPixels.Size*DoughBatch.Side);
            float x=p.x-r.xMin,y=r.yMax-p.y;
            if(!moving || held==null || x < -lip || y < -lip ||
                x >= r.width+lip || y >= r.height+lip)return false;
        }
        var offset=new Vector2((p.x-r.xMin)/r.width-.5f,(r.yMax-p.y)/r.height-.5f);
        if(line.Batch.HandMode)
        {
            offset*=HandPixels.Size/(float)HandPixels.Area;
            if(offset.sqrMagnitude>.25f)
            {
                if(!moving)return false;
                offset*=.5f/offset.magnitude;
            }
        }
        else
        {
            offset*=DoughPixels.Size/(float)DoughPixels.Area;
            // The bolted rim and seam indicator are not part of the dough.
            if(!moving && (Math.Abs(offset.x)>.5f || Math.Abs(offset.y)>.5f))return false;
        }
        uv=new Vector2(Mathf.Clamp01(offset.x+.5f),Mathf.Clamp01(offset.y+.5f));
        return true;
    }

    public void OnInitializePotentialDrag(PointerEventData e){e.useDragThreshold=false;}
    public void OnBeginDrag(PointerEventData e){if(held!=null)e.Use();}
    public void OnPointerDown(PointerEventData e)
    {
        if(e.button!=PointerEventData.InputButton.Left || held!=null || !Position(e,out start))return;
        if(e.pointerId==LabPointer)
        {
            var source=KitchenInput.Source;
            if(Application.isFocused || source==null || !source.GetMouseButtonDown(0) ||
                source.GetType().FullName!="WhitebenchPointer.PointerSource" ||
                source.gameObject.name!="WhitebenchPointerLab")return;
            lab=source;
            stroke=e;
        }
        if(!Allowed || DoughCapture.Busy || (stroke==null && DoughCapture.Interrupted) ||
            !Begin(line.Batch,Tool,start)){ClearGesture();return;}
        DoughCapture.Start(this,ClearGesture);
        if(current!="seal")HideSeam();
        finger=e.pointerId;
        e.Use();
    }
    private bool Begin(DoughBatch b,string tool,Vector2 position)
    {
        rawStart=start=position;
        if(!b.HandMode && tool=="hand"){report(b.Count>1?"先取到剩一份再回揉":"点回揉继续揉面");return false;}
        if(b.HandMode && tool=="hand")
        {
            if(!b.BeginHand(position.x,position.y))return false;
            (bowl??=new HandPixels()).Start(start);
            point=start;held=b;liveHand=dirty=true;
            return true;
        }
        if(b.Formed && tool!="cut" && tool!="roll" && !Snap(b,ref start))return false;
        track.Clear();
        // Snapping only tests whether the press met the dough. Its small
        // correction must not count towards the distance actually pinched.
        track.Add(tool=="seal"?rawStart:start);
        held=b;
        chosen=current=tool;
        point=start;
        dirty=true;
        return true;
    }

    // Include the visible antialiased silhouette and a small fingertip margin.
    internal static bool Snap(DoughBatch b,ref Vector2 p)
    {
        if(b.Depth[DoughPixels.Cell(p.x,p.y)]>.02f)return true;
        var hit=p;
        float best=.073f*.073f;
        bool found=false;
        for(int i=0;i<b.Depth.Length;i++)
        {
            if(b.Depth[i]<=.02f)continue;
            var q=new Vector2((i%DoughBatch.Side+.5f)/DoughBatch.Side,(i/DoughBatch.Side+.5f)/DoughBatch.Side);
            float d=(q-p).sqrMagnitude;
            if(d>=best)continue;
            found=true;hit=q;best=d;
        }
        p=hit;
        return found;
    }

    private void ClearGesture()
    {
        DoughCapture.End(this);
        if(liveHand)
        {
            held?.EndHand(true);
            liveHand=false;
            bowl?.Reset();
        }
        held=null;
        stroke=null;
        lab=null;
        dirty=true;
    }
    private bool Captured(PointerEventData e,bool release)
    {
        if(held==null || e.pointerId!=finger || e.button!=PointerEventData.InputButton.Left)return false;
        if(Allowed && ReferenceEquals(held,line.Batch) && (stroke==null ?
            !DoughCapture.CancelRequested(this) :
            ReferenceEquals(stroke,e) && (release?lab!.GetMouseButtonUp(0):lab!.GetMouseButton(0))))return true;
        ClearGesture();
        return false;
    }
    private void Move(PointerEventData e,bool moving=false)
    {
        if(!Position(e,out var pos,moving)){ClearGesture();report("已移出操作区，动作取消");return;}
        if(liveHand)
        {
            held!.MoveHand(pos.x,pos.y);
            bowl!.Push(pos);
            point=pos;dirty=true;
        }
        else Sample(pos);
    }
    private void Sample(Vector2 pos)
    {
        var delta=pos-track[track.Count-1];
        if(delta.sqrMagnitude>=.0009f)
        {
            if(track.Count<256)track.Add(pos);
            else track[track.Count-1]=pos;
        }
        point=pos;
        dirty=true;
    }
    public void OnDrag(PointerEventData e)
    {
        if(!Captured(e,false))return;
        Move(e,true);
        e.Use();
    }
    public void OnEndDrag(PointerEventData e)=>Release(e);
    public void OnPointerUp(PointerEventData e)=>Release(e);
    private void Release(PointerEventData e)
    {
        if(!Captured(e,true))return;
        // Unity keeps delivering pointer-up to the original target when
        // another window has moved in front. A hidden knead must roll back.
        var visible=e.pointerCurrentRaycast.gameObject;
        if(stroke==null && (visible==null || !ReferenceEquals(visible.GetComponentInParent<DoughPad>(),this)))
        { ClearGesture();return; }
        Move(e);
        e.Use();
        var batch=held;
        if(batch==null)return;
        if(liveHand)
        {
            liveHand=false;
            bowl!.Release();
            ripple=5;
            bool changed=batch.EndHand();
            ClearGesture();
            if(changed){line.Changed();unsaved=false;saveAge=0;}
            return;
        }
        ClearGesture();
        if((chosen is "cut" or "roll" or "flip" or "heat")&&!line.HasTool(chosen))
        {report("请把对应工具放回工具栏");return;}
        if(current=="cut" || current=="roll" || current=="heat")
        {
            bool hit=false;
            for(int n=0;n<=36;n++)
            {
                var p=start+(point-start)*(n/36f);
                if(batch.Depth[DoughPixels.Cell(p.x,p.y)]>.02f){hit=true;break;}
            }
            if(!hit){report("沿面坯表面划过");return;}
        }
        if(current=="cut")
        {
            report(line.Cut(start.x,start.y,point.x,point.y));
            return;
        }
        if((current is "seal" or "fold" or "wrap" or "gather") && (point-rawStart).sqrMagnitude<.0001f ||
            !ApplyTool(batch,current,track,point))
        {
            report(current switch
            {
                "seal"=>batch.Closure==""?"先把面皮合起来":SealText(batch),
                "gather"=>"从皮边向馅心收拢",_=>"面坯上按住划过一段"
            });
            return;
        }
        if(current is "gather" or "wrap" or "fold")
            Tool=batch.HasOilLayers && batch.Shape=="roll"?"roll":"seal";
        line.Changed();
        unsaved=false;
        report(current switch
        {
            "seal"=>SealText(batch),"heat"=>"局部烙色","flip"=>"已翻面",
            "wrap" when batch.HasOilLayers=>"已卷层 · 用擀面杖压平",
            "roll" when batch.HasOilLayers=>"层酥饼 · 层间油已保留",
            "gather"=>"已收拢 · 向中心捏合","wrap" or "fold"=>"已合拢 · 沿缝捏合",
            "roll"=>"已擀开",_=>batch.Name
        });
    }

    private static bool ApplyTool(DoughBatch b,string action,List<Vector2> points,Vector2 end)
    {
        var a=points[0];
        bool changed=false;
        if(action is "roll" or "heat")
        {
            for(int i=1;i<points.Count;i++)
            {
                var p=points[i];
                if((p-a).sqrMagnitude<.0225f)continue;
                changed|=b.Stroke(action,a.x,a.y,p.x,p.y,!changed);
                a=p;
            }
        }
        return b.Stroke(action,a.x,a.y,end.x,end.y,!changed) || changed;
    }
    private void Update()
    {
        if(line==null || !line.WindowActive)
        {
            if(held!=null)ClearGesture();
            ResetHand();
            return;
        }
        var b=line.Batch;
        if(held!=null && (!Allowed || !ReferenceEquals(held,b) ||
            stroke==null && DoughCapture.CancelRequested(this)))ClearGesture();
        RefreshHand();
        // A carried ingredient always sees the physical sheet. The shortcut
        // result can never become a new skin or a target for a manual stroke.
        var display=b.HandMode?b:held==null && ItemMouseDragHandler.current?.IsDraggingItem!=true?
            Result??Preview??b:Preview??b;
        if(!ReferenceEquals(display,drawn))dirty=true;
        if(held==null && Time.deltaTime>0 && !b.IsEmpty && !ChemicalHelper.IsNightSimulationRunning && GameOptionUIManager.Instance?.IsOpen!=true)
        {
            bool changed=b.Tick(Time.deltaTime);
            if(b.HandMode && bowl!=null && ripple>0)
            {
                ripple-=Time.deltaTime;
                if(bowl.Tick(Time.deltaTime))dirty=true;
            }
            if(changed){unsaved=dirty=true;saveAge+=Time.deltaTime;}
            if(unsaved && (!changed || saveAge>=1))Flush();
        }
        if(!dirty || (held!=null && Time.unscaledTime<frame))return;
        frame=Time.unscaledTime+.032f;
        bool hand=b.HandMode;
        int size=hand ? HandPixels.Size : DoughPixels.Size;
        if(texture==null || texture.width!=size)
        {
            if(texture!=null)Destroy(texture);
            texture=new Texture2D(size,size,TextureFormat.RGBA32,false)
                {filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            image.texture=texture;
        }
        if(hand)
        {
            HideSeam();
            bowl??=new HandPixels();
            if(!ReferenceEquals(drawn,b))bowl.Reset();
            bowl.Paint(b);
            texture.SetPixels32(bowl.Pixels);
        }
        else
        {
            raster??=new DoughPixels();
            raster.Paint(display,held==null?"":current,start.x,start.y,point.x,point.y,ShowSeam(display));
            texture.SetPixels32(raster.Pixels);
        }
        texture.Apply(false,false);
        dirty=false;
        drawn=display;
    }
    private void Flush()
    {
        if(!unsaved)return;
        unsaved=false;saveAge=0;
        line.Changed();
    }
    internal void Stop(){HideSeam();ClearGesture();ResetHand();pointerIn=false;Flush();}
    private void LateUpdate()
    {
        // A rebuilt EventSystem may never send the final release. The
        // pointer lab provides its own button edges outside Unity focus.
        if(held!=null && (stroke==null ? !KitchenInput.GetMouseButton(0) :
            lab==null || !lab.GetMouseButton(0) && !lab.GetMouseButtonUp(0)))ClearGesture();
    }
    private void OnApplicationFocus(bool focused){if(!focused || stroke!=null)Stop();}
    private void OnEnable()=>DoughCapture.Active++;
    private void OnDisable(){DoughCapture.Active--;Stop();bowl=null;ripple=0;}
    private void OnDestroy(){if(texture!=null)Destroy(texture);}
}
#endif
