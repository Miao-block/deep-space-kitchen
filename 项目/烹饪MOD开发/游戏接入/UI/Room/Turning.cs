#if COOKING_WALL
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;

namespace ProbablyStolenCooking.Integration;

internal sealed class TurnCleanup : MonoBehaviour
{
    internal RawImage? View;
    private void OnDestroy() => WallPreview.LostTurnView(View);
}

// Wall coordinates are normalized to [-1,1], with positive Y up. Use
// the wall's screen-space columns even for a sprite spanning just a few
// of them. In particular, do not project the centre of an off-screen sprite
// to decide visibility: one end may still be visible around the corner.
internal readonly struct WallSlice
{
    internal const int Strips=1;
    internal readonly float Left,Right;
    private readonly float u0,u1,bottom,top;
    private readonly CornerView view;
    internal WallSlice(CornerView view,float x,float y,float width,float height)
    {
        this.view=view;
        u0=x/1920;
        u1=(x+width)/1920;
        bottom=1-(y+height)/540;
        top=1-y/540;
        Left=Right=view.Left;
        if (view.Right<=view.Left || width<=0 || height<=0) return;
        float a=view.Column(view.Left).U,b=view.Column(view.Right).U;
        if (u1<=a || u0>=b) return;
        // Project only inside the visible interval, away from the vanishing plane.
        Left=u0<=a ? view.Left : view.Project(x-960,0).X/960;
        Right=u1>=b ? view.Right : view.Project(x+width-960,0).X/960;
    }
    internal float Edge(int i) => view.Left+(view.Right-view.Left)*(i/(float)Strips);
    internal (float U,float Y0,float Y1,float V0,float V1) Sample(float x)
    {
        var p=view.Column(x);
        float y0=Math.Clamp(bottom*p.Height,-1,1);
        float y1=Math.Clamp(top*p.Height,-1,1);
        // Map the clipped endpoints back into this sprite, not the room atlas.
        return (Math.Clamp((p.U-u0)/(u1-u0),0,1),y0,y1,
            Math.Clamp((y0/p.Height-bottom)/(top-bottom),0,1),
            Math.Clamp((y1/p.Height-bottom)/(top-bottom),0,1));
    }
}

internal sealed class KitchenPerspective : BaseMeshEffect
{
    private readonly UIVertex[] quad=new UIVertex[4];
    internal CornerView View;
    internal Rect Source=new Rect(0,0,1920,1080);
    internal Rect Crop=new Rect(0,0,1,1);
    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive() || mesh.currentVertCount!=4) return;
        for (int j=0;j<4;j++) mesh.PopulateUIVertex(ref quad[j],j);
        mesh.Clear();
        var slice=new WallSlice(View,Source.x,Source.y,Source.width,Source.height);
        if (slice.Right<=slice.Left) return;
        var rect=graphic.rectTransform.rect;
        float x=slice.Left;
        int next=1;
        while (true)
        {
            var column=slice.Sample(x);
            float u=Crop.x+Crop.width*column.U;
            var uv0=Vector4.Lerp(quad[0].uv0,quad[3].uv0,u);
            var uv1=Vector4.Lerp(quad[1].uv0,quad[2].uv0,u);
            int first=mesh.currentVertCount-2;
            for (int j=0;j<2;j++)
            {
                var v=quad[j];
                v.position=new Vector3(rect.center.x+rect.width*x*.5f,
                    rect.center.y+rect.height*.5f*(j==0 ? column.Y0 : column.Y1),0);
                v.uv0=Vector4.Lerp(uv0,uv1,Crop.y+Crop.height*(j==0 ? column.V0 : column.V1));
                mesh.AddVert(v);
            }
            if(first>=0)
            {
                mesh.AddTriangle(first,first+1,first+3);
                mesh.AddTriangle(first,first+3,first+2);
            }
            if(x>=slice.Right) break;
            while(next<WallSlice.Strips && slice.Edge(next)<=x) next++;
            x=next<WallSlice.Strips ? Mathf.Min(slice.Edge(next++),slice.Right) : slice.Right;
        }
    }
}

internal static partial class WallPreview
{
    private sealed class FixedLayer
    {
        private readonly Image image;
        private readonly KitchenPerspective mesh;
        private readonly Vector2 position,dimensions;
        private readonly bool raycast;

        internal FixedLayer(Image image)
        {
            this.image=image;
            var t=image.rectTransform;
            position=t.anchoredPosition;
            dimensions=t.sizeDelta;
            raycast=image.raycastTarget;
            mesh=t.GetComponent<KitchenPerspective>() ?? t.gameObject.AddComponent<KitchenPerspective>();
            mesh.Source=new Rect(position.x,-position.y,dimensions.x,dimensions.y);
        }

