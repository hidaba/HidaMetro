using System;
using System.Collections.Generic;
using System.Linq;
using Metronome.Core;

namespace Metronome.Audio;

/// <summary>
/// Precomputed PCM buffers for every catalog sound at a fixed sample rate.
/// Built once (before playback); the audio callback only reads from it.
/// </summary>
public sealed class ClickCache
{
    private readonly Dictionary<string, float[]> _buffers;

    public ClickCache(int sampleRate)
    {
        SampleRate = sampleRate;
        _buffers = SoundCatalog.All.ToDictionary(
            s => s.Id,
            s => ClickSynth.Synthesize(s.Id, sampleRate));
    }

    public int SampleRate { get; }

    /// <summary>Length in frames of the longest cached click (used to size the tail carry buffer).</summary>
    public int MaxClickFrames => _buffers.Values.Max(b => b.Length);

    public float[] Get(string soundId)
        => _buffers.TryGetValue(soundId, out var buffer)
            ? buffer
            : throw new ArgumentException($"Sound '{soundId}' is not in the cache.", nameof(soundId));

    public bool Contains(string soundId) => _buffers.ContainsKey(soundId);
}
