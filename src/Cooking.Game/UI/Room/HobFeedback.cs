#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

// Let the stock drag handler own the pan. Remember only an unbroken click on the
// same visible surface. Leaving the zone, starting a drag or closing cancels it.
internal sealed class HobPress : MonoBehaviour,IPointerDownHandler,IPointerClickHandler,
    IBeginDragHandler,IDragHandler,IPointerEnterHandler,IPointerExitHandler
{
    internal Func<Action?>? Capture;
    private Action? pending;
    private GameObject? hit;
    internal bool Hovered { get; private set; }
    internal Image? Accent;
    public void OnPointerEnter(PointerEventData e)
    {
        Hovered=true;
        if(Accent!=null && !KitchenRelease.Blocked && ItemMouseDragHandler.current?.IsDraggingItem!=true)
            Accent.color=Color.white;
    }
    public void OnPointerExit(PointerEventData e)=>Cancel();
    internal void Cancel(){Clear();ResetHover();}
    private void OnApplicationFocus(bool focused){if(!focused)Cancel();}
    private void OnApplicationPause(bool paused){if(paused)Cancel();}
    private void ResetHover()
    {
        Hovered=false;
        if(Accent!=null)Accent.color=Color.clear;
    }

    public void OnPointerDown(PointerEventData e)
    {
        Clear();
        if(e.button!=PointerEventData.InputButton.Left)return;
        hit=e.pointerCurrentRaycast.gameObject;
        pending=Capture?.Invoke();
    }
    public void OnBeginDrag(PointerEventData e)
    {
        if(e.button!=PointerEventData.InputButton.Left)return;
        Clear();
    }
    public void OnDrag(PointerEventData e) { }
    public void OnPointerClick(PointerEventData e)
    {
        var click=pending;
        bool same=hit!=null && e.pointerCurrentRaycast.gameObject==hit;
        Clear();
        if(!same || e.used || e.button!=PointerEventData.InputButton.Left || !e.eligibleForClick || e.dragging)return;
        int threshold=Math.Max(1,EventSystem.current?.pixelDragThreshold??10);
        if((e.position-e.pressPosition).sqrMagnitude<threshold*threshold)click?.Invoke();
    }
    private void OnDisable()=>Cancel();
    private void LateUpdate()
    {
        if(pending!=null && (ItemMouseDragHandler.current?.IsDraggingItem==true ||
            ItemMultiSelectHandler.current?.IsGroupDragging==true || KitchenRelease.Blocked))Cancel();
    }
    private void Clear(){ pending=null; hit=null; }
}

// Item and slot backgrounds each implement IPointerDown / IPointerClick themselves.
// Unity therefore stops before the parent. Observe their existing event lists,
// without enabling a single extra raycast target, drag callback or handler object.
internal sealed class HobNativeTarget
{
    private readonly HobPress press;
    private MultiEventHandler? source;
    internal HobNativeTarget(HobPress target)=>press=target;

    internal void Bind(MultiEventHandler? next)
    {
        if(ReferenceEquals(source,next))return;
        if(source!=null)
        {
            source.mouseDownFunc.Remove(Down);
            source.mouseClickFunc.Remove(Click);
            source.mouseExitFunc.Remove(Exit);
            press.Cancel();
        }
        source=next;
        if(source==null)return;
        // The stock slot's press brings its window forward and returns true.
        // Observe before that callback, then let it run. On release any stock
        // click that consumes the event must take precedence over the kitchen.
        source.mouseDownFunc.Insert(0,Down);
        source.mouseClickFunc.Add(Click);
        source.mouseExitFunc.Insert(0,Exit);
    }
    private bool Down(PointerEventData e){press.OnPointerDown(e);return false;}
    private bool Click(PointerEventData e){press.OnPointerClick(e);return false;}
    private bool Exit(PointerEventData e){press.Cancel();return false;}
}

internal static partial class WallPreview
{
    private static bool CanUseHob(int n,GameItem? item) =>
        ready && InKitchen && movingParts.Count==0 && !Dragging &&
        ReferenceEquals(owner,PlayerStore.Instance) && wall.CanHeat(n) &&
        !KitchenRelease.Blocked && !CameraOverlayBlocking() && !DoughCapture.Busy &&
        KitchenRelease.ActiveGroup==null && ItemMultiSelectHandler.current?.HasSelection!=true &&
        ItemMultiSelectHandler.current?.IsGroupDragging!=true &&
        !KitchenInput.GetMouseButton(1) &&
        (ItemMouseDragHandler.current?.GetCurrentItem() is not { } held || ReferenceEquals(held,item)) &&
        (item==null || (!KitchenDropTargets.LockedPan(item) && GeneralHelper.IsItemEffectivelyOwned(item)));

