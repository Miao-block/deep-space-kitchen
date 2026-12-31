#if COOKING_WALL
using UnityEngine;
using UnityEngine.UI;
using ProbablyStolenCooking.Core;
using Mark=ProbablyStolenCooking.Integration.SurfaceArt.Mark;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    internal static GameSlotInventory? NativeMount(GameItem stove) =>
        stoves.TryGetValue(stove,out var slot) ? slot : null;
    internal static GameGridInventory? BasketContents(GameItem basket) =>
        woks.TryGetValue(basket,out var line) ? line.Storage : null;
}

internal static partial class WallPreview
{
    // The slot and its child remain in the stove graph. Only their render tree leaves
    // the hidden machinery window. Restore it before destroying our temporary parent.
    private sealed class HobSlot
    {
        private readonly GameSlotInventory slot;
        private readonly Transform home;
        private readonly Vector3 position, originalScale;
        private readonly int index;
        private readonly bool activeBefore, hidden;
        private readonly float transparency;
        // Validate applies 1 - transparency to the ordinary frame only. Machinery
        // slots also have an opaque, non-raycast cellNode below the item layer.
        private static readonly System.Reflection.FieldInfo? CellField =
            HarmonyLib.AccessTools.Field(typeof(GameSlotInventory),"cellNode");
        private readonly Image? cell;
        private readonly bool cellEnabled;
        private readonly int n;
        private readonly RectTransform holder;
        private readonly Image cover, basketArt, leftEar, rightEar, inlet;
        private readonly HobPress bodyPress;
        private readonly HobNativeTarget physicalPan,physicalSlot;
        private static readonly System.Reflection.FieldInfo? SlotBackground =
            HarmonyLib.AccessTools.Field(typeof(GameSlotInventory),"background");
        private readonly CustomUITooltipTrigger coverHint;
        private const int Places=Pan.IngredientCapacity+Pan.SeasoningCapacity;
        private readonly RectTransform foodLayer;
        private readonly Image?[] servings=new Image?[Places];
        private readonly GameItem?[] shown=new GameItem?[Places];
        private GameItem? displayedVessel;
        private Pan? displayedPan;
        private int childCount=-1;
        private long lastRevision=-1;
        private bool onBasket,lidOn,hasSolids;
        private string? lastPath;
        private readonly Image overhead;
        private readonly Image[] finishes=new Image[6];
        private readonly Mark[] planned=new Mark[6],shownMarks=new Mark[6];
        private Pan? lastPan;
        private long potRevision=-1;
        private bool wasStacked,wasCovered;
        private float stirAt=-10,stirTime;
        private readonly CanvasGroup nativeLayer;
        private string? currentSprite;

        internal HobSlot(GameSlotInventory native,int burner,Action press)
        {
            slot=native;
            n=burner;
            var t=slot.rectTransform;
            home=t.parent;
            position=t.localPosition;
            originalScale=t.localScale;
            index=t.GetSiblingIndex();
            activeBefore=t.gameObject.activeSelf;
            hidden=slot.isHidden;
            transparency=slot.transparency;
            var node=CellField?.GetValue(native) as TreeNodeRender;
            cell=node!=null ? node.image : null;
            cellEnabled=cell!=null && cell.enabled;
            holder=Box("KitchenHob"+n,windowRoot!,0,0,64,32);
            bodyPress=WireHob(holder.gameObject,n,press,true);
            physicalPan=new HobNativeTarget(bodyPress);
            physicalSlot=new HobNativeTarget(bodyPress);
            physicalSlot.Bind((SlotBackground?.GetValue(native) as TreeNodeRender)?.eventHandler);
            holder.localScale=root!.localScale;
            holder.position+=root.TransformPoint(RoomGeometry.BurnerX(n)+140-960,128,0)
                -holder.TransformPoint(32,-16,0);
            // Fade the native slot inside a disposable parent. Its hit tests and
            // detached drag ghost stay native, and no opacity follows a removed pan.
            var surface=Box("_mount",holder,0,0,64,32);
            nativeLayer=surface.gameObject.AddComponent<CanvasGroup>();
            overhead=Art("_overhead",0,0,288,288);
            overhead.rectTransform.SetParent(holder,false);
            overhead.rectTransform.anchoredPosition=new Vector2(32-144,-16+144);
            overhead.raycastTarget=false;
            Image Top(string id,int width,int height)
            {
                var image=Art("_"+id,0,0,width,height);
                image.rectTransform.SetParent(holder,false);
                image.rectTransform.anchoredPosition=new Vector2(32-width/2,-16+height/2);
                image.color=Color.white;
                image.raycastTarget=false;
                image.gameObject.SetActive(false);
                return image;
            }
            // The water line remains visible at the edge even below flavoured oil.
            finishes[1]=Top("kitchenSurface1",288,288);
            finishes[0]=Top("kitchenSurface0",288,288);
            basketArt=Top(CookingGameplay.SteamerId,288,288);
            // Keep the basket wider than the inner well, resting on the upper
            // rim. Lift the front skirt to expose the actual lower water port.
            basketArt.rectTransform.localScale=new Vector3(.94f,.94f,1);
            basketArt.rectTransform.anchoredPosition=new Vector2(32-135.36f,-16+135.36f+21);
            inlet=Top("rimFocus",288,288);
            inlet.sprite=SurfaceArt.Layer(Mark.RimFocus);
            foodLayer=Box("cookingFood",holder,-112,-128,288,288);
            for(int i=2;i<finishes.Length;i++)finishes[i]=Top("kitchenSurface"+i,288,288);
            // Only the handle lifts a lid. Grabbing the food area is still a
            // native pot drag; tapping the centre of an open basket inspects it.
            Image Grip(string id,int x,int y,int w,int h)
            {
                var part=Art(id,0,0,w,h);
                WireHob(part.gameObject,n,()=>TakeCover(n)).Accent=part;
                part.sprite=SurfaceArt.Layer(id=="_lidHit"?Mark.LidFocus:Mark.EarFocus);
                part.color=Color.clear;
                part.rectTransform.SetParent(holder,false);
                part.rectTransform.anchoredPosition=new Vector2(x-112,128-y);
                part.gameObject.SetActive(false);
                DropZones[part.gameObject]=(n,Target.Pan);
                return part;
            }
            cover=Grip("_lidHit",93,112,102,48);
            leftEar=Grip("_basketEarL",18,77,48,72);
            rightEar=Grip("_basketEarR",222,77,48,72);
            coverHint=cover.gameObject.AddComponent<CustomUITooltipTrigger>();
            leftEar.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText="取下蒸笼";
            rightEar.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText="取下蒸笼";
        }

