using System.Collections.Generic;
using System.Linq;

namespace Metronome.Core;

/// <summary>Quick beat patterns. They only change <c>Enabled</c>, never the accent flags.</summary>
public enum QuickPattern
{
    All,
    Odd,
    Even,
    FirstOnly,
    Custom,
}

public static class QuickPatterns
{
    /// <summary>Applies a quick pattern to the current beats, preserving Accented flags.</summary>
    public static IReadOnlyList<BeatConfig> Apply(QuickPattern pattern, IReadOnlyList<BeatConfig> current)
        => current
            .Select(b => b with { Enabled = IsEnabledFor(pattern, b.Index, current.Count) })
            .ToList();

    /// <summary>Detects which quick pattern (if any) matches the given beats.</summary>
    public static QuickPattern Detect(IReadOnlyList<BeatConfig> beats)
    {
        if (beats.Count == 0) return QuickPattern.Custom;
        if (Matches(QuickPattern.All, beats)) return QuickPattern.All;
        if (Matches(QuickPattern.FirstOnly, beats)) return QuickPattern.FirstOnly;
        if (Matches(QuickPattern.Odd, beats)) return QuickPattern.Odd;
        if (Matches(QuickPattern.Even, beats)) return QuickPattern.Even;
        return QuickPattern.Custom;
    }

    public static bool Matches(QuickPattern pattern, IReadOnlyList<BeatConfig> beats)
        => pattern != QuickPattern.Custom && beats.All(b => b.Enabled == IsEnabledFor(pattern, b.Index, beats.Count));

    private static bool IsEnabledFor(QuickPattern pattern, int index, int count) => pattern switch
    {
        QuickPattern.All => true,
        // Displayed numbers are 1-based: "odd" = slots 1, 3, 5... (0-based even indices).
        QuickPattern.Odd => index % 2 == 0,
        QuickPattern.Even => index % 2 == 1,
        QuickPattern.FirstOnly => index == 0,
        _ => true,
    };
}