    private static GameItem? HobHand()=>ItemSelectHandler.current is { IsEquipped:true } hand?
        hand.GetEquippedItem():null;

    // A queued pointer release must not operate on a replacement pan, basket
    // or equipped item. Only the pot surface accepts an equipped tool.
    private static HobPress WireHob(GameObject node,int n,Action click,bool tools=false)
    {
        if(node.GetComponent<Image>() is { } image)image.raycastTarget=true;
        var press=node.AddComponent<HobPress>();
        press.Capture=()=>CaptureHob(n,click,tools);
        return press;
    }

    private static Action? CaptureHob(int n,Action click,bool tools)
    {
        var item=Wok(n);
        if(!CanUseHob(n,item))return null;
        var basket=CookingGameplay.Basket(item);
        var hand=HobHand();
        if(hand!=null && !tools)return null;
        bool lidded=item!=null && CookingGameplay.TryGetPan(item,out var pot) && pot.IsCovered;
        bool topClosed=basket!=null && CookingGameplay.TryGetPan(basket,out var top) && top.IsCovered;
        return ()=>
        {
            if(!ReferenceEquals(Wok(n),item) || !ReferenceEquals(CookingGameplay.Basket(item),basket) ||
                !ReferenceEquals(HobHand(),hand) || !CanUseHob(n,item))return;
            if(item!=null && (!CookingGameplay.TryGetPan(item,out var current) || current.IsCovered!=lidded))return;
            if(basket!=null && (!CookingGameplay.TryGetPan(basket,out var upper) || upper.IsCovered!=topClosed))return;
            click();
        };
    }
}

// Layout is independent of the inventory footprint. One physical ingredient
// keeps its slot letter even after the cooking order has been reversed.
internal static class HobFeedback
{
    internal static (int X,int Y,int Size) Place(int index,int count,bool basket)
    {
        int columns=count<=1?1:count<=4?2:count<=9?3:4;
        int rows=(count+columns-1)/columns;
        int size=count switch { 1=>62, 2=>52, <=4=>46, <=6=>38, <=9=>33, <=12=>28, _=>24 };
        int step=size+4,row=index/columns;
        int width=Math.Min(columns,count-row*columns);
        int x=144+(index%columns*2-width+1)*step/2;
        int y=(basket?113:144)+(2*row-rows+1)*step/2;
        return (x-size/2,y-size/2,size);
    }

    // Queued portions have no live ingredient sprites. Only these and old
    // incomplete bindings use the baked summary. Never draw a second pile
    // beneath the real sprites. A lidded basket still has a lower liquid rim.
    internal static string? BaseKey(string? key,Pan? pan,bool basket,bool solid,bool film)
    {
        if(key==null || pan==null)return null;
        key=key.Replace("cooking_legacy_","cooking_");
        if(!key.StartsWith("cooking_",StringComparison.Ordinal))return null;
        if(key.EndsWith("_active",StringComparison.Ordinal))key=key.Substring(0,key.Length-7);
        if(basket || (!pan.IsCovered && (solid || pan.IngredientCount==0 && pan.Seasonings.Count>0 &&
            pan.LooseItems.Count==0 && !key.EndsWith("_rot",StringComparison.Ordinal) &&
            !key.EndsWith("_char",StringComparison.Ordinal))))
        {
            string kind=pan.Kind switch
            {
                PanKind.FryingPan=>"frying_pan",PanKind.Wok=>"wok",
                PanKind.StewPot=>"stew_pot",_=>"soup_pot"
            };
            string liquid=pan.OilMicroliters>pan.WaterMicroliters || film && pan.OilMicroliters>0?
                "_oil":!film && pan.WaterMicroliters>0?"_water":"";
            return "top_"+kind+liquid;
        }
        if(film && key.Contains("_water"))key=key.Replace("_water",pan.OilMicroliters>0?"_oil":"");
        return "top_"+key.Substring(8);
    }