        // Sibling above the native pot, in the same 1920 x 1080 coordinates as the wall.
        internal RectTransform EffectsLayer() =>
            Box("KitchenSteam",holder,32-RoomGeometry.BurnerX(n)-140,16-412,1920,1080);

        private void ShowMark(int index,Mark mark)
        {
            if(shownMarks[index]==mark)return;
            var layer=finishes[index];
            layer.sprite=mark==Mark.None?null:SurfaceArt.Layer(mark);
            layer.gameObject.SetActive(mark!=Mark.None);
            shownMarks[index]=mark;
        }

        internal void Turn(Pan pan,bool reverse)
        {
            if(pan.LiquidMicroliters<=0 || pan.IsCovered)return;
            stirAt=Time.unscaledTime;
            stirTime=StrokeDuration(pan);
            var trail=finishes[5].rectTransform;
            trail.localScale=new Vector3(reverse?-1:1,1,1);
            trail.anchoredPosition=new Vector2(reverse?176:-112,128);
        }

        // One stroke reflects consistency at the instant the spoon passed.
        internal static float StrokeDuration(Pan pan)=>
            pan.WaterMicroliters<=0?.64f:.38f+1.58f*(float)pan.SauceThickness;

        internal static Mark Stroke(float elapsed,float duration)=>
            duration<=0 || elapsed<0 || elapsed>=duration?Mark.None:
            elapsed<duration*.33f?Mark.Wake:elapsed<duration*.66f?Mark.HalfWake:Mark.Trace;

        internal void StrokeAt(float now)
        {
            bool edge=wasStacked && !wasCovered && stations[n] is { } station &&
                (bodyPress.Hovered || station.OverSurface) && !KitchenInput.Covered && station.OnRim();
            if(inlet.gameObject.activeSelf!=edge)inlet.gameObject.SetActive(edge);
            if(stirTime<=0)return;
            Mark mark=Stroke(now-stirAt,stirTime);
            if(mark==Mark.None)stirTime=0;
            ShowMark(5,mark);
        }

        private void RefreshSurface(Pan? pan,GameItem? basket,bool closed)
        {
            bool stacked=basket!=null;
            bool blocked=stacked? !CookingGameplay.TryGetPan(basket!,out var top)||top.IsCovered : closed;
            if(ReferenceEquals(lastPan,pan) && potRevision==(pan?.DisplayRevision??-1) &&
                wasStacked==stacked && wasCovered==blocked)return;
            if(pan==null||stacked||blocked||pan.LiquidMicroliters<=0||!ReferenceEquals(pan,lastPan))
            {
                stirTime=0;
                ShowMark(5,Mark.None);
            }
            lastPan=pan;potRevision=pan?.DisplayRevision??-1;
            wasStacked=stacked;wasCovered=blocked;
            if(pan==null||blocked||stacked)Array.Clear(planned,0,planned.Length);
            else SurfaceArt.Pot(pan,planned);
            if(stacked&&pan!=null)
                planned[0]=SurfaceArt.Rim(pan.WaterMicroliters,pan.WaterTemperatureCelsius,blocked);
            for(int i=0;i<5;i++)ShowMark(i,planned[i]);
        }

