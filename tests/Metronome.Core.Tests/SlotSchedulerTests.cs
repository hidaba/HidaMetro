using System;
using System.Collections.Generic;
using System.Linq;
using Metronome.Core;
using Xunit;

namespace Metronome.Core.Tests;

public class SlotSchedulerTests
{
    private const int Sr = 48_000;

    // Acceptance test 1: 4/4, 120 BPM, quarter -> slots at 0, 0.5, 1.0, 1.5 s (within 1 sample).
    [Fact]
    public void Four4_120_SlotStarts_MatchExactTimes()
    {
        var scheduler = new SlotScheduler(Sr, MetronomeSettings.CreateDefault());
        long[] expected = { 0, 24_000, 48_000, 72_000, 96_000, 120_000 };

        for (int k = 0; k < expected.Length; k++)
        {
            var slot = scheduler.NextSlot();
            Assert.True(Math.Abs(slot.StartSample - expected[k]) <= 1,
                $"Slot {k}: atteso {expected[k]}, ottenuto {slot.StartSample}");
            Assert.Equal(k % 4, slot.SlotIndex);
        }
    }

    // Acceptance test 2: Odd pattern -> audible clicks only on slots 1 and 3.
    [Fact]
    public void OddPattern_AudibleOnlyOnSlots1And3()
    {
        var settings = MetronomeSettings.Create(120, 4, 4, enabled: new[] { true, false, true, false });
        var scheduler = new SlotScheduler(Sr, settings);

        for (int bar = 0; bar < 3; bar++)
        {
            for (int i = 0; i < 4; i++)
            {
                var slot = scheduler.NextSlot();
                Assert.Equal(i, slot.SlotIndex);
                Assert.Equal(i is 0 or 2, slot.Beat.Enabled); // every slot emitted, muting is per-slot
            }
        }
    }

    // Acceptance test 3: Even pattern -> first audible click on slot 2, slot 1 never audible.
    [Fact]
    public void EvenPattern_FirstAudibleIsSlot2_NeverSlot1()
    {
        var settings = MetronomeSettings.Create(120, 4, 4, enabled: new[] { false, true });
        var scheduler = new SlotScheduler(Sr, settings);

        var slots = Enumerable.Range(0, 16).Select(_ => scheduler.NextSlot()).ToList();
        Assert.Equal(1, slots.First(s => s.Beat.Enabled).SlotIndex);
        Assert.DoesNotContain(slots, s => s.SlotIndex == 0 && s.Beat.Enabled);
    }

    // Acceptance test 4: 3/4, only beat 1 -> one click every three slots.
    [Fact]
    public void Three4_FirstOnly_OneClickEveryThreeSlots()
    {
        var settings = MetronomeSettings.Create(120, 3, 4, enabled: new[] { true, false, false });
        var scheduler = new SlotScheduler(Sr, settings);

        var slots = Enumerable.Range(0, 9).Select(_ => scheduler.NextSlot()).ToList();
        var audible = slots.Where(s => s.Beat.Enabled).ToList();
        Assert.Equal(new[] { 0, 3, 6 }, audible.Select(s => (int)((s.StartSample) / 24_000)).ToArray());
    }

    // Acceptance test 5: 6/8, 60 BPM, dotted quarter, ON only 1 and 4 -> clicks 1 s apart, 2 s bar.
    [Fact]
    public void Compound_68_60_DottedQuarter_ClicksAt0And1s_Bar2s()
    {
        var settings = MetronomeSettings.Create(
            60, 6, 8, TempoUnit.DottedQuarter,
            enabled: new[] { true, false, false, true, false, false });
        var scheduler = new SlotScheduler(Sr, settings);

        var slots = Enumerable.Range(0, 12).Select(_ => scheduler.NextSlot()).ToList();
        var audible = slots.Where(s => s.Beat.Enabled).ToList();

        // One eighth = 1/3 s = 16000 samples; bar = 6 * 16000 = 96000 = 2 s.
        Assert.Equal(new long[] { 0, 48_000, 96_000, 144_000 }, audible.Select(s => s.StartSample).ToArray());
        Assert.True(Math.Abs(slots[6].StartSample - 96_000) <= 1); // next bar starts exactly at 2 s
    }

