namespace Metronome.Core;

/// <summary>Musical unit the BPM refers to.</summary>
public enum TempoUnit
{
    /// <summary>Quarter note (1/4). Length in quarter notes: 1.0.</summary>
    Quarter,

    /// <summary>Eighth note (1/8). Length in quarter notes: 0.5.</summary>
    Eighth,

    /// <summary>Dotted quarter note (1/4.). Length in quarter notes: 1.5.</summary>
    DottedQuarter,
}

public static class TempoUnitExtensions
{
    /// <summary>Length of the unit expressed in quarter notes.</summary>
    public static double QuarterNotes(this TempoUnit unit) => unit switch
    {
        TempoUnit.Quarter => 1.0,
        TempoUnit.Eighth => 0.5,
        TempoUnit.DottedQuarter => 1.5,
        _ => throw new ArgumentOutOfRangeException(nameof(unit)),
    };

    public static string ToDisplayString(this TempoUnit unit) => unit switch
    {
        TempoUnit.Quarter => "1/4 (quarto)",
        TempoUnit.Eighth => "1/8 (ottavo)",
        TempoUnit.DottedQuarter => "1/4. (quarto puntato)",
        _ => unit.ToString(),
    };
}
