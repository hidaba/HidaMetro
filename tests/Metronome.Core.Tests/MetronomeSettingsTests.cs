using System;
using Metronome.Core;
using Xunit;

namespace Metronome.Core.Tests;

public class MetronomeSettingsTests
{
    [Fact]
    public void Default_MatchesSpec()
    {
        var s = MetronomeSettings.CreateDefault();
        Assert.Equal(120, s.Bpm);
        Assert.Equal(4, s.Numerator);
        Assert.Equal(4, s.Denominator);
        Assert.Equal(TempoUnit.Quarter, s.TempoUnit);
        Assert.Equal(4, s.Beats.Count);
        Assert.All(s.Beats, b => Assert.True(b.Enabled));
        Assert.True(s.Beats[0].Accented);
        Assert.False(s.Beats[1].Accented);
        Assert.Equal(SoundCatalog.WoodId, s.NormalSoundId);
        Assert.Equal(0.6, s.MasterVolume);
        Assert.Equal(AccentMode.Both, s.AccentMode);
        Assert.Equal(4.0, s.AccentGainDb);
        s.Validate(); // must not throw
    }

    [Theory]
    [InlineData(19)]
    [InlineData(301)]
    [InlineData(-1)]
    public void Bpm_OutOfRange_Throws(int bpm)
        => Assert.Throws<MetronomeValidationException>(() => MetronomeSettings.Create(bpm, 4, 4).Validate());

    [Theory]
    [InlineData(0, 4)]
    [InlineData(13, 4)]
    [InlineData(4, 3)]
    [InlineData(4, 32)]
    public void InvalidMeter_Throws(int num, int den)
        => Assert.Throws<MetronomeValidationException>(() => MetronomeSettings.Create(120, num, den).Validate());

    [Fact]
    public void UnknownSoundId_Throws()
    {
        var s = MetronomeSettings.Create(120, 4, 4) with { NormalSoundId = "laser" };
        Assert.Throws<MetronomeValidationException>(() => s.Validate());
    }

    [Fact]
    public void InvalidVolumeOrGain_Throws()
    {
        Assert.Throws<MetronomeValidationException>(() =>
            (MetronomeSettings.CreateDefault() with { MasterVolume = 1.5 }).Validate());
        Assert.Throws<MetronomeValidationException>(() =>
            (MetronomeSettings.CreateDefault() with { AccentGainDb = 20 }).Validate());
    }

    [Fact]
    public void AccentGainLinear_MatchesDecibels()
    {
        var s0 = MetronomeSettings.CreateDefault() with { AccentGainDb = 0 };
        Assert.Equal(1.0, s0.AccentGainLinear, 6);

        var s6 = MetronomeSettings.CreateDefault() with { AccentGainDb = 6 };
        Assert.Equal(Math.Pow(10, 0.3), s6.AccentGainLinear, 6);

        var s12 = MetronomeSettings.CreateDefault() with { AccentGainDb = 12 };
        Assert.Equal(3.981, s12.AccentGainLinear, 2);
    }

    [Fact]
    public void AllBeatsMuted_IsDetected()
    {
        var s = MetronomeSettings.Create(120, 4, 4, enabled: new[] { false });
        Assert.True(s.AllBeatsMuted);
        Assert.False(MetronomeSettings.CreateDefault().AllBeatsMuted);
    }

    [Fact]
    public void WithMeter_PreservesEnabledWhereSensible_ResetsAccentsToSuggested()
    {
        var original = MetronomeSettings.Create(120, 4, 4, enabled: new[] { true, false, true, false });
        var changed = original.WithMeter(6, 8);

        Assert.Equal(6, changed.Beats.Count);
        Assert.Equal(new[] { true, false, true, false, true, true }, changed.Beats.Select(b => b.Enabled).ToArray());
        Assert.Equal(new[] { true, false, false, true, false, false }, changed.Beats.Select(b => b.Accented).ToArray());
        Assert.Equal(TempoUnit.DottedQuarter, changed.TempoUnit);
        changed.Validate();
    }

    [Fact]
    public void WithMeter_Shrinking_TruncatesOverflowSlots()
    {
        var original = MetronomeSettings.Create(120, 7, 8);
        var changed = original.WithMeter(3, 4);
        Assert.Equal(3, changed.Beats.Count);
        Assert.Equal(new[] { 0, 1, 2 }, changed.Beats.Select(b => b.Index).ToArray());
    }
}

public class TapTempoTests
{
    [Fact]
    public void SteadyTaps_At120_Estimate120()
    {
        var tap = new TapTempoEstimator();
        for (int i = 0; i <= 5; i++) tap.Tap(i * 0.5);
        Assert.Equal(120, tap.EstimateBpm());
    }

    [Fact]
    public void MedianRejectsOutliers()
    {
        var tap = new TapTempoEstimator();
        // Intervals: 0.5, 0.5, 0.35 (accidental rush), 0.5, 0.5 -> median 0.5 -> 120 BPM.
        double t = 0;
        foreach (double interval in new[] { 0.5, 0.5, 0.35, 0.5, 0.5 })
        {
            tap.Tap(t);
            t += interval;
        }
        tap.Tap(t);
        Assert.Equal(120, tap.EstimateBpm());
    }

    [Fact]
    public void TooFastTaps_AreIgnored()
    {
        var tap = new TapTempoEstimator();
        tap.Tap(0);
        tap.Tap(0.5);
        tap.Tap(0.6); // 0.1 s interval: ignored as glitch
        Assert.Equal(1, tap.IntervalCount);
        Assert.Equal(120, tap.EstimateBpm());
    }

    [Fact]
    public void Inactivity_ResetsHistory()
    {
        var tap = new TapTempoEstimator();
        tap.Tap(0);
        tap.Tap(0.5);
        Assert.Equal(120, tap.EstimateBpm());

        tap.Tap(5.0); // 4.5 s of inactivity -> history cleared
        Assert.Null(tap.EstimateBpm());
    }

    [Fact]
    public void SingleTap_NoEstimate()
    {
        var tap = new TapTempoEstimator();
        tap.Tap(0);
        Assert.Null(tap.EstimateBpm());
    }

    [Fact]
    public void Estimate_StaysInsideBpmRange()
    {
        var tap = new TapTempoEstimator();
        tap.Tap(0);
        tap.Tap(1.9); // 31.5 BPM, valid
        int? bpm = tap.EstimateBpm();
        Assert.NotNull(bpm);
        Assert.InRange(bpm!.Value, MetronomeSettings.MinBpm, MetronomeSettings.MaxBpm);
    }
}