    // Acceptance test 9: fractional frames-per-slot produce no cumulative drift over 10 minutes.
    [Fact]
    public void NoProgressiveDrift_TenMinutes_FractionalFramesPerSlot()
    {
        // 127 BPM -> framesPerSlot = 48000 * 60 / 127 = 22677.1653... (non-integer)
        var settings = MetronomeSettings.Create(127, 4, 4);
        var scheduler = new SlotScheduler(Sr, settings);
        double frames = TempoMath.FramesPerSlot(Sr, settings);
        Assert.NotEqual(Math.Round(frames), frames); // ensure the value really is fractional

        int totalSlots = (int)(600.0 * 127 / 60.0); // 10 minutes worth of slots
        long last = 0;
        for (int k = 0; k < totalSlots; k++)
        {
            var slot = scheduler.NextSlot();
            double ideal = k * frames;
            Assert.True(Math.Abs(slot.StartSample - ideal) <= 1.0,
                $"Slot {k}: drift {slot.StartSample - ideal} campioni");
            if (k > 0) Assert.True(slot.StartSample > last, "Gli slot devono essere strettamente crescenti");
            last = slot.StartSample;
        }
    }

    // Acceptance test 8: BPM change during play -> applied from next slot, phase preserved, no duplicates.
    [Fact]
    public void BpmChange_AppliesFromNextSlot_PreservesPhase_NoDuplicates()
    {
        var scheduler = new SlotScheduler(Sr, MetronomeSettings.CreateDefault()); // 120 BPM

        Assert.Equal(0, scheduler.NextSlot().StartSample);
        Assert.Equal(24_000, scheduler.NextSlot().StartSample);

        // Queue 60 BPM mid-bar; the next slot must keep its scheduled time (old tempo),
        // the one after uses the new spacing (48000 samples).
        scheduler.RequestSettings(MetronomeSettings.Create(60, 4, 4));
        var third = scheduler.NextSlot();
        Assert.Equal(48_000, third.StartSample);
        Assert.Equal(2, third.SlotIndex); // bar position preserved, not restarted

        var fourth = scheduler.NextSlot();
        Assert.Equal(96_000, fourth.StartSample); // 60 BPM spacing
        Assert.Equal(3, fourth.SlotIndex);
        Assert.Equal(60, scheduler.Current.Bpm);
    }

    // Acceptance test 8 (patterns): pattern change mid-bar applies from next slot, index continuity.
    [Fact]
    public void PatternChange_AppliesFromNextSlot_NoDuplicateNoSkip()
    {
        var scheduler = new SlotScheduler(Sr, MetronomeSettings.CreateDefault()); // all ON

        var slots = new List<SlotEvent> { scheduler.NextSlot(), scheduler.NextSlot() };
        Assert.Equal(new[] { 0, 1 }, slots.Select(s => s.SlotIndex));
        Assert.All(slots, s => Assert.True(s.Beat.Enabled));

        // Switch to "only 2 and 4" mid-bar.
        scheduler.RequestSettings(MetronomeSettings.Create(120, 4, 4, enabled: new[] { false, true }));
        var third = scheduler.NextSlot();
        slots.Add(third);
        Assert.Equal(2, third.SlotIndex);      // index continues in the bar
        Assert.False(third.Beat.Enabled);      // new pattern already applied
        Assert.Equal(48_000, third.StartSample);

        var fourth = scheduler.NextSlot();
        slots.Add(fourth);
        Assert.Equal(3, fourth.SlotIndex);
        Assert.True(fourth.Beat.Enabled);

        // Strictly increasing start times, each slot index emitted exactly once per bar.
        Assert.Equal(new[] { 0, 1, 2, 3 }, slots.Select(s => s.SlotIndex).ToArray());
        Assert.Equal(new long[] { 0, 24_000, 48_000, 72_000 }, slots.Select(s => s.StartSample).ToArray());
    }