        internal void Begin()
        {
            // uGUI may cull a Graphic by its RectTransform before asking for
            // mesh vertices. All Art nodes use the room's top-left anchor and
            // pivot. Give each an enclosing room rect only during the turn.
            image.raycastTarget=false;
            image.rectTransform.anchoredPosition=Vector2.zero;
            image.rectTransform.sizeDelta=new Vector2(1920,1080);
            mesh.enabled=true;
        }
        internal void Pose(CornerView view)
        {
            if (image==null || mesh==null) return;
            mesh.View=view;
            image.SetVerticesDirty();
        }
        internal void Restore()
        {
            if (mesh!=null) mesh.enabled=false;
            if (image==null) return;
            image.rectTransform.sizeDelta=dimensions;
            image.rectTransform.anchoredPosition=position;
            image.raycastTarget=raycast;
            image.SetVerticesDirty();
        }
    }

    private static readonly List<FixedLayer> fixedLayers=new();

    // These two native graphics belong to the overlay canvas, so the world
    // camera never sees them. Leave the game's own masks and layout intact.
    private sealed class CounterLayer
    {
        private readonly Image source;
        private readonly float alpha;
        private readonly RectTransform proxy;
        private KitchenPerspective? mesh;
        private Image? graphic;
        private CounterLayer(Image image,RectTransform host)
        {
            source=image;
            alpha=image.canvasRenderer.GetAlpha();
            proxy=Box("Counter projection",windowRoot!,0,0,1920,1080);
            proxy.SetSiblingIndex(host.GetSiblingIndex()+1);
        }
        private static Rect Bounds(RectTransform t)
        {
            var a=root!.InverseTransformPoint(t.TransformPoint(t.rect.xMin,t.rect.yMin,0));
            var b=root.InverseTransformPoint(t.TransformPoint(t.rect.xMax,t.rect.yMax,0));
            return Rect.MinMaxRect(a.x+960,540-b.y,b.x+960,540-a.y);
        }
        internal static void Project(Image? image,RectTransform host,RectTransform? mask=null)
        {
            if (image==null || !image.isActiveAndEnabled || image.overrideSprite==null ||
                image.color.a<=0 || image.canvasRenderer.GetAlpha()<=0 || image.type!=Image.Type.Simple) return;
            var rect=Bounds(image.rectTransform);
            var limit=mask!=null ? Bounds(mask) : new Rect(0,0,1920,1080);
            var clip=Rect.MinMaxRect(Math.Max(rect.xMin,limit.xMin),Math.Max(rect.yMin,limit.yMin),
                Math.Min(rect.xMax,limit.xMax),Math.Min(rect.yMax,limit.yMax));
            if (clip.width<=0 || clip.height<=0) return;
            var layer=new CounterLayer(image,host);
            counterLayers.Add(layer);
            layer.proxy.position=root!.TransformPoint(-960,540,0);
            layer.proxy.localScale=root.localScale;
            var graphic=layer.graphic=layer.proxy.gameObject.AddComponent<Image>();
            graphic.raycastTarget=false;
            graphic.sprite=image.overrideSprite;
            graphic.color=image.color;
            graphic.canvasRenderer.SetAlpha(layer.alpha);
            var mesh=layer.mesh=layer.proxy.gameObject.AddComponent<KitchenPerspective>();
            mesh.Source=clip;
            mesh.Crop=new Rect((clip.xMin-rect.xMin)/rect.width,(rect.yMax-clip.yMax)/rect.height,
                clip.width/rect.width,clip.height/rect.height);
            image.canvasRenderer.SetAlpha(0);
        }
        internal void Pose(CornerView view)
        {
            if (mesh==null || graphic==null) return;
            mesh.View=view;
            graphic.SetVerticesDirty();
        }
        internal void Restore()
        {
            if (source!=null) source.canvasRenderer.SetAlpha(alpha);
            if (proxy==null) return;
            proxy.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(proxy.gameObject);
        }
    }
    private static readonly List<CounterLayer> counterLayers=new();

