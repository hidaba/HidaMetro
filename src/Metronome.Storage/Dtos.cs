using System.Collections.Generic;
using Metronome.Core;

namespace Metronome.Storage;

/// <summary>Serializable beat slot.</summary>
public sealed class BeatDto
{
    public int Index { get; set; }
    public bool Enabled { get; set; }
    public bool Accented { get; set; }
}

/// <summary>Serializable settings snapshot. Enums are stored as strings for schema stability.</summary>
public sealed class MetronomeSettingsDto
{
    public int Bpm { get; set; } = MetronomeSettings.DefaultBpm;
    public int Numerator { get; set; } = 4;
    public int Denominator { get; set; } = 4;
    public TempoUnit TempoUnit { get; set; } = TempoUnit.Quarter;
    public List<BeatDto> Beats { get; set; } = new();
    public string NormalSoundId { get; set; } = SoundCatalog.WoodId;
    public string AccentSoundId { get; set; } = SoundCatalog.WoodId;
    public double MasterVolume { get; set; } = MetronomeSettings.DefaultVolume;
    public AccentMode AccentMode { get; set; } = AccentMode.Both;
    public double AccentGainDb { get; set; } = MetronomeSettings.DefaultAccentGainDb;
}

/// <summary>A named preset.</summary>
public sealed class PresetDto
{
    public string Name { get; set; } = string.Empty;
    public MetronomeSettingsDto Settings { get; set; } = new();
}

public sealed class SettingsFile
{
    public int Version { get; set; } = AppStorage.SchemaVersion;
    public MetronomeSettingsDto? Settings { get; set; }
}

public sealed class PresetFile
{
    public int Version { get; set; } = AppStorage.SchemaVersion;
    public List<PresetDto> Presets { get; set; } = new();
}
