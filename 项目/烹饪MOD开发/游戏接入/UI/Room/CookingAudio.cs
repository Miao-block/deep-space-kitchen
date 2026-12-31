using System;
using ProbablyStolenCooking.Core;
using UnityEngine;

namespace ProbablyStolenCooking.Integration;

/// <summary>
/// Pure-managed procedural cooking sound effects and ambient wok sizzle/simmer loops.
/// Uses AudioClip.Create with zero external files or reflection, and inherits the game's
/// SFX AudioMixerGroup and volume from EmporiumAudioPlayer.
/// </summary>
internal static class CookingAudio
{
    private const int SampleRate = 22050;

    private static bool initialized;
    private static AudioClip[]? chopClips;
    private static AudioClip? sizzleBurstClip;
    private static AudioClip? sizzleLoopClip;
    private static AudioClip? simmerLoopClip;
    private static AudioClip? stirClip;
    private static AudioClip? plateClip;
    private static AudioClip? packageClip;
    private static AudioClip? pourOilClip;
    private static AudioClip? pourWaterClip;
    private static AudioClip? igniteOnClip;
    private static AudioClip? igniteOffClip;

    private static GameObject? hostObj;
    private static AudioSource? sfxSource;
    private static AudioSource? sizzleLoopSource;
    private static AudioSource? simmerLoopSource;

    private static float lastChopAt, lastSizzleAt, lastStirAt, lastPourAt;
    private static int chopVariant;

    private static bool EnsureReady()
    {
        if (!initialized)
        {
            initialized = true;
            try
            {
                BuildClips();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CookingAudio] clip synthesis failed: " + ex.Message);
                return false;
            }
        }

        if (hostObj == null)
        {
            hostObj = new GameObject("DeepSpaceKitchen_AudioHost");
            UnityEngine.Object.DontDestroyOnLoad(hostObj);
            sfxSource = CreateSource(hostObj, loop: false);
            sizzleLoopSource = CreateSource(hostObj, loop: true);
            simmerLoopSource = CreateSource(hostObj, loop: true);
            if (sizzleLoopSource != null && sizzleLoopClip != null) sizzleLoopSource.clip = sizzleLoopClip;
            if (simmerLoopSource != null && simmerLoopClip != null) simmerLoopSource.clip = simmerLoopClip;
        }

