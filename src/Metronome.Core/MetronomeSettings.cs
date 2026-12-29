using System;
using System.Collections.Generic;
using System.Linq;

namespace Metronome.Core;

/// <summary>
/// Immutable snapshot of the whole metronome state. Snapshots are handed to the audio
/// engine so the audio thread never mutates shared state (no race conditions).
/// </summary>
public sealed record MetronomeSettings(
    int Bpm,
    int Numerator,
    int Denominator,
    TempoUnit TempoUnit,
    IReadOnlyList<BeatConfig> Beats,
    string NormalSoundId,
    string AccentSoundId,
    double MasterVolume,
    AccentMode AccentMode,
    double AccentGainDb)
{
    public const int MinBpm = 20;
    public const int MaxBpm = 300;
    public const int DefaultBpm = 120;
    public const int MinNumerator = 1;
    public const int MaxNumerator = 12;
    public const double MinVolume = 0.0;
    public const double MaxVolume = 1.0;
    public const double DefaultVolume = 0.6;
    public const double MinAccentGainDb = 0.0;
    public const double MaxAccentGainDb = 12.0;
    public const double DefaultAccentGainDb = 4.0;

    public static readonly int[] AllowedDenominators = { 2, 4, 8, 16 };

    /// <summary>Linear amplitude gain derived from <see cref="AccentGainDb"/>.</summary>
    public double AccentGainLinear => DecibelsToLinear(AccentGainDb);

    public static double DecibelsToLinear(double db) => Math.Pow(10.0, db / 20.0);

    /// <summary>True when every slot is muted (visual-count exercise).</summary>
    public bool AllBeatsMuted => Beats.Count > 0 && Beats.All(b => !b.Enabled);

    public MetronomeSettings Validate()
    {
        if (Bpm < MinBpm || Bpm > MaxBpm)
            throw new MetronomeValidationException($"BPM {Bpm} fuori intervallo [{MinBpm}, {MaxBpm}].");
        if (Numerator < MinNumerator || Numerator > MaxNumerator)
            throw new MetronomeValidationException($"Numeratore {Numerator} fuori intervallo [{MinNumerator}, {MaxNumerator}].");
        if (!AllowedDenominators.Contains(Denominator))
            throw new MetronomeValidationException($"Denominatore {Denominator} non ammesso (2, 4, 8, 16).");
        if (!Enum.IsDefined(TempoUnit))
            throw new MetronomeValidationException($"Unita di tempo non valida: {TempoUnit}.");
        if (Beats is null)
            throw new MetronomeValidationException("Configurazione battiti mancante.");
        if (Beats.Count != Numerator)
            throw new MetronomeValidationException($"Attesi {Numerator} slot, trovati {Beats.Count}.");
        for (int i = 0; i < Beats.Count; i++)
        {
            if (Beats[i].Index != i)
                throw new MetronomeValidationException($"Indice slot {Beats[i].Index} incoerente in posizione {i}.");
        }
        if (!SoundCatalog.Contains(NormalSoundId))
            throw new MetronomeValidationException($"Suono normale sconosciuto: '{NormalSoundId}'.");
        if (!SoundCatalog.Contains(AccentSoundId))
            throw new MetronomeValidationException($"Suono accento sconosciuto: '{AccentSoundId}'.");
        if (MasterVolume < MinVolume || MasterVolume > MaxVolume)
            throw new MetronomeValidationException($"Volume {MasterVolume} fuori intervallo [0, 1].");
        if (!Enum.IsDefined(AccentMode))
            throw new MetronomeValidationException($"Modalita accento non valida: {AccentMode}.");
        if (AccentGainDb < MinAccentGainDb || AccentGainDb > MaxAccentGainDb)
            throw new MetronomeValidationException($"Gain accento {AccentGainDb} dB fuori intervallo [0, 12].");
        return this;
    }

    /// <summary>Re-indexes the beat list so Index always matches the position.</summary>
    public static IReadOnlyList<BeatConfig> NormalizeBeats(IEnumerable<BeatConfig> beats)
        => beats.Select((b, i) => b with { Index = i }).ToList();

    public MetronomeSettings WithBeats(IReadOnlyList<BeatConfig> beats)
        => this with { Beats = NormalizeBeats(beats) };

    /// <summary>
    /// Builds settings for a meter, filling slots with sensible values.
    /// </summary>
    public static MetronomeSettings Create(
        int bpm,
        int numerator,
        int denominator,
        TempoUnit? unit = null,
        IReadOnlyList<bool>? enabled = null,
        IReadOnlyList<bool>? accented = null,
        string normalSoundId = SoundCatalog.WoodId,
        string accentSoundId = SoundCatalog.WoodId,
        double masterVolume = DefaultVolume,
        AccentMode accentMode = AccentMode.Both,
        double accentGainDb = DefaultAccentGainDb)
    {
        var resolvedUnit = unit ?? MeterDefaults.SuggestTempoUnit(numerator, denominator);
        var accents = accented ?? MeterDefaults.SuggestAccents(numerator, denominator);
        var beats = Enumerable.Range(0, numerator)
            .Select(i => new BeatConfig(
                i,
                enabled is null || enabled.Count == 0 ? true : enabled[i % enabled.Count],
                i < accents.Count && accents[i]))
            .ToList();

        return new MetronomeSettings(
            bpm, numerator, denominator, resolvedUnit, beats,
            normalSoundId, accentSoundId, masterVolume, accentMode, accentGainDb);
    }

    /// <summary>Spec default: 120 BPM, 4/4, quarter unit, all ON, only slot 1 accented, wood, 60%, Both, moderate gain.</summary>
    public static MetronomeSettings CreateDefault() => Create(DefaultBpm, 4, 4);

    /// <summary>
    /// Changes the time signature: keeps Enabled flags for the slots that still exist,
    /// adds new slots as enabled, applies the suggested accents and the smart BPM unit.
    /// </summary>
    public MetronomeSettings WithMeter(int numerator, int denominator)
    {
        var accents = MeterDefaults.SuggestAccents(numerator, denominator);
        var beats = Enumerable.Range(0, numerator)
            .Select(i => new BeatConfig(
                i,
                i < Beats.Count ? Beats[i].Enabled : true,
                i < accents.Count && accents[i]))
            .ToList();

        return this with
        {
            Numerator = numerator,
            Denominator = denominator,
            Beats = beats,
            TempoUnit = MeterDefaults.SuggestTempoUnit(numerator, denominator),
        };
    }
}
