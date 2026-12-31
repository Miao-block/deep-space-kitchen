#if COOKING_WALL
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    internal static GameItem? PourTarget(GameObject hit)
    {
        if(!ready || movingParts.Count!=0 || !ReferenceEquals(owner,PlayerStore.Instance))return null;
        if(InKitchen)
        {
            if(DropZones.TryGetValue(hit,out var zone))
                return zone.Target==Target.Pan && RectTransformUtility.RectangleContainsScreenPoint(
                    (RectTransform)hit.transform,KitchenInput.Position,null)?Wok(zone.Index):null;
            for(int n=0;n<hobs.Length;n++)
                if(hobs[n]?.Node is { } node && hit.transform.IsChildOf(node))return Wok(n);
        }
        var rendered=hit.GetComponent<TreeNodeRender>();
        if(rendered?.FindParentElement() is GameItemElement item)
        {
            if(AtPlayerGrid(item))return item;
            if(InKitchen)
                for(int n=0;n<mounts.Length;n++)if(ReferenceEquals(item,Wok(n)))return item;
        }
        if(rendered!=null && InKitchen)
        {
            int burner=BurnerAt(rendered.FindParentElement<GameSlotInventory>());
            if(burner>=0)return Wok(burner);
        }
        return null;
    }

    internal static string BowlPlace(GameInventory grid) =>
        ReferenceEquals(grid,EmporiumEntry.Instance?.invElement)?"背包":
        ReferenceEquals(grid,hoodRail?.Grid)?"挂架":ReferenceEquals(grid,pass?.Grid)?"传菜台":
        ReferenceEquals(grid,rack?.Grid)?"置物架":"台面";

    private static Image? pourPanel,pourMark;
    private static TextMeshProUGUI? pourLabel;

    internal static void ShowPour(GameItem item,string text,GameItem? bowl)
    {
        if(canvas==null || font==null || item is not GameItemElement held || held.fakeMiddle?.rectTransform==null)
            return;
        if(pourPanel==null)
        {
            pourPanel=Box("_pour",canvas,0,0,322,56).gameObject.AddComponent<Image>();
            pourPanel.raycastTarget=false;
            pourPanel.color=new Color32(32,29,26,244);
            pourLabel=Box("_amount",pourPanel.rectTransform,9,3,304,50).gameObject.AddComponent<TextMeshProUGUI>();
            pourLabel.font=font;
            pourLabel.alignment=TextAlignmentOptions.MidlineLeft;
            pourLabel.fontSize=18;
            pourLabel.enableAutoSizing=true;
            pourLabel.fontSizeMin=13;
            pourLabel.fontSizeMax=18;
            pourLabel.color=new Color32(255,233,164,255);
            pourLabel.raycastTarget=false;
        }
        if(!pourPanel.gameObject.activeSelf)pourPanel.gameObject.SetActive(true);
        if(pourLabel!.text!=text)
        {
            pourLabel.text=text;
            pourPanel.rectTransform.SetAsLastSibling();
        }
        if(RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas,KitchenInput.Position,null,out var pos))
        {
            float x=pos.x-canvas.rect.xMin,y=canvas.rect.yMax-pos.y;
            if(x+350>canvas.rect.width)x-=350;else x+=26;
            if(y+82>canvas.rect.height)y-=82;else y+=24;
            pourPanel.rectTransform.anchoredPosition=new Vector2(Math.Max(0,x),-Math.Max(0,y));
        }
        if(bowl is GameItemElement receiver && receiver.rectTransform is { } place)
        {
            if(pourMark==null)
            {
                pourMark=Box("_scoop",place,0,0,32,3).gameObject.AddComponent<Image>();
                pourMark.raycastTarget=false;
                pourMark.color=new Color32(100,255,214,255);
            }
            if(pourMark.transform.parent!=place)
            {
                pourMark.rectTransform.SetParent(place,false);
                pourMark.rectTransform.SetAsLastSibling();
            }
            if(!pourMark.gameObject.activeSelf)pourMark.gameObject.SetActive(true);
        }
        else if(pourMark!=null)pourMark.gameObject.SetActive(false);
    }

    internal static void HidePour()
    {
        if(pourPanel!=null)pourPanel.gameObject.SetActive(false);
        if(pourMark!=null)
        {
            pourMark.gameObject.SetActive(false);
            if(pourPanel!=null)pourMark.rectTransform.SetParent(pourPanel.rectTransform,false);
        }
    }
}
#endif
