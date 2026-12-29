using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Metronome.Core;

namespace Metronome.Storage;

/// <summary>
/// Local JSON persistence in %APPDATA%/Metronome: last settings and named presets.
/// Missing, corrupt or invalid files never throw: settings fall back to defaults
/// (the broken file is kept with a .corrupt suffix for inspection) and preset lists
/// fall back to empty. Writes are atomic (temp file + replace).
/// </summary>
public sealed class AppStorage
{
    public const int SchemaVersion = 1;
    public const int MaxPresetNameLength = 60;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public AppStorage(string? directory = null)
    {
        Directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Metronome");
    }

    public string Directory { get; }

    private string SettingsPath => Path.Combine(Directory, "settings.json");
    private string PresetsPath => Path.Combine(Directory, "presets.json");

    // ---------- settings ----------

    public MetronomeSettings LoadSettings()
    {
        try
        {
            var file = ReadJson<SettingsFile>(SettingsPath);
            if (file?.Settings is not null)
                return FromDto(file.Settings); // throws when invalid -> caught below
        }
        catch (Exception ex) when (ex is JsonException or MetronomeValidationException or IOException)
        {
            Quarantine(SettingsPath);
        }
        return MetronomeSettings.CreateDefault();
    }

    public void SaveSettings(MetronomeSettings settings)
    {
        WriteJson(SettingsPath, new SettingsFile { Version = SchemaVersion, Settings = ToDto(settings) });
    }

    // ---------- presets ----------

    public IReadOnlyList<(string Name, MetronomeSettings Settings)> LoadPresets()
    {
        try
        {
            var file = ReadJson<PresetFile>(PresetsPath);
            if (file?.Presets is null) return Array.Empty<(string, MetronomeSettings)>();

            var result = new List<(string, MetronomeSettings)>();
            foreach (var preset in file.Presets)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(preset.Name))
                        result.Add((preset.Name.Trim(), FromDto(preset.Settings)));
                }
                catch (MetronomeValidationException)
                {
                    // A single invalid preset is skipped, the others stay usable.
                }
            }
            return result;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            Quarantine(PresetsPath);
            return Array.Empty<(string, MetronomeSettings)>();
        }
    }

    public void SavePreset(string name, MetronomeSettings settings)
    {
        name = ValidatePresetName(name);
        var presets = LoadPresets().ToList();
        presets.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        presets.Add((name, settings));
        WritePresetList(presets);
    }

    public bool DeletePreset(string name)
    {
        var presets = LoadPresets().ToList();
        int removed = presets.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (removed > 0) WritePresetList(presets);
        return removed > 0;
    }

    private void WritePresetList(IReadOnlyList<(string Name, MetronomeSettings Settings)> presets)
        => WriteJson(PresetsPath, new PresetFile
        {
            Version = SchemaVersion,
            Presets = presets.Select(p => new PresetDto { Name = p.Name, Settings = ToDto(p.Settings) }).ToList(),
        });

    public static string ValidatePresetName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new MetronomeValidationException("Il nome del preset non puo essere vuoto.");
        name = name.Trim();
        if (name.Length > MaxPresetNameLength)
            throw new MetronomeValidationException($"Nome preset troppo lungo (max {MaxPresetNameLength} caratteri).");
        if (name.Any(char.IsControl))
            throw new MetronomeValidationException("Il nome del preset contiene caratteri non validi.");
        return name;
    }

    // ---------- mapping ----------

    public static MetronomeSettingsDto ToDto(MetronomeSettings s) => new()
    {
        Bpm = s.Bpm,
        Numerator = s.Numerator,
        Denominator = s.Denominator,
        TempoUnit = s.TempoUnit,
        Beats = s.Beats.Select(b => new BeatDto { Index = b.Index, Enabled = b.Enabled, Accented = b.Accented }).ToList(),
        NormalSoundId = s.NormalSoundId,
        AccentSoundId = s.AccentSoundId,
        MasterVolume = s.MasterVolume,
        AccentMode = s.AccentMode,
        AccentGainDb = s.AccentGainDb,
    };

    public static MetronomeSettings FromDto(MetronomeSettingsDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var settings = new MetronomeSettings(
            dto.Bpm,
            dto.Numerator,
            dto.Denominator,
            dto.TempoUnit,
            (dto.Beats ?? new List<BeatDto>())
                .Select(b => new BeatConfig(b.Index, b.Enabled, b.Accented))
                .ToList(),
            dto.NormalSoundId ?? SoundCatalog.DefaultId,
            dto.AccentSoundId ?? SoundCatalog.DefaultId,
            dto.MasterVolume,
            dto.AccentMode,
            dto.AccentGainDb);
        return settings.Validate();
    }

    // ---------- low-level file helpers ----------

    private static T? ReadJson<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        string json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(json, JsonOptions);
    }

    private void WriteJson(string path, object value)
    {
        System.IO.Directory.CreateDirectory(Directory);
        string temp = path + ".tmp";
        string json = JsonSerializer.Serialize(value, value.GetType(), JsonOptions);
        File.WriteAllText(temp, json);
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }

    private static void Quarantine(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Move(path, path + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"), overwrite: true);
        }
        catch (IOException)
        {
            // Quarantine is best-effort; defaults are already in place.
        }
    }
}
