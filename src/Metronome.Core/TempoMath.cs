using System;

namespace Metronome.Core;

/// <summary>
/// Deterministic tempo math. Given a BPM referred to a musical unit and a slot length
/// written by the time-signature denominator:
/// <code>
/// slotDurationSeconds = (60 / BPM) * (4 / denominator) / unitQuarterNotes
/// framesPerSlot       = sampleRate * slotDurationSeconds
/// </code>
/// </summary>
public static class TempoMath
{
    public static double SlotDurationSeconds(int bpm, int denominator, TempoUnit unit)
    {
        if (bpm <= 0) throw new ArgumentOutOfRangeException(nameof(bpm));
        if (denominator <= 0) throw new ArgumentOutOfRangeException(nameof(denominator));
        return (60.0 / bpm) * (4.0 / denominator) / unit.QuarterNotes();
    }

    public static double FramesPerSlot(int sampleRate, int bpm, int denominator, TempoUnit unit)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        return sampleRate * SlotDurationSeconds(bpm, denominator, unit);
    }

    public static double FramesPerSlot(int sampleRate, MetronomeSettings settings)
        => FramesPerSlot(sampleRate, settings.Bpm, settings.Denominator, settings.TempoUnit);

    /// <summary>Duration of a whole bar in seconds.</summary>
    public static double BarDurationSeconds(int bpm, int numerator, int denominator, TempoUnit unit)
        => numerator * SlotDurationSeconds(bpm, denominator, unit);
}
