using System;
using System.Runtime.InteropServices;
using System.Threading;
using Metronome.Core;
using NAudio.Wave;

namespace Metronome.Audio;

/// <summary>
/// Continuous sample generator (the musical clock consumer). The output device pulls
/// samples through <see cref="Read"/>: slot start times come from <see cref="SlotScheduler"/>
/// as absolute sample indices, precomputed click buffers are mixed into the stream, and
/// muted slots still advance the grid.
///
/// Contract:
/// - <see cref="Read"/> never allocates, never blocks and never touches disk.
/// - Musical settings changes are applied by the scheduler at slot/bar boundaries.
/// - Master volume/mute are applied immediately (volatile fields, no device restart).
/// - <see cref="Reset"/> / <see cref="Flush"/> are called from the control thread only
///   while the device is stopped or being (re)started.
/// </summary>
public sealed class MetronomeSampleProvider : IWaveProvider
{
    private const int ScratchFrames = 8192;

    private readonly SlotScheduler _scheduler;
    private readonly ClickCache _cache;
    private readonly float[] _scratch = new float[ScratchFrames];
    private readonly float[] _carry; // tails of clicks crossing a buffer boundary

    private SlotEvent? _nextSlot;
    private long _position; // absolute rendered sample count

    private float _masterVolume = (float)MetronomeSettings.DefaultVolume;
    private bool _muted;

    public MetronomeSampleProvider(ClickCache cache, SlotScheduler scheduler)
    {
        if (cache.SampleRate != scheduler.SampleRate)
            throw new ArgumentException("Cache and scheduler sample rates must match.");
        _cache = cache;
        _scheduler = scheduler;
        _carry = new float[cache.MaxClickFrames];
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(cache.SampleRate, 1);
    }

    public WaveFormat WaveFormat { get; }

    /// <summary>Absolute rendered sample position (audio-thread written, UI-readable).</summary>
    public long Position => Interlocked.Read(ref _position);

    /// <summary>Most recently passed slot (0-based), or -1 before the first slot. Read by the UI indicator.</summary>
    public int LastSlotIndex { get; private set; } = -1;

    /// <summary>Absolute start sample of <see cref="LastSlotIndex"/>.</summary>
    public long LastSlotStartSample { get; private set; }

    public int SampleRate => _cache.SampleRate;

    /// <summary>Applies master volume/mute immediately, without restarting the device.</summary>
    public void ApplyMasterVolume(double volume, bool muted)
    {
        _masterVolume = (float)Math.Clamp(volume, MetronomeSettings.MinVolume, MetronomeSettings.MaxVolume);
        _muted = muted;
    }

    /// <summary>Restarts from sample 0 / slot 1 (used on Start).</summary>
    public void Reset()
    {
        _position = 0;
        _nextSlot = null;
        LastSlotIndex = -1;
        LastSlotStartSample = 0;
        Array.Clear(_carry, 0, _carry.Length);
        Array.Clear(_scratch, 0, _scratch.Length);
    }

    /// <summary>Drops any pending event and tail so Stop leaves no ghost click (used on Stop).</summary>
    public void Flush()
    {
        _nextSlot = null;
        Array.Clear(_carry, 0, _carry.Length);
    }

    public int Read(Span<byte> buffer)
    {
        int totalFrames = buffer.Length / sizeof(float);
        if (totalFrames <= 0) return 0;

        int done = 0;
        while (done < totalFrames)
        {
            int frames = Math.Min(totalFrames - done, ScratchFrames);
            RenderChunk(frames);
            MemoryMarshal.Cast<float, byte>(_scratch.AsSpan(0, frames))
                .CopyTo(buffer.Slice(done * sizeof(float)));
            done += frames;
        }
        return done * sizeof(float);
    }

    public int Read(byte[] buffer, int offset, int count)
        => Read(buffer.AsSpan(offset, count));

    private void RenderChunk(int frames)
    {
        Array.Clear(_scratch, 0, frames);

        // Add the tail carried over from the previous chunk (clicks crossing the boundary),
        // then shift the carry buffer left by `frames`.
        int carryUsed = Math.Min(frames, _carry.Length);
        for (int i = 0; i < carryUsed; i++)
            _scratch[i] += _carry[i];
        Array.Copy(_carry, carryUsed, _carry, 0, _carry.Length - carryUsed);
        Array.Clear(_carry, _carry.Length - carryUsed, carryUsed);

        long end = _position + frames;
        _nextSlot ??= _scheduler.NextSlot();

        while (_nextSlot.Value.StartSample < end)
        {
            var slot = _nextSlot.Value;
            LastSlotIndex = slot.SlotIndex;
            LastSlotStartSample = slot.StartSample;

            // Muted slots advance the grid silently; volume 0 renders no signal at all.
            if (slot.Beat.Enabled && !_muted && _masterVolume > 0f)
                MixClick(slot, (int)(slot.StartSample - _position), frames);

            _nextSlot = _scheduler.NextSlot();
        }

        // Master volume with a soft limiter to keep peaks safe (no clipping).
        float volume = _masterVolume;
        for (int i = 0; i < frames; i++)
            _scratch[i] = SoftClip(_scratch[i] * volume);

        _position = end;
    }

    private void MixClick(in SlotEvent slot, int offset, int frames)
    {
        var settings = _scheduler.Current;
        bool accented = slot.Beat.Accented;
        bool useAccentTimbre = accented && settings.AccentMode is AccentMode.Timbre or AccentMode.Both;
        bool useAccentGain = accented && settings.AccentMode is AccentMode.Volume or AccentMode.Both;

        string soundId = useAccentTimbre ? settings.AccentSoundId : settings.NormalSoundId;
        float gain = useAccentGain ? (float)settings.AccentGainLinear : 1f;

        float[] click = _cache.Get(soundId);
        for (int i = 0; i < click.Length; i++)
        {
            int pos = offset + i;
            float sample = click[i] * gain;
            if (pos < frames)
                _scratch[pos] += sample;
            else if (pos - frames < _carry.Length)
                _carry[pos - frames] += sample;
        }
    }

    /// <summary>Soft knee above 0.8: keeps accents loud without hard clipping.</summary>
    internal static float SoftClip(float x)
    {
        const float knee = 0.8f;
        float abs = Math.Abs(x);
        if (abs <= knee) return x;
        return Math.Sign(x) * (knee + (1f - knee) * MathF.Tanh((abs - knee) / (1f - knee)));
    }
}
