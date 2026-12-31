#if COOKING_WALL
using UnityEngine;
using UnityEngine.UI;


namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const int Plumes = 6;
    private static readonly Image[,] clouds = new Image[2,Plumes];
    private static readonly RectTransform?[] effectsLayer = new RectTransform?[2];
    private static Image? extractor;
    private static readonly Sprite?[] fanFrames = new Sprite?[7];
    private static void ClearExtractor()
    {
        extractor=null;
        timerLabel=null;
        System.Array.Clear(digits,0,digits.Length);
        System.Array.Clear(fanFrames,0,fanFrames.Length);
    }

    private static void BuildExtractor()
    {
        bool upgraded=wall.Has(Fixture.Hood);
        extractor=upgraded ? Art("hood",1352,16,564,192) : Art("hood",1352,0,568,216);
        string bank=upgraded ? "hood_c" : "vent";
        for (int i=0;i<fanFrames.Length;i++)
            fanFrames[i]=CookingArt.Sprite(bank+i) ?? extractor.sprite;
        extractor.color=Color.white;
        UpdateExtractorFrame(KitchenPower && extracting);
    }

    private static void UpdateExtractorFrame(bool fan)
    {
        if (extractor==null) return;
        float fps=wall.Has(Fixture.Hood) ? 12f : 6f;
        int frame=fan ? 1+Mathf.FloorToInt(Time.unscaledTime*fps)%6 : 0;
        if (extractor.sprite!=fanFrames[frame]) extractor.sprite=fanFrames[frame];
    }
    // The wall circuit is connected by the installed first hob, independently of a pot.
    private static bool KitchenPower => ready && ReferenceEquals(owner,PlayerStore.Instance)
        && mounts[0]?.Grid.childItems.Count==1;
    private static bool extracting=true;
    private static readonly RawImage[,] digits=new RawImage[3,11];
    private static readonly Rect[] glyphs=new Rect[11];
    private static readonly int[] shownSeconds=new int[3];
    private static readonly Color32[] shownTint=new Color32[3];

    private static void BuildDigits()
    {
        var sheet=CookingArt.Sprite("digits");
        if (sheet==null) return; // retain the text display for an incomplete install
        var texture=sheet.texture;
        var area=sheet.rect;
        for (int j=0;j<11;j++)
            glyphs[j]=new Rect((area.x+j*area.width/11)/texture.width,area.y/texture.height,
                area.width/11/texture.width,area.height/texture.height);
        for (int row=0;row<3;row++)
        {
            shownSeconds[row]=-2;
            // Right to left, extra minutes need not wrap at 99:59.
            for (int col=0;col<11;col++)
            {
                var img=Box("_segment",root!,0,76+24*row,16,20).gameObject.AddComponent<RawImage>();
                img.raycastTarget=false;
                img.texture=texture;
                img.enabled=false;
                digits[row,col]=img;
            }
        }
    }

    private static bool ShowDigits()
    {
        if (digits[0,0]==null) return false;
        bool on=KitchenPower;
        for(int row=0;row<3;row++)
        {
            int seconds=!on ? -1 : row==2 ? clock.Seconds : wall.CanHeat(row) ? clock.Elapsed(row) : -1;
            Color32 tint=row==2 ? clock.Alarm ? new Color32(255,90,45,
                (byte)(Time.unscaledTime%1f<.65f ? 255 : 65)) :
                new Color32(255,186,96,(byte)(seconds>0 ? 255 : 80)) :
                clock.Running(row) ? new Color32(145,244,205,255) : new Color32(153,177,174,205);
            var prior=shownTint[row];
            if (shownSeconds[row]==seconds && prior.r==tint.r && prior.g==tint.g &&
                prior.b==tint.b && prior.a==tint.a) continue;
            shownSeconds[row]=seconds;
            shownTint[row]=tint;
            int minutes=seconds/60, count=5;
            for (int extra=minutes/100;extra>0;extra/=10) count++;
            float width=80f/count;
            for (int col=0;col<11;col++)
            {
                var img=digits[row,col];
                img.enabled=seconds>=0 && col<count;
                if (!img.enabled) continue;
                int symbol=col switch { 0=>seconds%10, 1=>seconds%60/10, 2=>10, _=>minutes%10 };
                if (col>=3) minutes/=10;
                img.uvRect=glyphs[symbol];
                img.color=tint;
                img.rectTransform.anchoredPosition=new Vector2(1858-(col+1)*width,-76-row*24);
                img.rectTransform.sizeDelta=new Vector2(width,20);
            }
        }
        return true;
    }
    private static void BuildVentilation()
    {
        for(int i=0;i<2;i++)
        {
            effectsLayer[i]=hobs[i]?.EffectsLayer();
            for(int k=0;k<Plumes;k++)
            {
                var image=Art("smoke",0,0,120,160);
                if (effectsLayer[i] is { } layer) image.rectTransform.SetParent(layer,false);
                image.raycastTarget=false;
                image.enabled=false;
                clouds[i,k]=image;
            }
        }
    }
    private static void ToggleFan()
    {
        extracting=!extracting;
        UpdateExtractorFrame(KitchenPower && extracting);
    }
    private static void UpdateVentilation()
    {
        if (!InKitchen) return;
        bool upgraded=wall.Has(Fixture.Hood);
        bool fan=KitchenPower && extracting;
        UpdateExtractorFrame(fan);
        for(int i=0;i<2;i++)
        {
            float strength=0,scorch=0;
            int count=0;
            bool stacked=false,covered=false;
            if(Wok(i) is { } pot && CookingGameplay.TryGetPan(pot,out var p))
            {
                var basket=CookingGameplay.Basket(pot);
                stacked=basket!=null;
                covered=stacked?!CookingGameplay.TryGetPan(basket!,out var top)||top.IsCovered:p.IsCovered;
                (strength,scorch,count)=HobFeedback.Air(p,covered,fan && upgraded);
            }
            for(int k=0;k<Plumes;k++)
            {
                var cloud=clouds[i,k];
                if(cloud==null)continue;
                bool visible=k<count && strength>0;
                if(cloud.enabled!=visible)cloud.enabled=visible;
                if(!visible)continue;
                var (x,y,spread,alpha)=HobFeedback.Cloud(i,k,count,Time.time,strength,scorch,
                    fan,upgraded,stacked,covered);
                var t=cloud.rectTransform;
                t.anchoredPosition=new Vector2(x-60*spread,160*spread-y);
                t.localScale=new Vector3(spread,spread,1);
                cloud.color=scorch>0 ? Color.Lerp(new Color(.85f,.76f,.66f,alpha),
                    new Color(.37f,.33f,.39f,alpha),scorch*Mathf.Clamp01((y-120f)/241f)) :
                    new Color(.92f,.97f,1f,alpha);
            }
        }
    }
}
#endif
