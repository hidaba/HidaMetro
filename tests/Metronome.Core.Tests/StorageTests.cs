using System;
using System.IO;
using System.Linq;
using Metronome.Core;
using Metronome.Storage;
using Xunit;

namespace Metronome.Core.Tests;

// Acceptance test 12: JSON round-trip and robust handling of corrupt files.
public class StorageTests : IDisposable
{
    private readonly string _dir;
    private readonly AppStorage _storage;

    public StorageTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "metronome-tests-" + Guid.NewGuid().ToString("N"));
        _storage = new AppStorage(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static void AssertSettingsEqual(MetronomeSettings expected, MetronomeSettings actual)
    {
        Assert.Equal(expected.Bpm, actual.Bpm);
        Assert.Equal(expected.Numerator, actual.Numerator);
        Assert.Equal(expected.Denominator, actual.Denominator);
        Assert.Equal(expected.TempoUnit, actual.TempoUnit);
        Assert.Equal(expected.NormalSoundId, actual.NormalSoundId);
        Assert.Equal(expected.AccentSoundId, actual.AccentSoundId);
        Assert.Equal(expected.MasterVolume, actual.MasterVolume, 9);
        Assert.Equal(expected.AccentMode, actual.AccentMode);
        Assert.Equal(expected.AccentGainDb, actual.AccentGainDb, 9);
        Assert.Equal(expected.Beats, actual.Beats); // BeatConfig is a record: value equality
    }

    [Fact]
    public void MissingFile_ReturnsDefaults()
    {
        AssertSettingsEqual(MetronomeSettings.CreateDefault(), _storage.LoadSettings());
    }

    [Fact]
    public void Settings_RoundTrip()
    {
        var settings = MetronomeSettings.Create(
            138, 7, 8, TempoUnit.Eighth,
            enabled: new[] { true, false, true, true, false, true, false },
            accented: new[] { true, false, false, true, false, false, false },
            normalSoundId: SoundCatalog.HiHatId,
            accentSoundId: SoundCatalog.BellId,
            masterVolume: 0.42,
            accentMode: AccentMode.Timbre,
            accentGainDb: 7.5);

        _storage.SaveSettings(settings);
        AssertSettingsEqual(settings, _storage.LoadSettings());
    }

    [Fact]
    public void CorruptSettingsFile_FallsBackToDefaults_WithoutCrash()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{ this is not valid json !!!");

        var loaded = _storage.LoadSettings();
        AssertSettingsEqual(MetronomeSettings.CreateDefault(), loaded);
        Assert.False(File.Exists(Path.Combine(_dir, "settings.json"))); // quarantined
    }

    [Fact]
    public void InvalidButParsableSettings_FallsBackToDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "settings.json"),
            """{ "version": 1, "settings": { "bpm": 5000, "numerator": 4, "denominator": 4, "beats": [] } }""");

        AssertSettingsEqual(MetronomeSettings.CreateDefault(), _storage.LoadSettings());
    }

    [Fact]
    public void Presets_SaveLoadDelete_RoundTrip()
    {
        var a = MetronomeSettings.Create(100, 3, 4);
        var b = MetronomeSettings.Create(160, 12, 8);

        _storage.SavePreset("Valzer lento", a);
        _storage.SavePreset("12/8 veloce", b);

        var loaded = _storage.LoadPresets();
        Assert.Equal(2, loaded.Count);
        AssertSettingsEqual(a, loaded.Single(p => p.Name == "Valzer lento").Settings);
        AssertSettingsEqual(b, loaded.Single(p => p.Name == "12/8 veloce").Settings);

        Assert.True(_storage.DeletePreset("Valzer lento"));
        loaded = _storage.LoadPresets();
        Assert.Single(loaded);
        Assert.Equal("12/8 veloce", loaded[0].Name);
    }

    [Fact]
    public void SavePreset_SameName_Overwrites()
    {
        _storage.SavePreset("Studio", MetronomeSettings.Create(90, 4, 4));
        _storage.SavePreset("studio", MetronomeSettings.Create(110, 4, 4));

        var loaded = _storage.LoadPresets();
        Assert.Single(loaded);
        Assert.Equal(110, loaded[0].Settings.Bpm);
    }

    [Fact]
    public void CorruptPresetsFile_ReturnsEmptyList()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "presets.json"), "<<<broken>>>");
        Assert.Empty(_storage.LoadPresets());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyPresetName_Throws(string name)
        => Assert.Throws<MetronomeValidationException>(() => AppStorage.ValidatePresetName(name));

    [Fact]
    public void TooLongPresetName_Throws()
        => Assert.Throws<MetronomeValidationException>(
            () => AppStorage.ValidatePresetName(new string('x', AppStorage.MaxPresetNameLength + 1)));
}