        private static Sprite? ActualSprite(GameItem item)
        {
            var element=item as GameItemElement;
            if(element!=null && element.IsDestroyed())return null;
            var sprite=element?.background?.image?.sprite;
            if(sprite==null && element!=null)sprite=element.ResolveSpriteByName(item.spritePath);
            if(sprite==null && !item.useSpriteFromMod && !string.IsNullOrEmpty(item.spriteAtlasPath))
                sprite=RenderHandler.LoadFromAtlas(item.spriteAtlasPath,item.spritePath);
            if(sprite==null && item.useSpriteFromMod)
                ModLoader.Mods.Find(m=>m.Manifest.ID==item.spriteAtlasPath)?.Sprites.TryGetValue(item.spritePath,out sprite);
            return sprite;
        }

        // The native vegetables, pastry and loose items stay in their real
        // inventories. These are non-interactive mirrors with no input cells.
        private bool ShowContents(GameItem? vessel,Pan? pan,bool basket)
        {
            var storage=vessel==null?null:CookingGameplay.BasketContents(vessel);
            int children=storage?.childItems.Count??0;
            if(ReferenceEquals(displayedVessel,vessel) && ReferenceEquals(displayedPan,pan) &&
                lastRevision==(pan?.DisplayRevision??-1) && childCount==children &&
                onBasket==basket && lidOn==(pan?.IsCovered==true))return false;
            displayedVessel=vessel;
            displayedPan=pan;
            lastRevision=pan?.DisplayRevision??-1;
            childCount=children;
            onBasket=basket;
            lidOn=pan?.IsCovered==true;
            basketArt.gameObject.SetActive(basket);
            if(basket)basketArt.sprite=BasketTop.SpriteFor(lidOn);
            int count=pan==null?0:HobFeedback.Arrange(pan,storage,shown);
            if(pan==null)Array.Clear(shown,0,shown.Length);
            for(int i=0;i<count;i++)
            {
                var item=shown[i]!;
                var sprite=ActualSprite(item);
                if(sprite==null)
                {
                    if(!basket){count=0;break;}
                    sprite=CustomUIManager.Instance.GetModSprite(ModEntry.Id,"cooking_reheat_food",true);
                }
                if(servings[i]==null)
                {
                    var view=Box("cookingFood"+i,foodLayer,0,0,1,1);
                    var food=servings[i]=view.gameObject.AddComponent<Image>();
                    food.preserveAspect=true;
                    food.raycastTarget=false;
                    var shade=view.gameObject.AddComponent<Shadow>();
                    shade.effectColor=new Color(.12f,.08f,.12f,.72f);
                    shade.effectDistance=new Vector2(1,-3);
                }
                var image=servings[i]!;
                var (x,y,size)=HobFeedback.Place(i,count,basket);
                image.rectTransform.anchoredPosition=new Vector2(x,-y);
                image.rectTransform.sizeDelta=new Vector2(size,size);
                image.sprite=sprite;
                image.color=HobFeedback.IngredientColor(pan!,item.ReadTagInt(CookingGameplay.PartTag));
                if(!image.gameObject.activeSelf)image.gameObject.SetActive(true);
            }
            for(int i=count;i<servings.Length;i++)
            {
                shown[i]=null;
                if(servings[i] is not { } old || !old.gameObject.activeSelf)continue;
                old.sprite=null;
                old.gameObject.SetActive(false);
            }
            hasSolids=count>0;
            return true;
        }

