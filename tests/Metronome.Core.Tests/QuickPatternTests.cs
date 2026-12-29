using System.Collections.Generic;
using System.Linq;
using Metronome.Core;
using Xunit;

namespace Metronome.Core.Tests;

public class QuickPatternTests
{
    private static IReadOnlyList<BeatConfig> Beats44(params (bool enabled, bool accented)[] slots)
        => slots.Select((s, i) => new BeatConfig(i, s.enabled, s.accented)).ToList();

    // Acceptance test 7: quick patterns change only Enabled and never erase accent flags.
    [Fact]
    public void Apply_PreservesAccentFlags()
    {
        var beats = Beats44((true, true), (true, true), (true, false), (true, true));

        var even = QuickPatterns.Apply(QuickPattern.Even, beats);
        Assert.Equal(new[] { false, true, false, true }, even.Select(b => b.Enabled));
        Assert.Equal(new[] { true, true, false, true }, even.Select(b => b.Accented));

        var odd = QuickPatterns.Apply(QuickPattern.Odd, beats);
        Assert.Equal(new[] { true, false, true, false }, odd.Select(b => b.Enabled));
        Assert.Equal(new[] { true, true, false, true }, odd.Select(b => b.Accented));
    }

    [Fact]
    public void OddIn34_EnablesSlots1And3()
    {
        var beats = MetronomeSettings.Create(120, 3, 4).Beats;
        var odd = QuickPatterns.Apply(QuickPattern.Odd, beats);
        Assert.Equal(new[] { true, false, true }, odd.Select(b => b.Enabled));
    }

    [Fact]
    public void EvenIn34_EnablesOnlySlot2()
    {
        var beats = MetronomeSettings.Create(120, 3, 4).Beats;
        var even = QuickPatterns.Apply(QuickPattern.Even, beats);
        Assert.Equal(new[] { false, true, false }, even.Select(b => b.Enabled));
    }

    [Fact]
    public void FirstOnly_EnablesOnlySlot1()
    {
        var beats = MetronomeSettings.Create(120, 5, 4).Beats;
        var first = QuickPatterns.Apply(QuickPattern.FirstOnly, beats);
        Assert.Equal(new[] { true, false, false, false, false }, first.Select(b => b.Enabled));
    }

    [Fact]
    public void Detect_RecognizesQuickPatterns_AndCustom()
    {
        Assert.Equal(QuickPattern.All, QuickPatterns.Detect(Beats44((true, false), (true, false), (true, false), (true, false))));
        Assert.Equal(QuickPattern.Odd, QuickPatterns.Detect(Beats44((true, false), (false, false), (true, false), (false, false))));
        Assert.Equal(QuickPattern.Even, QuickPatterns.Detect(Beats44((false, false), (true, false), (false, false), (true, false))));
        Assert.Equal(QuickPattern.FirstOnly, QuickPatterns.Detect(Beats44((true, false), (false, false), (false, false), (false, false))));
        Assert.Equal(QuickPattern.Custom, QuickPatterns.Detect(Beats44((true, false), (true, false), (false, false), (false, false))));
    }

    [Fact]
    public void Detect_AllMuted_IsCustom()
    {
        Assert.Equal(QuickPattern.Custom, QuickPatterns.Detect(Beats44((false, false), (false, false), (false, false), (false, false))));
    }

    [Fact]
    public void ManualEdit_BecomesCustom_WhenNotMatching()
    {
        var beats = QuickPatterns.Apply(QuickPattern.All, MetronomeSettings.Create(120, 4, 4).Beats);
        var edited = beats.Select(b => b.Index == 1 ? b with { Enabled = false } : b).ToList();
        Assert.Equal(QuickPattern.Custom, QuickPatterns.Detect(edited));
    }
}
