using System;

namespace ProbablyStolenCooking.Integration;

// Pure 2D horizontal slide between the counter (left) and kitchen (right).
// Keeps height and width scale at 1.0 everywhere so there is zero perspective distortion.
internal readonly struct CornerView
{
    private readonly double shift;
    internal readonly float Left,Right;
    internal CornerView(double fraction,bool kitchen)
    {
        double f=Math.Clamp(fraction,0,1);
        float joint=(float)(1.0-2.0*f);
        shift=kitchen ? -2.0*(1.0-f) : 2.0*f;
        Left=kitchen ? joint : -1f;
        Right=kitchen ? 1f : joint;
    }
    internal (float U,float Height) Column(double screen)
    {
        double u=screen+shift;
        return ((float)((u+1.0)*.5),1f);
    }
    internal (float X,float Y,float WidthScale,float HeightScale) Project(float x,float y)
    {
        return ((float)(x-shift*960.0),y,1f,1f);
    }
}

internal sealed class TurnClock
{
    // Smooth human head-turn feel: gradual acceleration -> steady cruise -> cushioned deceleration.
    internal const double Duration = .48;
    private const double Ramp = .34;
    internal int Frames { get; private set; }
    internal double Seconds { get; private set; }
    internal bool Finished => Seconds >= Duration;
    internal double Fraction
    {
        get
        {
            double t = Math.Clamp(Seconds / Duration, 0.0, 1.0);
            if (t <= 0.0) return 0.0;
            if (t >= 1.0) return 1.0;
            double v = 1.0 / (1.0 - Ramp);
            if (t < Ramp)
                return v * (0.5 * t - (Ramp / (2.0 * Math.PI)) * Math.Sin(Math.PI * t / Ramp));
            if (t <= 1.0 - Ramp)
                return v * (0.5 * Ramp + (t - Ramp));
            double s = t - (1.0 - Ramp);
            return v * (1.0 - 1.5 * Ramp + 0.5 * s + (Ramp / (2.0 * Math.PI)) * Math.Sin(Math.PI * s / Ramp));
        }
    }
    internal void Step(double delta)
    {
        // Never skip through the slide on shader warmup, GC or a long load.
        Seconds = Math.Min(Duration, Seconds + Math.Clamp(delta, 0, 1.0 / 20));
        Frames++;
    }
}
