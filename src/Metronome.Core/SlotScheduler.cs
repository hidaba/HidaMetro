using System;

namespace Metronome.Core;

/// <summary>
/// One slot of the time grid, scheduled at an absolute sample position.
/// Muted slots are emitted too: the clock never skips them.
/// </summary>
/// <param name="StartSample">Absolute sample index where the slot starts.</param>
/// <param name="SlotIndex">0-based position inside the bar.</param>
/// <param name="Beat">Snapshot of the beat configuration when the slot was scheduled.</param>
public readonly record struct SlotEvent(long StartSample, int SlotIndex, BeatConfig Beat);

/// <summary>
/// Sample-index based slot scheduler. This is the musical clock: slot start positions are
/// computed from an anchor sample and the exact (fractional) frames-per-slot value, so
/// rounding never accumulates (no drift even after hours of playback).
///
/// Concurrency contract:
/// - <see cref="NextSlot"/> is called only by the audio/render thread.
/// - <see cref="RequestSettings"/> may be called from any thread: it publishes an immutable
///   snapshot with a single reference assignment, applied later at a documented boundary
///   (next slot, or next bar start when the meter changes).
/// - <see cref="Reset"/> is called only while playback is stopped or before it starts.
/// </summary>
public sealed class SlotScheduler
{
    private readonly int _sampleRate;
    private MetronomeSettings _settings;
    private volatile MetronomeSettings? _pending;

    private long _anchorSample;      // sample position of ordinal 0
    private long _ordinal;           // slots emitted since the anchor
    private double _framesPerSlot;   // exact fractional slot length
    private int _barSlot;            // current 0-based slot inside the bar

    public SlotScheduler(int sampleRate, MetronomeSettings settings)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        _sampleRate = sampleRate;
        _settings = settings.Validate();
        _framesPerSlot = TempoMath.FramesPerSlot(sampleRate, _settings);
    }

    public int SampleRate => _sampleRate;
    public MetronomeSettings Current => _settings;
    public bool HasPending => _pending is not null;
    public double FramesPerSlot => _framesPerSlot;
    public long AnchorSample => _anchorSample;
    public long Ordinal => _ordinal;
    public int BarSlot => _barSlot;

    /// <summary>
    /// Queues a new immutable snapshot. It takes effect:
    /// - at the next slot (tempo, pattern, sounds, accents: musical phase preserved), or
    /// - at the start of the next bar when numerator/denominator change.
    /// </summary>
    public void RequestSettings(MetronomeSettings next) => _pending = next.Validate();

    public void ClearPending() => _pending = null;

    /// <summary>Restarts the grid from slot 1 of a bar. Used on Start and after Stop.</summary>
    public void Reset(MetronomeSettings? settings = null, long anchorSample = 0)
    {
        if (settings is not null)
        {
            _settings = settings.Validate();
        }
        _pending = null;
        _anchorSample = anchorSample;
        _ordinal = 0;
        _barSlot = 0;
        _framesPerSlot = TempoMath.FramesPerSlot(_sampleRate, _settings);
    }

    /// <summary>Absolute start sample of a slot ordinal relative to the current anchor.</summary>
    public long SampleForOrdinal(long ordinal)
        => _anchorSample + (long)Math.Round(ordinal * _framesPerSlot, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Emits the next slot (audible or muted) and advances the grid. Slot positions come
    /// from a single multiplication from the anchor, so fractional frames-per-slot values
    /// produce at most half-a-sample of rounding error, never a progressive drift.
    /// </summary>
    public SlotEvent NextSlot()
    {
        long start = SampleForOrdinal(_ordinal);
        int slotIndex = _barSlot;

        var pending = _pending;
        if (pending is not null)
        {
            bool meterChanged = pending.Numerator != _settings.Numerator
                             || pending.Denominator != _settings.Denominator;

            // Meter changes wait for the next bar; everything else applies from this slot.
            if (!meterChanged || slotIndex == 0)
            {
                _settings = pending;
                _pending = null;
                // Re-anchor: this slot keeps its already-scheduled time (phase preserved),
                // the following slots use the new frames-per-slot.
                _anchorSample = start;
                _ordinal = 0;
                _framesPerSlot = TempoMath.FramesPerSlot(_sampleRate, _settings);
            }
        }

        var beat = _settings.Beats[slotIndex];
        _ordinal++;
        _barSlot = (slotIndex + 1) % _settings.Numerator;
        return new SlotEvent(start, slotIndex, beat);
    }
}
