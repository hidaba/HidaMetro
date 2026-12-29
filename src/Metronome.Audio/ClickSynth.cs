using System;
using Metronome.Core;

namespace Metronome.Audio;

/// <summary>
/// Offline synthesis of the click timbres. Everything is generated once before playback:
/// the audio thread only reads precomputed float buffers (no I/O, no allocation).
/// All sounds are short, with attack/decay envelopes and normalized peaks to avoid clipping.
/// </summary>
public static class ClickSynth
{
    private const double PeakLevel = 0.9;

    public static float[] Synthesize(string soundId, int sampleRate)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        return soundId switch
        {
            SoundCatalog.WoodId => Wood(sampleRate),
            SoundCatalog.ClickId => DigitalClick(sampleRate),
            SoundCatalog.BeepId => Beep(sampleRate),
            SoundCatalog.BellId => Bell(sampleRate),
            SoundCatalog.HiHatId => HiHat(sampleRate),
            _ => throw new ArgumentException($"Unknown sound id '{soundId}'.", nameof(soundId)),
        };
    }

    /// <summary>Wood block: low-mid resonant body plus a tiny broadband transient.</summary>
    public static float[] Wood(int sampleRate)
    {
        int n = (int)(sampleRate * 0.06);
        var buffer = new float[n];
        var noise = new Random(1);
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / sampleRate;
            double v =
                Math.Sin(2 * Math.PI * 1180 * t) * Math.Exp(-t / 0.008) +
                0.5 * Math.Sin(2 * Math.PI * 2860 * t + 0.3) * Math.Exp(-t / 0.005) +
                0.25 * (noise.NextDouble() * 2 - 1) * Math.Exp(-t / 0.0018);
            buffer[i] = (float)v;
        }
        return Finish(buffer, sampleRate);
    }

    /// <summary>Digital click: extremely short high-frequency transient.</summary>
    public static float[] DigitalClick(int sampleRate)
    {
        int n = Math.Max(1, (int)(sampleRate * 0.015));
        var buffer = new float[n];
        var noise = new Random(2);
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / sampleRate;
            double v =
                Math.Sin(2 * Math.PI * 2500 * t) * Math.Exp(-t / 0.0015) +
                0.6 * (noise.NextDouble() * 2 - 1) * Math.Exp(-t / 0.0008);
            buffer[i] = (float)v;
        }
        return Finish(buffer, sampleRate);
    }

    /// <summary>Beep: clean 880 Hz tone with fast attack and smooth decay.</summary>
    public static float[] Beep(int sampleRate)
    {
        int n = (int)(sampleRate * 0.11);
        var buffer = new float[n];
        const double attack = 0.003;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / sampleRate;
            double env = (t < attack ? t / attack : 1.0) * Math.Exp(-Math.Max(0, t - attack) / 0.03);
            buffer[i] = (float)(Math.Sin(2 * Math.PI * 880 * t) * env);
        }
        return Finish(buffer, sampleRate);
    }

    /// <summary>Bell: three inharmonic partials with different decays, short tail.</summary>
    public static float[] Bell(int sampleRate)
    {
        int n = (int)(sampleRate * 0.20);
        var buffer = new float[n];
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / sampleRate;
            double v =
                Math.Sin(2 * Math.PI * 1046.5 * t) * Math.Exp(-t / 0.050) +
                0.6 * Math.Sin(2 * Math.PI * 2616 * t + 0.4) * Math.Exp(-t / 0.030) +
                0.35 * Math.Sin(2 * Math.PI * 3920 * t + 0.9) * Math.Exp(-t / 0.018);
            buffer[i] = (float)v;
        }
        return Finish(buffer, sampleRate);
    }

    /// <summary>Rim / hi-hat: high-passed noise burst with very fast decay.</summary>
    public static float[] HiHat(int sampleRate)
    {
        int n = (int)(sampleRate * 0.05);
        var buffer = new float[n];
        var noise = new Random(3);
        double prevIn = 0, prevOut = 0;
        const double a = 0.7; // one-pole high-pass coefficient
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / sampleRate;
            double x = noise.NextDouble() * 2 - 1;
            double y = a * (prevOut + x - prevIn);
            prevIn = x;
            prevOut = y;
            buffer[i] = (float)(y * Math.Exp(-t / 0.010));
        }
        return Finish(buffer, sampleRate);
    }

    /// <summary>Applies micro fades (anti edge-click) and then normalizes to a safe peak.</summary>
    private static float[] Finish(float[] buffer, int sampleRate)
    {
        // Fades first, normalization after: the reported peak is the real playback peak.
        int fadeIn = Math.Max(1, Math.Min((int)(sampleRate * 0.0005), buffer.Length / 4));
        int fadeOut = Math.Max(1, Math.Min((int)(sampleRate * 0.001), buffer.Length / 4));
        for (int i = 0; i < fadeIn; i++)
            buffer[i] *= (float)i / fadeIn;
        for (int i = 0; i < fadeOut; i++)
            buffer[buffer.Length - 1 - i] *= (float)i / fadeOut;

        double peak = 0;
        for (int i = 0; i < buffer.Length; i++)
            peak = Math.Max(peak, Math.Abs(buffer[i]));

        if (peak > 1e-9)
        {
            float scale = (float)(PeakLevel / peak);
            for (int i = 0; i < buffer.Length; i++)
                buffer[i] *= scale;
        }

        return buffer;
    }
}