        SyncMixer(sfxSource);
        SyncMixer(sizzleLoopSource);
        SyncMixer(simmerLoopSource);
        return sfxSource != null;
    }

    private static AudioSource CreateSource(GameObject go, bool loop)
    {
        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = loop;
        src.spatialBlend = 0f;
        // PlayOneShot multiplies the source volume. Only loops fade in from zero.
        src.volume = loop ? 0f : 1f;
        return src;
    }

    private static void SyncMixer(AudioSource? src)
    {
        if (src == null) return;
        var refSrc = EmporiumAudioPlayer.Instance?.audioLampClick;
        if (refSrc != null && src.outputAudioMixerGroup != refSrc.outputAudioMixerGroup)
            src.outputAudioMixerGroup = refSrc.outputAudioMixerGroup;
    }

    private static float MasterScale()
    {
        var refSrc = EmporiumAudioPlayer.Instance?.audioLampClick;
        if (refSrc == null) return 0.85f;
        return refSrc.mute ? 0f : Mathf.Clamp01(refSrc.volume);
    }

    internal static void PlayChop()
    {
        float now = Time.unscaledTime;
        if (now - lastChopAt < 0.045f) return;
        lastChopAt = now;
        if (!EnsureReady() || chopClips == null || chopClips.Length == 0 || sfxSource == null) return;
        var clip = chopClips[chopVariant++ % chopClips.Length];
        sfxSource.pitch = 1f;
        sfxSource.PlayOneShot(clip, 0.58f * MasterScale());
    }

    internal static void PlaySizzleBurst(float intensity = 0.8f)
    {
        float now = Time.unscaledTime;
        if (now - lastSizzleAt < 0.14f) return;
        lastSizzleAt = now;
        if (!EnsureReady() || sizzleBurstClip == null || sfxSource == null) return;
        float vol = Mathf.Clamp(intensity, 0.25f, 1.0f) * 0.52f * MasterScale();
        sfxSource.pitch = 1f;
        sfxSource.PlayOneShot(sizzleBurstClip, vol);
    }

    internal static void PlayStir(bool hot)
    {
        float now = Time.unscaledTime;
        if (now - lastStirAt < 0.10f) return;
        lastStirAt = now;
        if (!EnsureReady() || stirClip == null || sfxSource == null) return;
        sfxSource.pitch = 1f;
        sfxSource.PlayOneShot(stirClip, 0.52f * MasterScale());
        if (hot && sizzleBurstClip != null)
            sfxSource.PlayOneShot(sizzleBurstClip, 0.30f * MasterScale());
    }

    internal static void PlayPlate(bool packaged)
    {
        if (!EnsureReady() || sfxSource == null) return;
        var clip = packaged ? packageClip : plateClip;
        if (clip == null) return;
        sfxSource.pitch = 1f;
        sfxSource.PlayOneShot(clip, 0.55f * MasterScale());
    }

    internal static void PlayPour(bool oil)
    {
        float now = Time.unscaledTime;
        if (now - lastPourAt < 0.09f) return;
        lastPourAt = now;
        if (!EnsureReady() || sfxSource == null) return;
        var clip = oil ? pourOilClip : pourWaterClip;
        if (clip == null) return;
        sfxSource.pitch = 1f;
        sfxSource.PlayOneShot(clip, 0.44f * MasterScale());
    }

    internal static void PlayIgnite(HeatLevel heat)
    {
        if (!EnsureReady() || sfxSource == null) return;
        var clip = heat == HeatLevel.Off ? igniteOffClip : igniteOnClip;
        if (clip == null) return;
        sfxSource.pitch = 1f;
        sfxSource.PlayOneShot(clip, 0.48f * MasterScale());
    }

    internal static void UpdateLoops(bool audible, Pan? pan0, Pan? pan1)
    {
        float targetSizzle = 0f;
        float targetSimmer = 0f;

        if (audible)
        {
            AccumulatePanAudio(pan0, ref targetSizzle, ref targetSimmer);
            AccumulatePanAudio(pan1, ref targetSizzle, ref targetSimmer);
        }

        if (targetSizzle <= 0.004f && targetSimmer <= 0.004f && hostObj == null) return;
        if (!EnsureReady()) return;

        float master = MasterScale();
        StepLoopSource(sizzleLoopSource, targetSizzle * 0.36f * master);
        StepLoopSource(simmerLoopSource, targetSimmer * 0.30f * master);
    }

    private static void AccumulatePanAudio(Pan? pan, ref float sizzle, ref float simmer)
    {
        if (pan == null) return;
        bool hasContents = pan.Ingredients.Count > 0 || pan.Seasonings.Count > 0 || pan.LiquidMicroliters > 0;
        if (!hasContents) return;

        float lidScale = pan.IsCovered ? 0.52f : 1.0f;

        // Hot dry/oiled fry sizzle
        double fryTemp = pan.OilMicroliters > 0 ? Math.Max(pan.BodyTemperatureCelsius, pan.OilTemperatureCelsius) : pan.BodyTemperatureCelsius;
        if (fryTemp >= 92.0 && (pan.Ingredients.Count > 0 || pan.OilMicroliters > 0))
        {
            float heatFactor = Mathf.Clamp01((float)((fryTemp - 92.0) / 145.0));
            float oilBoost = pan.OilMicroliters > 0 ? 1.0f : 0.72f;
            float waterDamp = pan.WaterMicroliters >= 120000 ? 0.35f : 1.0f;
            float activeBoost = pan.Heat != HeatLevel.Off ? 1.0f : 0.65f;
            sizzle = Mathf.Max(sizzle, heatFactor * oilBoost * waterDamp * activeBoost * lidScale);
        }

        // Simmering/boiling watery broth
        if (pan.WaterMicroliters > 0 && pan.WaterTemperatureCelsius >= 80.0)
        {
            float boilFactor = Mathf.Clamp01((float)((pan.WaterTemperatureCelsius - 80.0) / 20.0));
            float activeBoost = pan.Heat != HeatLevel.Off ? 1.0f : 0.55f;
            simmer = Mathf.Max(simmer, (0.28f + 0.72f * boilFactor) * activeBoost * lidScale);
        }
    }

    private static void StepLoopSource(AudioSource? src, float targetVol)
    {
        if (src == null || src.clip == null) return;
        float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.005f, 0.1f);
        if (targetVol > 0.004f)
        {
            if (!src.isPlaying)
            {
                src.volume = 0f;
                src.Play();
            }
            src.volume = Mathf.MoveTowards(src.volume, targetVol, dt * 1.4f);
        }
        else if (src.isPlaying)
        {
            src.volume = Mathf.MoveTowards(src.volume, 0f, dt * 2.2f);
            if (src.volume <= 0.003f)
            {
                src.volume = 0f;
                src.Stop();
            }
        }
    }

    internal static void StopLoops()
    {
        if (sizzleLoopSource != null && sizzleLoopSource.isPlaying)
        {
            sizzleLoopSource.volume = 0f;
            sizzleLoopSource.Stop();
        }
        if (simmerLoopSource != null && simmerLoopSource.isPlaying)
        {
            simmerLoopSource.volume = 0f;
            simmerLoopSource.Stop();
        }
    }

    internal static void Shutdown()
    {
        StopLoops();
        if (sfxSource != null) sfxSource.Stop();
        if (hostObj != null) UnityEngine.Object.Destroy(hostObj);
        hostObj = null;
        sfxSource = sizzleLoopSource = simmerLoopSource = null;
        if (chopClips != null)
        {
            foreach (var clip in chopClips) UnityEngine.Object.Destroy(clip);
            chopClips = null;
        }
        Release(ref sizzleBurstClip);
        Release(ref sizzleLoopClip);
        Release(ref simmerLoopClip);
        Release(ref stirClip);
        Release(ref plateClip);
        Release(ref packageClip);
        Release(ref pourOilClip);
        Release(ref pourWaterClip);
        Release(ref igniteOnClip);
        Release(ref igniteOffClip);
        initialized = false;
        chopVariant = 0;
        lastChopAt = lastSizzleAt = lastStirAt = lastPourAt = 0f;
    }

    private static void Release(ref AudioClip? clip)
    {
        if (clip != null) UnityEngine.Object.Destroy(clip);
        clip = null;
    }

    // ==================== Procedural DSP Clip Synthesis ====================

    private static void BuildClips()
    {
        chopClips = new[]
        {
            MakeChopClip("dsk_chop_0", 195f, 101),
            MakeChopClip("dsk_chop_1", 220f, 202),
            MakeChopClip("dsk_chop_2", 248f, 303)
        };
        sizzleBurstClip = MakeSizzleBurstClip();
        sizzleLoopClip = MakeSizzleLoopClip();
        simmerLoopClip = MakeSimmerLoopClip();
        stirClip = MakeStirClip();
        plateClip = MakePlateClip();
        packageClip = MakePackageClip();
        pourOilClip = MakePourClip("dsk_pour_oil", baseFreq: 195f, bright: 0.25f, seed: 707);
        pourWaterClip = MakePourClip("dsk_pour_water", baseFreq: 340f, bright: 0.55f, seed: 808);
        igniteOnClip = MakeIgniteClip(on: true);
        igniteOffClip = MakeIgniteClip(on: false);
    }

    private static AudioClip CreateMonoClip(string name, float[] data)
    {
        var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip MakeChopClip(string name, float woodHz, int seed)
    {
        int n = (int)(SampleRate * 0.14f);
        var buf = new float[n];
        var rng = new System.Random(seed);
        float prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float envWood = Mathf.Exp(-t * 42f);
            float envBlade = Mathf.Exp(-t * 165f);
            float envCrunch = Mathf.Exp(-t * 68f) * Mathf.Clamp01(t * 260f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            float hp = white - 0.72f * prev;
            prev = white;

            float wood = Mathf.Sin(2f * Mathf.PI * woodHz * t) * 0.65f
                       + Mathf.Sin(2f * Mathf.PI * (woodHz * 2.13f) * t) * 0.28f;
            float blade = Mathf.Sin(2f * Mathf.PI * 2150f * t) * 0.35f;
            float s = wood * envWood * 0.68f + blade * envBlade * 0.42f + hp * envCrunch * 0.42f;
            buf[i] = Mathf.Clamp(s, -0.95f, 0.95f);
        }
        return CreateMonoClip(name, buf);
    }

    private static AudioClip MakeSizzleBurstClip()
    {
        int n = (int)(SampleRate * 0.88f);
        var buf = new float[n];
        var rng = new System.Random(404);
        float prev1 = 0f, prev2 = 0f;
        float popEnv = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float attack = Mathf.Clamp01(t / 0.014f);
            float decay = Mathf.Exp(-t * 2.85f);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            // Two-pole high-pass gives bright frying-oil sizzle hiss
            float hp1 = white - 0.80f * prev1;
            prev1 = white;
            float hp2 = hp1 - 0.55f * prev2;
            prev2 = hp1;

            // Random hot-oil micro-crackles
            if (rng.NextDouble() < 0.0065)
                popEnv = 0.65f + (float)rng.NextDouble() * 0.55f;
            popEnv *= 0.92f;

            float crackle = popEnv * white * 0.9f;
            float s = (hp2 * 0.52f + crackle * 0.55f) * attack * decay;
            buf[i] = Mathf.Clamp(s, -0.95f, 0.95f);
        }
        return CreateMonoClip("dsk_sizzle_burst", buf);
    }

    private static AudioClip MakeSizzleLoopClip()
    {
        int n = (int)(SampleRate * 2.4f);
        int fade = (int)(SampleRate * 0.16f);
        var raw = new float[n + fade];
        var rng = new System.Random(505);
        float prev1 = 0f, prev2 = 0f;
        float popEnv = 0f;
        for (int i = 0; i < raw.Length; i++)
        {
            float t = i / (float)SampleRate;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            float hp1 = white - 0.82f * prev1;
            prev1 = white;
            float hp2 = hp1 - 0.50f * prev2;
            prev2 = hp1;

            if (rng.NextDouble() < 0.0042)
                popEnv = 0.55f + (float)rng.NextDouble() * 0.65f;
            popEnv *= 0.91f;

            float gentleMod = 0.86f + 0.14f * Mathf.Sin(2f * Mathf.PI * 1.25f * t);
            raw[i] = Mathf.Clamp((hp2 * 0.36f + popEnv * white * 0.58f) * gentleMod, -0.92f, 0.92f);
        }

        // Seamless overlap-add loop crossfade
        var buf = new float[n];
        Array.Copy(raw, 0, buf, 0, n);
        for (int i = 0; i < fade; i++)
        {
            float w = i / (float)fade;
            buf[i] = buf[i] * w + raw[n + i] * (1f - w);
        }
        return CreateMonoClip("dsk_sizzle_loop", buf);
    }

    private static AudioClip MakeSimmerLoopClip()
    {
        int n = (int)(SampleRate * 2.4f);
        int fade = (int)(SampleRate * 0.16f);
        var raw = new float[n + fade];
        var rng = new System.Random(606);

        // Soft warm boiling steam bed
        float lp = 0f;
        for (int i = 0; i < raw.Length; i++)
        {
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = lp * 0.86f + white * 0.14f;
            raw[i] = lp * 0.36f;
        }

        // Sprinkle organic water-bubble bloops (short upward chirp pulses)
        int bubbleCount = 26;
        for (int b = 0; b < bubbleCount; b++)
        {
            int start = rng.Next(0, n - 400);
            int len = rng.Next(240, 520);
            float f0 = 210f + (float)rng.NextDouble() * 170f;
            float f1 = f0 * (1.8f + (float)rng.NextDouble() * 0.7f);
            float amp = 0.22f + (float)rng.NextDouble() * 0.26f;
            float phase = 0f;
            for (int k = 0; k < len && start + k < raw.Length; k++)
            {
                float u = k / (float)len;
                float freq = Mathf.Lerp(f0, f1, u * u);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float env = Mathf.Sin(Mathf.PI * u) * Mathf.Exp(-u * 1.4f);
                raw[start + k] += Mathf.Sin(phase) * env * amp;
            }
        }

        var buf = new float[n];
        Array.Copy(raw, 0, buf, 0, n);
        for (int i = 0; i < fade; i++)
        {
            float w = i / (float)fade;
            buf[i] = Mathf.Clamp(buf[i] * w + raw[n + i] * (1f - w), -0.92f, 0.92f);
        }
        for (int i = fade; i < n; i++)
            buf[i] = Mathf.Clamp(buf[i], -0.92f, 0.92f);
        return CreateMonoClip("dsk_simmer_loop", buf);
    }

    private static AudioClip MakeStirClip()
    {
        int n = (int)(SampleRate * 0.36f);
        var buf = new float[n];
        var rng = new System.Random(707);
        float lp = 0f, prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            float hp = white - 0.7f * prev;
            prev = white;
            lp = lp * 0.80f + hp * 0.20f;

            // Metallic wok scrape + food toss swoosh
            float scrapeEnv = Mathf.Exp(-t * 16f) * Mathf.Clamp01(t / 0.012f);
            float metal = (Mathf.Sin(2f * Mathf.PI * 1380f * t) * 0.45f
                         + Mathf.Sin(2f * Mathf.PI * 2690f * t) * 0.25f) * scrapeEnv * 0.35f;
            float whooshEnv = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.32f)) * Mathf.Exp(-t * 3.2f);
            float toss = lp * whooshEnv * 0.85f;
            buf[i] = Mathf.Clamp(metal + toss, -0.95f, 0.95f);
        }
        return CreateMonoClip("dsk_stir", buf);
    }

    private static AudioClip MakePlateClip()
    {
        int n = (int)(SampleRate * 0.32f);
        var buf = new float[n];
        var rng = new System.Random(808);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            // Ceramic clink harmonics + soft moist food plop
            float ringEnv = Mathf.Exp(-t * 21f);
            float ceramic = (Mathf.Sin(2f * Mathf.PI * 1890f * t) * 0.50f
                           + Mathf.Sin(2f * Mathf.PI * 3195f * t) * 0.32f
                           + Mathf.Sin(2f * Mathf.PI * 4720f * t) * 0.14f) * ringEnv * 0.46f;
            float plopFreq = Mathf.Lerp(185f, 92f, Mathf.Clamp01(t / 0.08f));
            float plop = Mathf.Sin(2f * Mathf.PI * plopFreq * t) * Mathf.Exp(-t * 34f) * 0.42f;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = lp * 0.75f + white * 0.25f;
            float moist = lp * Mathf.Exp(-t * 48f) * 0.25f;
            buf[i] = Mathf.Clamp(ceramic + plop + moist, -0.95f, 0.95f);
        }
        return CreateMonoClip("dsk_plate", buf);
    }

    private static AudioClip MakePackageClip()
    {
        int n = (int)(SampleRate * 0.34f);
        var buf = new float[n];
        var rng = new System.Random(909);
        float prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            float hp = white - 0.78f * prev;
            prev = white;
            // Vacuum air hiss + crisp thermal-seal beep
            float vacEnv = Mathf.Clamp01(t / 0.04f) * Mathf.Exp(-t * 8.5f);
            float beep = t >= 0.17f ? Mathf.Sin(2f * Mathf.PI * 1560f * (t - 0.17f)) * Mathf.Exp(-(t - 0.17f) * 32f) * 0.35f : 0f;
            buf[i] = Mathf.Clamp(hp * vacEnv * 0.45f + beep, -0.95f, 0.95f);
        }
        return CreateMonoClip("dsk_package", buf);
    }

    private static AudioClip MakePourClip(string name, float baseFreq, float bright, int seed)
    {
        int n = (int)(SampleRate * 0.28f);
        var buf = new float[n];
        var rng = new System.Random(seed);
        float lp = 0f;
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float env = Mathf.Clamp01(t / 0.025f) * Mathf.Exp(-t * 7.5f);
            float glugMod = 1f + 0.35f * Mathf.Sin(2f * Mathf.PI * 14f * t);
            float freq = baseFreq * glugMod;
            phase += 2f * Mathf.PI * freq / SampleRate;
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp = lp * (1f - bright) + white * bright;
            float s = (Mathf.Sin(phase) * 0.42f + lp * 0.48f) * env;
            buf[i] = Mathf.Clamp(s, -0.95f, 0.95f);
        }
        return CreateMonoClip(name, buf);
    }

    private static AudioClip MakeIgniteClip(bool on)
    {
        int n = (int)(SampleRate * (on ? 0.20f : 0.09f));
        var buf = new float[n];
        var rng = new System.Random(on ? 1111 : 1212);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SampleRate;
            float click = Mathf.Sin(2f * Mathf.PI * (on ? 3200f : 1900f) * t) * Mathf.Exp(-t * 220f) * 0.55f;
            float whoosh = 0f;
            if (on && t >= 0.02f)
            {
                float u = t - 0.02f;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.88f + white * 0.12f;
                whoosh = (lp * 0.65f + Mathf.Sin(2f * Mathf.PI * 135f * u) * 0.28f)
                    * Mathf.Clamp01(u / 0.02f) * Mathf.Exp(-u * 13f);
            }
            buf[i] = Mathf.Clamp(click + whoosh, -0.95f, 0.95f);
        }
        return CreateMonoClip(on ? "dsk_ignite_on" : "dsk_ignite_off", buf);
    }
}