    private static void AddCounterFixtures(EmporiumEntry e)
    {
        if (e.docInvWindow?.rectTransform is { } doc && doc.parent==windowRoot &&
            e.docInvWindow.IsVisible() && e.docInvElement?.childItem is GameItemElement dossier)
            CounterLayer.Project(dossier.background?.image,doc);

        // StoreShutterButton.Start reparents this stencil and its moving
        // blocker beside frontInvWindow. It is not a PixelWindow itself.
        var button=StoreShutterButton.Instance;
        if (button==null || button.blockerGameObject==null ||
            button.blockerGameObject.transform.parent is not RectTransform holder ||
            holder.parent!=windowRoot || !holder.gameObject.activeInHierarchy) return;
        movingParts.Add(new TurningPart(holder,counter:true));
        var mask=button.blockerMaskObject;
        var panel=button.blockerGameObject.GetComponent<Image>();
        CounterLayer.Project(panel,holder,mask!=null ? mask.rectTransform : null);
        Debug.Log($"[CookingWall] shutter={holder.name} panel={panel?.sprite?.name} mask={mask?.sprite?.name} projected={counterLayers.Count}");
    }
    private sealed class TurningPart
    {
        private readonly RectTransform node;
        private readonly Vector3 origin,originalScale,center;
        private readonly Vector2 offset;
        private readonly bool shop;
        private readonly bool tray;
        private readonly Vector3 counterCenter;
        internal TurningPart(RectTransform t,float width=0,float height=0,bool counter=false,bool shared=false)
        {
            node=t;
            shop=counter;
            tray=shared;
            origin=t.localPosition;
            originalScale=t.localScale;
            offset=width>0 ? new Vector2(width*.5f,-height*.5f) : t.rect.center;
            center=root!.InverseTransformPoint(t.TransformPoint(offset));
            if (shared)
            {
                var grid=pass!.Grid;
                var edge=grid.rectTransform.TransformPoint(grid.widthPixels,-grid.heightPixels*.5f,0);
                counterCenter=root.InverseTransformPoint(t.TransformPoint(offset)+CounterEdge()-edge);
            }
        }
        internal void Pose(CornerView counter,CornerView kitchen,float f)
        {
            if (node==null) return;
            var view=shop ? counter : kitchen;
            var p=view.Project(center.x,center.y);
            if (tray)
            {
                var other=counter.Project(counterCenter.x,counterCenter.y);
                p=(Mathf.Lerp(other.X,p.X,f),Mathf.Lerp(other.Y,p.Y,f),
                    Mathf.Lerp(other.WidthScale,p.WidthScale,f),Mathf.Lerp(other.HeightScale,p.HeightScale,f));
            }
            node.localScale=Vector3.Scale(originalScale,new Vector3(p.WidthScale,p.HeightScale,1));
            node.position+=root!.TransformPoint(p.X,p.Y,center.z)-node.TransformPoint(offset);
        }
        internal void Restore()
        {
            if(node==null) return;
            node.localPosition=origin;
            node.localScale=originalScale;
        }
    }

    private static readonly List<TurningPart> movingParts=new();
    private static TurnClock clockTurn=new();
    private static int lastTurnFrame,lowerIndex;
    private static bool returning,finishedPose;
    private static Image? shield,backdrop;
    private static RawImage? shopView;
    private static KitchenPerspective? shopMesh;
    private static Camera? cameraSource;
    private static CommandBuffer? copy;
    private static RenderTexture? sceneTexture;
    private static float startedTurn;

    private static void StartTurn(bool back)
    {
        returning=back;
        startedTurn=Time.unscaledTime;
        finishedPose=false;
        lastTurnFrame=Time.frameCount;
        clockTurn=new TurnClock();
        movingParts.Clear();
        // This command copies only the 3D/2D world, before the screen-space UI
        // pass. The inventory and floating windows are never part of the texture.
        cameraSource=GameObject.Find("Emporium_camera")?.GetComponent<Camera>() ?? Camera.main;
        if (cameraSource!=null && cameraSource.isActiveAndEnabled)
        {
            sceneTexture=RenderTexture.GetTemporary(Mathf.Max(1,cameraSource.pixelWidth),
                Mathf.Max(1,cameraSource.pixelHeight),0,RenderTextureFormat.ARGB32);
            sceneTexture.filterMode=FilterMode.Bilinear;
            copy=new CommandBuffer { name="Kitchen room turn" };
            copy.Blit(BuiltinRenderTextureType.CameraTarget,sceneTexture);
            cameraSource.AddCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterEverything,copy);
            var t=Box("Shop wall",windowRoot!,0,0,1920,1080);
            t.position=root!.TransformPoint(-960,540,0);
            t.localScale=root.localScale;
            t.SetAsFirstSibling();
            shopView=t.gameObject.AddComponent<RawImage>();
            t.gameObject.AddComponent<TurnCleanup>().View=shopView;
            shopView.texture=sceneTexture;
            // D3D copies the backbuffer top row first. Keep this inversion local
            // to the captured camera output, not the kitchen's ordinary sprites.
            if (SystemInfo.graphicsUVStartsAtTop) shopView.uvRect=new Rect(0,1,1,-1);
            shopView.raycastTarget=false;
            shopMesh=t.gameObject.AddComponent<KitchenPerspective>();
        }

