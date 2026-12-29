using System;
using Metronome.Core;
using Xunit;

namespace Metronome.Core.Tests;

public class TempoMathTests
{
    [Fact]
    public void SlotDuration_44_120_Quarter_Is_HalfSecond()
    {
        double seconds = TempoMath.SlotDurationSeconds(120, 4, TempoUnit.Quarter);
        Assert.Equal(0.5, seconds, precision: 9);
    }

    [Fact]
    public void SlotDuration_68_60_DottedQuarter_Is_OneThirdSecond()
    {
        double seconds = TempoMath.SlotDurationSeconds(60, 8, TempoUnit.DottedQuarter);
        Assert.Equal(1.0 / 3.0, seconds, precision: 9);
    }

    [Fact]
    public void FramesPerSlot_MatchesFormula()
    {
        double frames = TempoMath.FramesPerSlot(48000, 120, 4, TempoUnit.Quarter);
        Assert.Equal(24000.0, frames, precision: 6);
    }

    [Fact]
    public void FramesPerSlot_EighthUnit_IsDoubleOfQuarter()
    {
        // BPM refers to the unit: with an eighth-note unit at the same BPM,
        // a written quarter slot lasts twice as long.
        double quarter = TempoMath.FramesPerSlot(48000, 90, 4, TempoUnit.Quarter);
        double eighth = TempoMath.FramesPerSlot(48000, 90, 4, TempoUnit.Eighth);
        Assert.Equal(quarter * 2.0, eighth, precision: 6);
    }

    [Fact]
    public void BarDuration_68_DottedQuarter_60bpm_IsTwoSeconds()
    {
        double bar = TempoMath.BarDurationSeconds(60, 6, 8, TempoUnit.DottedQuarter);
        Assert.Equal(2.0, bar, precision: 9);
    }

    [Fact]
    public void InvalidInputs_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TempoMath.SlotDurationSeconds(0, 4, TempoUnit.Quarter));
        Assert.Throws<ArgumentOutOfRangeException>(() => TempoMath.FramesPerSlot(-1, 120, 4, TempoUnit.Quarter));
    }
}

public class MeterDefaultsTests
{
    [Fact]
    public void SimpleMeters_SuggestQuarterUnit_AndFirstBeatAccent()
    {
        Assert.Equal(TempoUnit.Quarter, MeterDefaults.SuggestTempoUnit(4, 4));
        Assert.Equal(TempoUnit.Quarter, MeterDefaults.SuggestTempoUnit(3, 4));
        Assert.Equal(TempoUnit.Quarter, MeterDefaults.SuggestTempoUnit(7, 8));

        var accents = MeterDefaults.SuggestAccents(4, 4);
        Assert.Equal(new[] { true, false, false, false }, accents);
    }

    [Fact]
    public void CompoundMeters_SuggestDottedQuarter_AndGroupAccents()
    {
        Assert.Equal(TempoUnit.DottedQuarter, MeterDefaults.SuggestTempoUnit(6, 8));
        Assert.Equal(TempoUnit.DottedQuarter, MeterDefaults.SuggestTempoUnit(9, 8));
        Assert.Equal(TempoUnit.DottedQuarter, MeterDefaults.SuggestTempoUnit(12, 8));

        Assert.Equal(new[] { true, false, false, true, false, false }, MeterDefaults.SuggestAccents(6, 8));
        Assert.Equal(
            new[] { true, false, false, true, false, false, true, false, false },
            MeterDefaults.SuggestAccents(9, 8));
        Assert.Equal(
            new[] { true, false, false, true, false, false, true, false, false, true, false, false },
            MeterDefaults.SuggestAccents(12, 8));
    }
}
