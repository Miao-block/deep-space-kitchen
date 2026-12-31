#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private const int VfxParticlesPerBurner = 8;
    private static readonly Image?[,] vfxDots = new Image?[2, VfxParticlesPerBurner];
    private static readonly float[] vfxSplashUntil = new float[2];
    private static Sprite? vfxPixelSprite;
    private static readonly Pan?[] vfxSource=new Pan?[2];

    private static Sprite EnsureVfxSprite()
    {
        if (vfxPixelSprite != null) return vfxPixelSprite;
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        var pixels = new Color32[16];
        for(int i=0;i<16;i++)
        {
            bool cut=(i%4==0 || i%4==3) && (i/4==0 || i/4==3);
            if(!cut)pixels[i]=i is 5 or 6?new Color32(191,179,157,145):new Color32(255,255,255,255);
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        vfxPixelSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 16f);
        return vfxPixelSprite;
    }

    private static void BuildCookingVfx()
    {
        Array.Clear(vfxDots,0,vfxDots.Length);
        if (!InKitchen || root == null) return;
        var sprite = EnsureVfxSprite();
        for (int b = 0; b < 2; b++)
        {
            for (int k = 0; k < VfxParticlesPerBurner; k++)
            {
                var rt = Box($"_sizzle_{b}_{k}", effectsLayer[b] ?? root, 0, 0, 8, 8);
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = sprite;
                img.raycastTarget = false;
                img.enabled = false;
                vfxDots[b, k] = img;
            }
        }
    }

    private static void ClearCookingVfx()
    {
        Array.Clear(effectsLayer,0,effectsLayer.Length);
        Array.Clear(clouds,0,clouds.Length);
        Array.Clear(vfxSplashUntil,0,vfxSplashUntil.Length);
        Array.Clear(vfxSource,0,vfxSource.Length);
        if(vfxPixelSprite!=null)SurfaceArt.ReleaseGenerated(vfxPixelSprite);
        vfxPixelSprite=null;
        for (int b = 0; b < 2; b++)
            for (int k = 0; k < VfxParticlesPerBurner; k++)
                vfxDots[b, k] = null;
    }

    internal static void TriggerPanSplash(GameItem? wok, bool hot)
    {
        if (!ready || wok == null) return;
        for (int b = 0; b < 2; b++)
        {
            if (ReferenceEquals(Wok(b), wok))
            {
                // A window drop and a burner drop both reach this point.
                nextRead = 0;
                if(!CookingGameplay.TryGetPan(wok,out var pan) || pan.IsCovered)continue;
                vfxSource[b]=pan;
                vfxSplashUntil[b] = Time.unscaledTime + (hot ? 0.65f : 0.35f);
            }
        }
    }

    internal static void TriggerPanTurn(GameItem wok,bool hot,bool reverse)
    {
        TriggerPanSplash(wok,hot);
        if(!ready || !InKitchen || !CookingGameplay.TryGetPan(wok,out var pan))return;
        for(int b=0;b<hobs.Length;b++)
            if(ReferenceEquals(Wok(b),wok))hobs[b]?.Turn(pan,reverse);
    }

    private static void UpdateCookingVfxAndAudio()
    {
        Pan? pan0 = Wok(0) is { } w0 && CookingGameplay.TryGetPan(w0, out var p0) ? p0 : null;
        Pan? pan1 = Wok(1) is { } w1 && CookingGameplay.TryGetPan(w1, out var p1) ? p1 : null;

        bool audible = InKitchen && movingParts.Count == 0 && !CameraOverlayBlocking();
        CookingAudio.UpdateLoops(audible, pan0, pan1);

        if (!InKitchen || movingParts.Count != 0) return;

        float now = Time.unscaledTime;
        UpdateBurnerVfx(0, pan0, now);
        UpdateBurnerVfx(1, pan1, now);
    }

    private static void UpdateBurnerVfx(int b, Pan? pan, float now)
    {
        hobs[b]?.StrokeAt(now);
        if(vfxSource[b]!=null && (!ReferenceEquals(vfxSource[b],pan) || now>=vfxSplashUntil[b] || pan!.IsCovered))
        {
            vfxSource[b]=null;
            vfxSplashUntil[b]=0;
        }
        bool splash=now<vfxSplashUntil[b];
        bool active = false;
        bool scorching = false;
        bool boiling = false;
        float speed = 1.25f;
        float intensity = 0f;

        if (pan != null && HobFeedback.OpenSurface(pan))
        {
            bool hasChar = pan.SmokeLevel > 0;
            double hotTemp = Math.Max(pan.BodyTemperatureCelsius, pan.OilTemperatureCelsius);
            scorching = hasChar || (pan.WaterMicroliters == 0 && hotTemp >= 235.0);
            boiling = pan.WaterMicroliters > 0 && pan.WaterTemperatureCelsius >= 84.0;
            bool sizzling = hotTemp >= 92.0 && (pan.HasSolidFood || pan.OilMicroliters > 0);

            if (scorching || boiling || sizzling || splash)
            {
                active = true;
                intensity = splash ? 1.0f
                    : scorching ? 0.95f
                    : boiling ? Mathf.Clamp01((float)((pan.WaterTemperatureCelsius - 80.0) / 20.0))
                    : Mathf.Clamp01((float)((hotTemp - 88.0) / 135.0));
                speed = splash ? 2.4f : scorching ? 1.85f : boiling ? 1.35f : 1.55f;
            }
        }

        float centerX = RoomGeometry.BurnerX(b) + 140f;
        float baseY = 412f;

        for (int k = 0; k < VfxParticlesPerBurner; k++)
        {
            var img = vfxDots[b, k];
            if (img == null) continue;
            if (!active || intensity <= 0.05f)
            {
                if (img.enabled) img.enabled = false;
                continue;
            }

            float phase = Mathf.Repeat(now * speed + k * 0.137f + b * 0.31f, 1f);
            float angle=k*2.39996f + b*.31f + Mathf.Floor(now*speed+k*.137f)*.63f;
            float radius=(splash?48f:65f)+phase*(splash?37f:9f);
            float spreadX=Mathf.Cos(angle)*radius;
            float spreadY=Mathf.Sin(angle)*radius;
            float hopY=phase*(boiling?17f:9f)+4f*phase*(1-phase)*(splash?39f:boiling?6f:11f);
            float sizePx=Mathf.Round(Mathf.Lerp(boiling?9f:7f,4f,phase));
            var rt=img.rectTransform;
            rt.sizeDelta=new Vector2(sizePx,sizePx);
            rt.anchoredPosition=new Vector2(Mathf.Round(centerX+spreadX-sizePx*.5f),
                -Mathf.Round(baseY+spreadY-hopY-sizePx*.5f));
            float alpha=Mathf.Sin(Mathf.PI*phase)*(.33f+.51f*intensity);
            img.color=scorching && k%2==0?new Color(.91f,.49f,.26f,alpha):
                boiling?new Color(.78f,.91f,.86f,alpha*.82f):new Color(.96f,.82f,.54f,alpha);

            if (!img.enabled) img.enabled = true;
        }
    }
}
#endif