        foreach(RectTransform t in root!)
        {
            if (t.name=="_cover") { backdrop=t.GetComponent<Image>(); backdrop.enabled=false; continue; }
            if (t.name is "room" or "machine" or "damage" or "camera" or "hood" or "rail_c" or "fridge" or "oven_blank" or "_fridgeInside" or "_spiceNiche" or
                "second" or "fixed" or "monitor" or "waste" or "oven_body" or
                "_ovenLamp" or "_ovenHeat" or "_ovenFood" or "_ovenGlass")
            {
                var layer=new FixedLayer(t.GetComponent<Image>());
                fixedLayers.Add(layer);
                layer.Begin();
                continue;
            }
            if (turnIcon!=null && t==turnIcon.rectTransform) continue;
            movingParts.Add(new TurningPart(t));
        }
        if (wasteAnchor?.rectTransform != null && wasteAnchor.IsVisible())
            movingParts.Add(new TurningPart(wasteAnchor.rectTransform,wasteAnchor.widthPixels,wasteAnchor.heightPixels));
        foreach(var bay in new[]{bench,rack,hoodRail,fridge,pass,pickup})
            if (bay!=null && bay.Window.IsVisible())
                movingParts.Add(new TurningPart(bay.Window.rectTransform,bay.Window.widthPixels,bay.Window.heightPixels,
                    shared:ReferenceEquals(bay,pass)));
        foreach(var hob in hobs)
            if(hob?.Node is { } node) movingParts.Add(new TurningPart(node));

        var e=EmporiumEntry.Instance;
        AddCounterFixtures(e);
        foreach(var w in new[]{e.backInvWindow,e.frontInvWindow,e.trashInvWindow,e.docInvWindow,e.showcaseWindow,
            e.cassettePlayerWindow,e.faucetWindow,e.drainInvWindow,e.vendingMachineWindow,e.vendingFountainWindow,
            e.hiddenWindow,e.bazarLeftInvWindow,e.stashHolderWindow})
            if (w?.rectTransform!=null && w.IsVisible() && w.rectTransform.parent==windowRoot &&
                !ReferenceEquals(w,e.invWindow))
                movingParts.Add(new TurningPart(w.rectTransform,w.widthPixels,w.heightPixels,true));

        lowerIndex=inventory!.GetSiblingIndex();
        inventory.SetAsLastSibling();
        var mask=Box("Turn input",windowRoot!,0,0,1,1);
        mask.pivot=new Vector2(.5f,.5f);
        mask.sizeDelta=size;
        mask.position=canvas!.TransformPoint(canvas.rect.center);
        shield=mask.gameObject.AddComponent<Image>();
        shield.color=Color.clear;
        UpdateArrow(true);
        ApplyPose(back ? 1 : 0);
    }

    private static void ApplyPose(float f)
    {
        var counter=new CornerView(f,false);
        var kitchen=new CornerView(f,true);
        if (shopMesh!=null)
        {
            shopMesh.View=counter;
            shopView!.SetVerticesDirty();
        }
        foreach (var layer in fixedLayers) layer.Pose(kitchen);
        foreach (var layer in counterLayers) layer.Pose(counter);
        foreach (var part in movingParts) part.Pose(counter,kitchen,f);
    }

    internal static void LostTurnView(RawImage? view)
    {
        if (ReferenceEquals(shopView,view) && copy!=null) CancelTurn();
    }

    private static void CancelTurn()
    {
        if (shield!=null)
        {
            if(inventory!=null) inventory.SetSiblingIndex(lowerIndex);
            shield.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(shield.gameObject);
        }
        if (shopView!=null)
        {
            shopView.texture=null;
            shopView.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(shopView.gameObject);
        }
        if(copy!=null)
        {
            if(cameraSource!=null) cameraSource.RemoveCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterEverything,copy);
            copy.Release();
            copy=null;
        }
        if(sceneTexture!=null) RenderTexture.ReleaseTemporary(sceneTexture);
        sceneTexture=null;
        cameraSource=null;
        foreach (var layer in fixedLayers) layer.Restore();
        fixedLayers.Clear();
        foreach (var layer in counterLayers) layer.Restore();
        counterLayers.Clear();
        if (backdrop!=null) backdrop.enabled=true;
        foreach(var part in movingParts) part.Restore();
        movingParts.Clear();
        shield=backdrop=null;
        shopView=null;
        shopMesh=null;
    }

    private static void AdvanceTurn()
    {
        if(movingParts.Count==0 || Time.frameCount==lastTurnFrame) return;
        lastTurnFrame=Time.frameCount;
        if(!finishedPose)
        {
            clockTurn.Step(Time.unscaledDeltaTime);
            float f=(float)clockTurn.Fraction;
            ApplyPose(returning ? 1-f : f);
            finishedPose=clockTurn.Finished;
            return;
        }
        Debug.Log($"[CookingWall] turn to {(returning ? "counter" : "kitchen")} frames={clockTurn.Frames} elapsed={Time.unscaledTime-startedTurn:0.000}s capture={sceneTexture!=null}");
        CancelTurn();
        if(returning)
        {
            wall.TryTurn(Facing.Counter,true,false,false);
            Rebuild();
        }
    }
}
#endif