    // Acceptance test 11: 4/4 -> 7/8 meter change takes effect at the next bar, exactly 7 slots.
    [Fact]
    public void MeterChange_AppliedAtNextBar_ExactlySevenSlots()
    {
        var scheduler = new SlotScheduler(Sr, MetronomeSettings.CreateDefault()); // 4/4

        scheduler.NextSlot(); // slot 1
        scheduler.NextSlot(); // slot 2

        scheduler.RequestSettings(MetronomeSettings.Create(120, 7, 8));

        // Remaining slots of the current 4/4 bar: indices 2 and 3 still in 4/4.
        Assert.Equal(2, scheduler.NextSlot().SlotIndex);
        Assert.Equal(4, scheduler.Current.Numerator);
        Assert.Equal(3, scheduler.NextSlot().SlotIndex);

        // New bar: exactly 7 slots in 7/8, indices 0..6.
        var newBar = Enumerable.Range(0, 7).Select(_ => scheduler.NextSlot()).ToList();
        Assert.Equal(7, scheduler.Current.Numerator);
        Assert.Equal(Enumerable.Range(0, 7), newBar.Select(s => s.SlotIndex));
        Assert.All(newBar, s => Assert.True(s.Beat.Index >= 0 && s.Beat.Index < 7)); // beats rebuilt for 7 slots

        // 7/8 timing: eighth slots at 120 BPM = 0.25 s = 12000 samples.
        for (int k = 1; k < newBar.Count; k++)
            Assert.Equal(12_000, newBar[k].StartSample - newBar[k - 1].StartSample);
    }

    // Acceptance test 13: Stop + Start restarts from slot 1 with no leftover events.
    [Fact]
    public void Reset_RestartsFromSlotOne()
    {
        var scheduler = new SlotScheduler(Sr, MetronomeSettings.CreateDefault());
        for (int i = 0; i < 5; i++) scheduler.NextSlot();

        scheduler.Reset();
        var slot = scheduler.NextSlot();
        Assert.Equal(0, slot.SlotIndex);
        Assert.Equal(0, slot.StartSample);
        Assert.False(scheduler.HasPending);
    }

    [Fact]
    public void MutedSlots_StillAdvanceTheGrid()
    {
        // All beats muted: the scheduler keeps emitting every slot with Enabled=false.
        var settings = MetronomeSettings.Create(120, 4, 4, enabled: new[] { false });
        var scheduler = new SlotScheduler(Sr, settings);

        var slots = Enumerable.Range(0, 8).Select(_ => scheduler.NextSlot()).ToList();
        Assert.Equal(new long[] { 0, 24_000, 48_000, 72_000, 96_000, 120_000, 144_000, 168_000 },
            slots.Select(s => s.StartSample).ToArray());
        Assert.All(slots, s => Assert.False(s.Beat.Enabled));
    }

    [Fact]
    public void PendingMeterChange_InsideBar_IsDeferred()
    {
        var scheduler = new SlotScheduler(Sr, MetronomeSettings.CreateDefault());
        var slot1 = scheduler.NextSlot();
        scheduler.RequestSettings(MetronomeSettings.Create(120, 3, 4));
        Assert.True(scheduler.HasPending);

        var slot2 = scheduler.NextSlot();
        Assert.Equal(1, slot2.SlotIndex);
        Assert.Equal(4, scheduler.Current.Numerator); // still 4/4 mid-bar
        Assert.True(slot2.StartSample > slot1.StartSample);
    }

    [Fact]
    public void RequestSettings_ValidatesInput()
    {
        var scheduler = new SlotScheduler(Sr, MetronomeSettings.CreateDefault());
        var invalid = MetronomeSettings.CreateDefault() with { Bpm = 500 };
        Assert.Throws<MetronomeValidationException>(() => scheduler.RequestSettings(invalid));
    }
}
