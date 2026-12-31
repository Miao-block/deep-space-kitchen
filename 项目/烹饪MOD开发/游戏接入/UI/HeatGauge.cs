using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace ProbablyStolenCooking.Integration;

// One pixel track. Browning is an independent front, not a continuation of cooking.
internal sealed class HeatGauge
{
    private readonly RectTransform track, yellow, brown;
    private readonly int inner, height;
    private const int Inset=2;
    private int lastYellow=-1,lastBrown=-1;
    private HeatGauge? skin,core;
    private RectTransform? pair;

    internal HeatGauge(RectTransform parent,int x,int y,int width,int h)
    {
        inner=width-Inset*2;
        height=h-Inset*2;
        // The stock progress bar has one fill. Keep its sliced frame and
        // inset for both fronts without creating a second interactive track.
        track=Layer(parent,x,y,width,h,Color.white);
        var frame=track.GetComponent<Image>();
        frame.sprite=MachineryStyle.ProgressFrame;
        frame.type=Image.Type.Sliced;
        yellow=Layer(track,Inset,Inset,inner,height,new Color32(229,189,79,255));
        brown=Layer(track,Inset,Inset,inner,height,new Color32(161,84,44,255));
        Hide();
    }

    private static RectTransform Layer(RectTransform parent,int x,int y,int width,int height,Color32 color)
    {
        var rect=(RectTransform)new GameObject("KitchenHeat",typeof(RectTransform)).transform;
        rect.SetParent(parent,false);
        rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
        rect.anchoredPosition=new Vector2(x,-y);
        rect.sizeDelta=new Vector2(width,height);
        var image=rect.gameObject.AddComponent<Image>();
        image.raycastTarget=false;
        image.color=color;
        return rect;
    }

    internal static int Pixels(double progress,int width) => progress<=0?0:progress>=100?width:
        Math.Clamp((int)Math.Round(width*progress/100),1,width-1);

    internal void Hide()
    {
        if(track.gameObject.activeSelf) track.gameObject.SetActive(false);
        if(pair!=null && pair.gameObject.activeSelf)pair.gameObject.SetActive(false);
    }

    private void Split(double surface,double charring,double center,double fillChar)
    {
        if(pair==null)
        {
            int width=inner+Inset*2,h=height+Inset*2,label=h+2,half=width/2;
            var anchor=track.parent.GetComponentInChildren<TMP_Text>(true);
            pair=Layer((RectTransform)track.parent,(int)track.anchoredPosition.x,-(int)track.anchoredPosition.y,width,h,new Color32(0,0,0,0));
            void Mark(string name,int x)
            {
                var t=new GameObject(name,typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
                var r=t.rectTransform;
                r.SetParent(pair,false);
                r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
                r.anchoredPosition=new Vector2(x,2);
                r.sizeDelta=new Vector2(label,h+4);
                if(anchor!=null)t.font=anchor.font;
                t.fontSize=h+1;
                t.alignment=TextAlignmentOptions.Center;
                t.raycastTarget=false;
                t.color=MachineryStyle.BODY_TEXT;
                t.text=name;
            }
            Mark("皮",0);Mark("馅",half);
            skin=new HeatGauge(pair,label,0,half-label-1,h);
            core=new HeatGauge(pair,half+label,0,width-half-label,h);
        }
        if(track.gameObject.activeSelf)track.gameObject.SetActive(false);
        if(!pair.gameObject.activeSelf)pair.gameObject.SetActive(true);
        skin!.Draw(Pixels(surface,skin.inner),Pixels(charring,skin.inner));
        core!.Draw(Pixels(center,core.inner),Pixels(fillChar,core.inner));
    }

    internal void Show(OvenBatch batch)
    {
        if(batch.Filled)Split(batch.Surface,batch.Brown,batch.Center,batch.CoreChar);
        else Show(batch.Surface,batch.Brown);
    }

    internal void Show(IngredientPortion part)
    {
        double cooked=part.Thermal.Maturity;
        foreach(var prior in part.PreviousPreparation)
            if (prior.Dough is { } dough)
            {
                if(dough.Filled && part.PreviousPreparation.Count==1)
                {
                    Split(dough.SkinCook,part.Thermal.Charring,dough.FillCook,dough.FillChar);
                    return;
                }
                cooked=part.PreviousPreparation.Count==1?dough.Cook:Math.Min(cooked,dough.Cook);
            }
        Draw(Pixels(cooked,inner),Pixels(part.Thermal.Charring,inner));
    }

    internal void Show(ThermalState state) => Draw(Pixels(state.Maturity,inner),Pixels(state.Charring,inner));
    internal void Show(double maturity,double charring)=>Draw(Pixels(maturity,inner),Pixels(charring,inner));

    // A short grill rail used to show the same pixel count immediately
    // before and after its 95% cooked / 25% charred warning boundaries.
    internal static int GrillPixels(double progress,int width,int threshold)
    {
        int edge=Pixels(threshold,width);
        int normal=Pixels(progress,width);
        return progress<threshold?Math.Min(normal,edge-1):Math.Max(normal,edge);
    }
    internal void ShowGrill(double maturity,double charring)=>
        Draw(GrillPixels(maturity,inner,95),GrillPixels(charring,inner,25));

    internal static int DustPixels(SeasoningPortion s,int width) =>
        s.HasOverheated ? width : Math.Min(width-1,Pixels(s.Thermal.PeakTemperatureCelsius*100/60,width));

    internal void Season(SeasoningPortion? s)
    {
        if(s?.IsDreamDust==true)
        {
            // Strictly above 60 degrees, irreversible. At exactly 60 the final pixel stays empty.
            Draw(DustPixels(s,inner),0);
        }
        else if(s?.TracksDoneness==true) Show(s.Thermal);
        else Hide();
    }

    private void Draw(int cooked,int charred)
    {
        if(pair!=null && pair.gameObject.activeSelf)pair.gameObject.SetActive(false);
        if(!track.gameObject.activeSelf) track.gameObject.SetActive(true);
        if(lastYellow!=cooked) yellow.sizeDelta=new Vector2(lastYellow=cooked,height);
        if(lastBrown!=charred) brown.sizeDelta=new Vector2(lastBrown=charred,height);
    }
}
