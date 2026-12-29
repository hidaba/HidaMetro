using System.Collections.Generic;

namespace Metronome.Core;

/// <summary>Suggested defaults for a time signature (always user-editable).</summary>
public static class MeterDefaults
{
    /// <summary>
    /// Smart default BPM unit: dotted quarter for compound meters (6/8, 9/8, 12/8),
    /// plain quarter otherwise.
    /// </summary>
    public static TempoUnit SuggestTempoUnit(int numerator, int denominator)
        => IsCompound(numerator, denominator) ? TempoUnit.DottedQuarter : TempoUnit.Quarter;

    /// <summary>A meter is compound when the denominator is 8 and the numerator is a multiple of 3 (&gt; 3).</summary>
    public static bool IsCompound(int numerator, int denominator)
        => denominator == 8 && numerator >= 6 && numerator % 3 == 0;

    /// <summary>
    /// Suggested accents: first beat for simple meters; 1-4 for 6/8, 1-4-7 for 9/8,
    /// 1-4-7-10 for 12/8 (i.e. every group of three eighth slots in compound meters).
    /// </summary>
    public static IReadOnlyList<bool> SuggestAccents(int numerator, int denominator)
    {
        var accents = new bool[numerator];
        if (numerator <= 0) return accents;

        if (IsCompound(numerator, denominator))
        {
            for (int i = 0; i < numerator; i += 3) accents[i] = true;
        }
        else
        {
            accents[0] = true;
        }
        return accents;
    }
}
