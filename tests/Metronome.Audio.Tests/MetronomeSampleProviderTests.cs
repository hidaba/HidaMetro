using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Metronome.Core;
using Xunit;

namespace Metronome.Audio.Tests;

/// <summary>
/// Offline rendering tests: the provider is pulled like the WASAPI device would, without any
/// audio hardware. Click onsets are located in the rendered PCM and compared with the ideal
/// musical grid. These tests also cover acceptance criteria 1-6, 10, 13 and 14.
/// </summary>
public class MetronomeSampleProviderTests
{
    private const int Sr = 48_000;
    private const double OnsetToleranceSeconds = 0.003; // fade-in + envelope attack
    private const int OnsetToleranceSamples = (int)(Sr * OnsetToleranceSeconds);

    private static MetronomeSampleProvider CreateProvider(MetronomeSettings settings)
    {
        var cache = new ClickCache(Sr);
        var scheduler = new SlotScheduler(Sr, settings);
        var provider = new MetronomeSampleProvider(cache, scheduler);
        provider.Reset();
        provider.ApplyMasterVolume(settings.MasterVolume, muted: false);
        return provider;
    }

    private static float[] Render(MetronomeSampleProvider provider, double seconds, int chunkBytes = 8192)
    {
        int frames = (int)Math.Round(provider.SampleRate * seconds);
        var bytes = new byte[frames * sizeof(float)];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int want = Math.Min(chunkBytes, bytes.Length - offset);
            int got = provider.Read(bytes, offset, want);
            Assert.True(got > 0, "Read must always make progress");
            offset += got;
        }
        var data = new float[frames];
        Buffer.BlockCopy(bytes, 0, data, 0, frames * sizeof(float));
        return data;
    }

    private static float[] RenderIrregular(MetronomeSampleProvider provider, double seconds, int seed)
    {
        var random = new Random(seed);
        int frames = (int)Math.Round(provider.SampleRate * seconds);
        var bytes = new byte[frames * sizeof(float)];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int want = random.Next(25, 900) * sizeof(float); // irregular, frame-aligned chunks
            int got = provider.Read(bytes, offset, Math.Min(want, bytes.Length - offset));
            offset += got;
        }
        var data = new float[frames];
        Buffer.BlockCopy(bytes, 0, data, 0, frames * sizeof(float));
        return data;
    }

    /// <summary>
    /// Rising-edge onset detection with hysteresis re-arming during silence and a minimum
    /// distance between onsets (zero crossings inside a click must not re-trigger).
    /// </summary>
    private static List<int> FindOnsets(float[] data, double threshold = 0.02, double rearm = 0.004,
        int minDistanceSamples = 4_800) // 100 ms: test grids never place clicks closer than 250 ms
    {
        var onsets = new List<int>();
        bool armed = true;
        for (int i = 0; i < data.Length; i++)
        {
            float abs = Math.Abs(data[i]);
            if (armed && abs > threshold && (onsets.Count == 0 || i - onsets[^1] >= minDistanceSamples))
            {
                onsets.Add(i);
                armed = false;
            }
            else if (!armed && abs < rearm && i - onsets[^1] >= minDistanceSamples / 2)
            {
                armed = true;
            }
        }
        return onsets;
    }

    private static void AssertOnsetsNear(IReadOnlyList<int> actual, IReadOnlyList<long> expectedSamples)
    {
        Assert.Equal(expectedSamples.Count, actual.Count);
        for (int i = 0; i < expectedSamples.Count; i++)
            Assert.True(Math.Abs(actual[i] - expectedSamples[i]) <= OnsetToleranceSamples,
                $"Onset {i}: atteso ~{expectedSamples[i]}, trovato {actual[i]}");
    }

    private static double MaxAbsBetween(float[] data, int from, int to)
        => data.Skip(from).Take(to - from).Select(Math.Abs).DefaultIfEmpty(0).Max();

    // ---- Acceptance 1: 4/4 120 BPM quarter -> clicks at 0, 0.5, 1.0, 1.5 s ----
    [Fact]
    public void Render_44_120_AllOn_ClicksOnTheHalfSecondGrid()
    {
        var provider = CreateProvider(MetronomeSettings.CreateDefault());
        var data = Render(provider, 2.05);
        var onsets = FindOnsets(data);
        AssertOnsetsNear(onsets, new long[] { 0, 24_000, 48_000, 72_000, 96_000 });
    }

    // ---- Acceptance 2: Odd pattern -> clicks only on slots 1 and 3 ----
    [Fact]
    public void Render_44_OddPattern_ClicksOnlyOnSlots1And3()
    {
        var settings = MetronomeSettings.Create(120, 4, 4, enabled: new[] { true, false, true, false });
        var data = Render(CreateProvider(settings), 2.05);
        var onsets = FindOnsets(data);

        AssertOnsetsNear(onsets, new long[] { 0, 48_000, 96_000 });
        // Muted slots stay silent while the grid advances.
        Assert.True(MaxAbsBetween(data, 24_000, 26_000) < 1e-4);
        Assert.True(MaxAbsBetween(data, 72_000, 74_000) < 1e-4);
    }

    // ---- Acceptance 3: Even pattern -> first click on slot 2, never on slot 1 ----
    [Fact]
    public void Render_44_EvenPattern_FirstClickOnSlot2_NeverSlot1()
    {
        var settings = MetronomeSettings.Create(120, 4, 4, enabled: new[] { false, true });
        var data = Render(CreateProvider(settings), 2.05);
        var onsets = FindOnsets(data);

        AssertOnsetsNear(onsets, new long[] { 24_000, 72_000 });
        // Spec 7: play with a muted first slot must NOT insert an artificial click at time zero.
        Assert.True(MaxAbsBetween(data, 0, 23_000) < 1e-4);
    }

    // ---- Acceptance 4: 3/4 only beat 1 -> one click per bar ----
    [Fact]
    public void Render_34_FirstOnly_OneClickPerBar()
    {
        var settings = MetronomeSettings.Create(120, 3, 4, enabled: new[] { true, false, false });
        var data = Render(CreateProvider(settings), 3.05);
        var onsets = FindOnsets(data);

        // 3/4 at 120 = 1.5 s per bar.
        AssertOnsetsNear(onsets, new long[] { 0, 72_000, 144_000 });
    }

    // ---- Acceptance 5: 6/8 60 BPM dotted quarter, ON 1 and 4 -> clicks 1 s apart, 2 s bars ----
    [Fact]
    public void Render_68_60_DottedQuarter_ClicksAt0And1s()
    {
        var settings = MetronomeSettings.Create(
            60, 6, 8, TempoUnit.DottedQuarter,
            enabled: new[] { true, false, false, true, false, false });
        var data = Render(CreateProvider(settings), 4.05);
        var onsets = FindOnsets(data);

        AssertOnsetsNear(onsets, new long[] { 0, 48_000, 96_000, 144_000, 192_000 });
    }

    // ---- Acceptance 6 (volume part): accent gain raises only the accented audible clicks ----
    [Fact]
    public void Render_AccentVolume_BoostsOnlyAccentedSlot()
    {
        var beats = Enumerable.Range(0, 4)
            .Select(i => new BeatConfig(i, Enabled: true, Accented: i == 0))
            .ToList();
        var settings = MetronomeSettings.CreateDefault() with
        {
            Beats = beats,
            MasterVolume = 0.25,
            AccentMode = AccentMode.Volume,
            AccentGainDb = 6.0,
        };

        var data = Render(CreateProvider(settings), 1.05);

        double accentedPeak = MaxAbsBetween(data, 0, 4_000);
        double normalPeak = MaxAbsBetween(data, 24_000, 28_000);

        // +6 dB ~= x2 linear gain (soft limiter is inactive at these levels).
        Assert.InRange(accentedPeak / normalPeak, 1.85, 2.15);
    }

    // ---- Acceptance 6 (timbre part): accent timbre changes only the accented click ----
    [Fact]
    public void Render_AccentTimbre_ChangesOnlyAccentedSlot()
    {
        var beats = Enumerable.Range(0, 4)
            .Select(i => new BeatConfig(i, Enabled: true, Accented: i == 0))
            .ToList();
        var settings = MetronomeSettings.CreateDefault() with
        {
            Beats = beats,
            NormalSoundId = SoundCatalog.WoodId,
            AccentSoundId = SoundCatalog.BellId,
            AccentMode = AccentMode.Timbre,
            MasterVolume = 0.5,
        };

        var data = Render(CreateProvider(settings), 1.05);

        // The bell rings much longer than the wood: 120 ms after the onset there is still
        // signal on the accented slot but not on a normal one.
        int tailOffset = (int)(Sr * 0.12);
        double accentedTail = MaxAbsBetween(data, tailOffset, tailOffset + 2_000);
        double normalTail = MaxAbsBetween(data, 24_000 + tailOffset, 24_000 + tailOffset + 2_000);

        Assert.True(accentedTail > 0.005, $"coda accento troppo debole: {accentedTail}");
        Assert.True(normalTail < 0.0005, $"coda legno troppo lunga: {normalTail}");
    }

    [Fact]
    public void AccentFlagOnMutedBeat_ProducesNoAudio()
    {
        var beats = new List<BeatConfig>
        {
            new(0, Enabled: false, Accented: true), // accent stored but muted
            new(1, Enabled: true, Accented: false),
            new(2, Enabled: true, Accented: false),
            new(3, Enabled: true, Accented: false),
        };
        var settings = MetronomeSettings.CreateDefault() with
        {
            Beats = beats,
            AccentMode = AccentMode.Both,
            AccentSoundId = SoundCatalog.BellId,
            AccentGainDb = 12,
        };

        var data = Render(CreateProvider(settings), 0.6);
        Assert.True(MaxAbsBetween(data, 0, 23_000) < 1e-4, "un accento su battito muto non deve suonare");
        Assert.True(MaxAbsBetween(data, 24_000, 25_000) > 0.01, "il battito attivo deve suonare");
    }

    // ---- Acceptance 14: volume 0 -> silence, but the timeline keeps advancing ----
    [Fact]
    public void VolumeZero_Silent_ButTimelineAdvances()
    {
        var provider = CreateProvider(MetronomeSettings.CreateDefault());
        provider.ApplyMasterVolume(0.0, muted: false);

        // 1.95 s: four slots (0..3) have started, without wrapping into the next bar.
        var data = Render(provider, 1.95);
        Assert.All(data, sample => Assert.Equal(0f, sample));

        // Slots kept passing under the playhead even with no audio.
        Assert.True(provider.LastSlotIndex >= 3, $"LastSlotIndex = {provider.LastSlotIndex}");
    }

    [Fact]
    public void Mute_Silent_ButTimelineAdvances()
    {
        var provider = CreateProvider(MetronomeSettings.CreateDefault());
        provider.ApplyMasterVolume(0.8, muted: true);
        var data = Render(provider, 1.05);
        Assert.All(data, sample => Assert.Equal(0f, sample));
        Assert.True(provider.LastSlotIndex >= 1);
    }

    // ---- Acceptance 10 (offline analogue): pull-based rendering is independent of chunk sizes/timing ----
    [Fact]
    public void Rendering_IsIndependentFromChunkSizes()
    {
        var settings = MetronomeSettings.Create(127, 7, 8, TempoUnit.Quarter);

        var regular = Render(CreateProvider(settings), 2.0, chunkBytes: 4096);
        var small = Render(CreateProvider(settings), 2.0, chunkBytes: 400);   // 100-frame chunks
        var odd = Render(CreateProvider(settings), 2.0, chunkBytes: 3996);    // non power-of-two
        var irregular = RenderIrregular(CreateProvider(settings), 2.0, seed: 7);

        Assert.Equal(regular, small);
        Assert.Equal(regular, odd);
        Assert.Equal(regular, irregular);
    }

    // ---- Acceptance 10: the audio timeline lives on the pulling thread only.
    // Rendering runs on a worker while the caller ("UI thread") is blocked:
    // onsets must still land exactly on the musical grid. ----
    [Fact]
    public void Render_OnWorkerThread_WhileCallerBlocked_GridStaysExact()
    {
        var provider = CreateProvider(MetronomeSettings.CreateDefault());
        float[]? data = null;

        var worker = new Thread(() => data = Render(provider, 2.2, chunkBytes: 4800));
        worker.Start();

        // Simulate a stalled UI thread: the audio path must not need it.
        Thread.Sleep(300);
        worker.Join(TimeSpan.FromSeconds(10));

        Assert.NotNull(data);
        var onsets = FindOnsets(data!);
        AssertOnsetsNear(onsets, new long[] { 0, 24_000, 48_000, 72_000, 96_000 });
    }

    // ---- Acceptance 13: Stop+Start (scheduler.Reset + provider.Reset, as AudioEngine does)
    // restarts from slot 1 with identical output, no ghosts ----
    [Fact]
    public void ResetAfterStop_RestartsIdenticallyFromSlot1()
    {
        var scheduler = new SlotScheduler(Sr, MetronomeSettings.CreateDefault());
        var provider = new MetronomeSampleProvider(new ClickCache(Sr), scheduler);
        provider.Reset();
        provider.ApplyMasterVolume(0.6, false);

        var firstRun = Render(provider, 1.05);

        // Stop: engine halts the device and flushes the tail (no ghost clicks).
        provider.Flush();
        // Start: scheduler and provider are both restarted (see AudioEngine.Start).
        scheduler.Reset();
        provider.Reset();
        Assert.Equal(-1, provider.LastSlotIndex);

        var secondRun = Render(provider, 1.05);
        Assert.Equal(firstRun, secondRun);
        var onsets = FindOnsets(secondRun);
        AssertOnsetsNear(onsets, new long[] { 0, 24_000, 48_000 }); // 1.05 s contains slots 1-3
    }

    [Fact]
    public void ClickTails_CrossBufferBoundaries_WithoutTruncation()
    {
        // Render with tiny chunks: bell tails must survive across boundaries exactly as in one big read.
        var settings = MetronomeSettings.CreateDefault() with
        {
            NormalSoundId = SoundCatalog.BellId,
            AccentSoundId = SoundCatalog.BellId,
            MasterVolume = 1.0,
        };

        var big = Render(CreateProvider(settings), 2.0, chunkBytes: 96_000);
        var tiny = Render(CreateProvider(settings), 2.0, chunkBytes: 1_024);
        Assert.Equal(big, tiny);

        // The bell tail after the last onset must contain energy (not truncated at a boundary).
        double tail = MaxAbsBetween(tiny, 72_000 + 2_000, 72_000 + 6_000);
        Assert.True(tail > 0.001, "la coda del clic viene troncata al confine del buffer");
    }

    [Fact]
    public void AllSlotsMuted_GridStillAdvances()
    {
        var settings = MetronomeSettings.Create(120, 4, 4, enabled: new[] { false });
        var provider = CreateProvider(settings);
        var data = Render(provider, 1.95);

        Assert.All(data, sample => Assert.Equal(0f, sample));
        Assert.True(provider.LastSlotIndex >= 3);
    }

    [Fact]
    public void HighBpm_OverlappingClicks_StayWithinSafeRange()
    {
        // 300 BPM in 1/16 slots: clicks overlap; the soft limiter must keep peaks <= 1.0.
        var settings = MetronomeSettings.Create(300, 4, 4, TempoUnit.Eighth) with { MasterVolume = 1.0 };
        var data = Render(CreateProvider(settings), 0.6, chunkBytes: 2048);

        double peak = data.Max(v => Math.Abs((double)v));
        Assert.True(peak <= 1.0, $"peak {peak} oltre 1.0: clipping");
        Assert.True(peak > 0.5, $"peak {peak} inatteso");
    }

    [Fact]
    public void SettingsChangeDuringRender_AppliesAtSlotBoundary()
    {
        var scheduler = new SlotScheduler(Sr, MetronomeSettings.CreateDefault());
        var cache = new ClickCache(Sr);
        var provider = new MetronomeSampleProvider(cache, scheduler);
        provider.Reset();
        provider.ApplyMasterVolume(0.6, false);

        var firstSecond = Render(provider, 1.0); // slots 1 and 2 at 120 BPM

        // New tempo requested mid-stream: takes effect from the next slot, grid stays continuous.
        scheduler.RequestSettings(MetronomeSettings.Create(60, 4, 4));
        var secondPart = Render(provider, 2.0);

        var onsets = FindOnsets(secondPart);
        // In the second window: slot 3 at 0.0 s (old grid), slot 4 at 0.5 s (old spacing to boundary),
        // then 1.0 s spacing at 60 BPM: onsets at 0, 0.5, 1.5 s.
        AssertOnsetsNear(onsets, new long[] { 0, 24_000, 72_000 });
        Assert.NotEmpty(firstSecond);
    }
}