    internal static int Arrange(Pan pan,GameGridInventory? storage,GameItem?[] display)
    {
        Array.Clear(display,0,display.Length);
        if(pan.IsCovered || storage==null)return 0;
        int count=0;
        var positions=pan.Positions;
        for(int i=0;i<positions.Count;i++)
        {
            if(positions[i] is not { } piece)continue;
            int slot=(int)piece.Slot+1;
            foreach(var child in storage.childItems)
                if(child.ReadTagInt(CookingGameplay.PartTag)==slot)
                {
                    display[count++]=child;
                    break;
                }
        }
        if(count!=pan.IngredientCount)return 0;
        if(pan.LooseItems.Count>0)
            foreach(var child in storage.childItems)
                if(count<display.Length && pan.LooseItems.ContainsKey(child.ReadTagInt(CookingGameplay.PartTag)))
                    display[count++]=child;
        return count;
    }

    // Air is sampled from the bottom vessel. An uncovered steaming basket
    // vents freely, even though the liquid below is protected by the basket.
    internal static (float Strength,float Scorch,int Count) Air(Pan lower,bool closed,bool extracting)
    {
        float charred=lower.SmokeLevel;
        float steam=RoomAir.Density(lower.WaterMicroliters,lower.WaterTemperatureCelsius,false,closed,false);
        float smoke=charred>0 ? (.46f+.49f*charred)*(closed?.46f:1f):0f;
        float strength=Math.Max(steam*(extracting?.56f:1f),smoke*(extracting?.68f:1f));
        return (strength,charred,strength<=0?0:charred>=.65f?6:charred>0?4:2);
    }

    // Screen-space bottom of a plume, relative to the burner centre. At rest
    // the gas clears the central well before becoming opaque. With the fan on
    // the tail curls towards the nearest intake instead of crossing the rack.
    internal static (float X,float Y,float Scale,float Alpha) Cloud(
        int hob,int k,int count,float time,float strength,float scorch,bool fan,bool upgraded,
        bool basket,bool closed)
    {
        float phase=time*(fan?.83f:.44f)+k/(float)count+hob*.11f;
        float age=phase-(float)Math.Floor(phase),pull=age*age;
        float drift=(float)Math.Sin(time*2+k*7f+hob)*(fan?10:21);
        float offset=closed?61:basket?53:35+scorch*13;
        float x=RoomGeometry.BurnerX(hob)+140+drift+(k%2==0?-offset:offset);
        float spread=.31f+.16f*scorch+(fan?.09f:.29f)*age;
        float start=(basket?376:408)-(closed?24:6);
        float y=start-age*154;
        if(fan)
        {
            float inlet=upgraded?1522+(hob==0?-50:50):k%3==1?1632:hob==0?1446:1814;
            x+=(inlet-x)*pull;
            spread+=(.075f-spread)*pull;
            y=start+((upgraded?142:178)-start)*(.65f*age+.35f*pull);
        }
        float alpha=strength*(float)Math.Sin(Math.PI*age);
        if(fan)alpha*=Math.Clamp(1f-(age-.46f)*1.65f,.2f,1f);
        return (x,y,spread,alpha);
    }

    internal static bool OpenSurface(Pan? pan)=>
        pan!=null && !pan.IsCovered && (pan.HasSolidFood || pan.Seasonings.Count>0 || pan.LiquidMicroliters>0);

    internal static Color32 IngredientColor(Pan pan,int slot)
    {
        var portions=pan.Positions;
        for(int i=0;i<portions.Count;i++)
        {
            if(portions[i] is not { } p || (int)p.Slot+1!=slot)continue;
            if(p.TagAmounts.ContainsKey("腐败")||p.TagAmounts.ContainsKey("变质")||p.TagAmounts.ContainsKey("腐烂"))
                return new Color32(172,199,124,255);
            double charred=p.Thermal.Charring;
            for(int k=0;k<p.PreviousPreparation.Count;k++)
                charred=Math.Max(charred,p.PreviousPreparation[k].Charring);
            if(charred>=70)return new Color32(88,69,72,255);
            if(charred>=25)return new Color32(167,111,85,255);
            if(p.Thermal.Maturity>=65)return new Color32(255,227,192,255);
            break;
        }
        return new Color32(255,255,255,255);
    }
}
#endif