        internal void Align(bool covered)
        {
            if (movingParts.Count!=0 || holder==null) return;
            var t=slot.rectTransform;
            if (t==null) return;
            if (slot.isHidden) slot.Show();
            if (slot.transparency!=1f) slot.SetTransparency(1f);
            if (cell!=null && cell.enabled) cell.enabled=false;
            if (t.parent!=nativeLayer.transform)
            {
                t.SetParent(nativeLayer.transform,false);
                t.SetAsFirstSibling();
            }
            if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            // Fit the 4x4 physical slot to the burner. Never scale the item itself:
            // its ordinary inventory sprite and grid footprint must travel unchanged.
            float ratio=222f/Math.Max(1,Math.Max(slot.widthPixels,slot.heightPixels));
            t.localScale=new Vector3(ratio,ratio,1);
            t.position+=holder.TransformPoint(32,-16,0)-
                t.TransformPoint(slot.widthPixels*.5f,-slot.heightPixels*.5f,0);
            var item = Wok(n);
            physicalPan.Bind((item as GameItemElement)?.background?.eventHandler);
            var basket=CookingGameplay.Basket(item);
            var pan=item!=null && CookingGameplay.TryGetPan(item,out var actual)?actual:null;
            var upper=basket!=null && CookingGameplay.TryGetPan(basket,out var stack)?stack:null;
            bool changed=ShowContents(basket??item,basket!=null?upper:pan,basket!=null);
            bool refresh=changed || !ReferenceEquals(pan,lastPan) || potRevision!=(pan?.DisplayRevision??-1) ||
                lastPath!=item?.spritePath;
            RefreshSurface(pan,basket,covered);
            if(refresh)
            {
                lastPath=item?.spritePath;
                var id=HobFeedback.BaseKey(lastPath,pan,basket!=null,hasSolids,planned[0]==Mark.Film);
                if(id!=currentSprite)
                {
                    currentSprite=id;
                    overhead.sprite=id==null?null:CookingArt.Sprite(id);
                    overhead.color=overhead.sprite==null?Color.clear:Color.white;
                    nativeLayer.alpha=overhead.sprite==null?1f:0f;
                }
                // A missing room frame falls back to the physical, movable
                // inventory sprite. Do not leave food suspended over it.
                foodLayer.gameObject.SetActive(overhead.sprite!=null && hasSolids);
            }
            bool grip=covered && (basket==null || lidOn);
            bool ears=covered && basket!=null && !lidOn;
            if(grip)
            {
                cover.rectTransform.anchoredPosition=new Vector2(-19,basket==null?16:47);
                coverHint.tooltipText=basket==null?"揭开锅盖":"揭开笼盖";
            }
            if(cover.gameObject.activeSelf!=grip)cover.gameObject.SetActive(grip);
            if(leftEar.gameObject.activeSelf!=ears)leftEar.gameObject.SetActive(ears);
            if(rightEar.gameObject.activeSelf!=ears)rightEar.gameObject.SetActive(ears);
        }

        internal void Release()
        {
            physicalPan.Bind(null);
            physicalSlot.Bind(null);
            var t=slot.rectTransform;
            if (t!=null)
            {
                t.SetParent(home,false);
                t.localScale=originalScale;
                if (home!=null) t.SetSiblingIndex(index);
                slot.SetTransparency(transparency);
                if (cell!=null) cell.enabled=cellEnabled;
                if (hidden) slot.Hide();
                t.localPosition=position;
                t.gameObject.SetActive(activeBefore);
            }
            if (holder!=null)
            {
                holder.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(holder.gameObject);
            }
        }
        internal RectTransform Node => holder;
    }

    // ToggleFakeBackground reparents fakeMiddle with worldPositionStays=true.
    // The drag centre, however, uses the unscaled sizeDelta. Keep the ghost at
    // inventory scale while held, and restore its starting scale on every exit,
    // including a native release over a vessel or a cancelled drag.
    [HarmonyLib.HarmonyPatch(typeof(GameItemElement),"ToggleFakeBackground",
        new Type[]{typeof(bool),typeof(Vector4)})]
    private static class HobGhost
    {
        private sealed class Original { internal Vector3 Scale; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameItemElement,Original> prior=new();

        private static void Prefix(GameItemElement __instance,bool __0)
        {
            if (!__0 || !ready || !InKitchen || __instance.fakeMiddle?.rectTransform is not { } ghost ||
                !CookingGameplay.IsWok(__instance) || prior.TryGetValue(__instance,out _) ||
                !(ReferenceEquals(Wok(0),__instance) || ReferenceEquals(Wok(1),__instance))) return;
            prior.Add(__instance,new Original { Scale=ghost.localScale });
        }
        private static void Postfix(GameItemElement __instance,bool __0)
        {
            if (!prior.TryGetValue(__instance,out var origin)) return;
            if (__instance.fakeMiddle?.rectTransform is { } ghost) ghost.localScale=__0 ? Vector3.one : origin.Scale;
            if (!__0) prior.Remove(__instance);
        }
    }

    private static readonly HobSlot?[] hobs = new HobSlot?[2];
    private static void AttachHob(int n,Action press)
    {
        if (Stove(n) is not { } stove || CookingGameplay.NativeMount(stove) is not { } slot) return;
        hobs[n]=new HobSlot(slot,n,press);
        hobs[n]!.Align(Wok(n) is { } pot && CookingGameplay.TryGetPan(pot,out var p) && p.IsCovered);
    }
    private static void ReleaseHobs()
    {
        for(int n=0;n<2;n++)
        {
            hobs[n]?.Release();
            hobs[n]=null;
        }
    }
}
#endif

