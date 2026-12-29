using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Metronome.Audio;
using Metronome.Core;
using Metronome.Storage;

namespace Metronome.App.ViewModels;

/// <summary>
/// Single-screen view model: every essential control lives here (BPM, meter, unit, beat grid,
/// quick patterns, sounds, volume, accents, transport, presets). The audio clock is owned by
/// <see cref="AudioEngine"/>; this class only pushes immutable snapshots and polls the slot
/// indicator for display purposes.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private const int MaxBeatsPerRow = 6;

    private readonly AudioEngine _engine;
    private readonly AppStorage _storage;
    private readonly DispatcherTimer _indicatorTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly TapTempoEstimator _tapEstimator = new();
    private readonly Stopwatch _tapClock = Stopwatch.StartNew();

    /// <summary>Guards against feedback loops while properties are set in bulk.</summary>
    private bool _suppressApply;

    public MainViewModel() : this(new AppStorage(), new AudioEngine()) { }

    public MainViewModel(AppStorage storage, AudioEngine engine)
    {
        _storage = storage;
        _engine = engine;

        // Display-only polling of the audio position: never drives the musical clock.
        _indicatorTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(30),
        };
        _indicatorTimer.Tick += OnIndicatorTick;

        // Debounced persistence: sliders do not write JSON on every pixel.
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveSettingsToDisk();
        };

        _engine.EngineError += OnEngineError;

        LoadBuiltInPresets();
        ApplySettingsToVm(_storage.LoadSettings());
        foreach (var (name, settings) in _storage.LoadPresets())
            Presets.Add(new PresetEntry(name, settings, IsBuiltIn: false));
    }

    // ---------- bindable state ----------

    [ObservableProperty] private int _bpm = MetronomeSettings.DefaultBpm;
    [ObservableProperty] private string _bpmText = "120";
    [ObservableProperty] private int _numerator = 4;
    [ObservableProperty] private int _denominator = 4;
    [ObservableProperty] private TempoUnit _tempoUnit = TempoUnit.Quarter;
    [ObservableProperty] private string _normalSoundId = SoundCatalog.WoodId;
    [ObservableProperty] private string _accentSoundId = SoundCatalog.WoodId;
    [ObservableProperty] private double _masterVolumePercent = 60;
    [ObservableProperty] private bool _isMuted;
    [ObservableProperty] private AccentMode _accentMode = AccentMode.Both;
    [ObservableProperty] private double _accentGainDb = MetronomeSettings.DefaultAccentGainDb;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private int _currentSlot = -1;
    [ObservableProperty] private string _statusMessage = "Pronto.";
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private string _newPresetName = string.Empty;
    [ObservableProperty] private PresetEntry? _selectedPreset;
    [ObservableProperty] private QuickPattern _activePattern = QuickPattern.All;

    public ObservableCollection<BeatItemViewModel> Beats { get; } = new();
    public ObservableCollection<PresetEntry> Presets { get; } = new();

    public IReadOnlyList<SoundInfo> Sounds => SoundCatalog.All;
    public IReadOnlyList<int> NumeratorChoices { get; } = Enumerable.Range(MetronomeSettings.MinNumerator, MetronomeSettings.MaxNumerator).ToList();
    public IReadOnlyList<int> DenominatorChoices { get; } = MetronomeSettings.AllowedDenominators;

    public IReadOnlyList<Choice<TempoUnit>> TempoUnitChoices { get; } = new[]
    {
        new Choice<TempoUnit>(TempoUnit.Quarter, "1/4 (quarto)"),
        new Choice<TempoUnit>(TempoUnit.Eighth, "1/8 (ottavo)"),
        new Choice<TempoUnit>(TempoUnit.DottedQuarter, "1/4. (quarto puntato)"),
    };

    public IReadOnlyList<Choice<AccentMode>> AccentModeChoices { get; } = new[]
    {
        new Choice<AccentMode>(AccentMode.None, "Nessuno"),
        new Choice<AccentMode>(AccentMode.Volume, "Piu forte"),
        new Choice<AccentMode>(AccentMode.Timbre, "Timbro diverso"),
        new Choice<AccentMode>(AccentMode.Both, "Piu forte + timbro"),
    };

    public int GridColumns => Math.Min(Math.Max(Numerator, 1), MaxBeatsPerRow);
    public int GridRows => (int)Math.Ceiling(Math.Max(Numerator, 1) / (double)GridColumns);
    public string PlayButtonText => IsPlaying ? "\u25a0  STOP" : "\u25b6  START";

    /// <summary>The accent timbre combo matters only when the accent mode includes a timbre change.</summary>
    public bool AccentSoundEditable => AccentMode is AccentMode.Timbre or AccentMode.Both;

    // ---------- settings plumbing ----------

    public MetronomeSettings BuildSettings()
    {
        var beats = Beats.Select(b => new BeatConfig(b.Index, b.IsEnabled, b.IsAccented)).ToList();
        return new MetronomeSettings(
            Bpm, Numerator, Denominator, TempoUnit, beats,
            NormalSoundId, AccentSoundId,
            MasterVolumePercent / 100.0,
            AccentMode, AccentGainDb).Validate();
    }

    private void ApplySettingsToVm(MetronomeSettings s)
    {
        _suppressApply = true;
        try
        {
            Bpm = s.Bpm;
            Numerator = s.Numerator;
            Denominator = s.Denominator;
            TempoUnit = s.TempoUnit;
            NormalSoundId = s.NormalSoundId;
            AccentSoundId = s.AccentSoundId;
            MasterVolumePercent = s.MasterVolume * 100.0;
            AccentMode = s.AccentMode;
            AccentGainDb = s.AccentGainDb;

            Beats.Clear();
            foreach (var beat in s.Beats)
                Beats.Add(new BeatItemViewModel(beat.Index, beat.Enabled, beat.Accented, OnBeatChanged));

            ActivePattern = QuickPatterns.Detect(s.Beats);
        }
        finally
        {
            _suppressApply = false;
        }
        BpmText = Bpm.ToString();
        RaiseLayoutProperties();
        UpdateStatus();
    }

    /// <summary>Central reaction to any user edit: engine update, pattern detection, status, save.</summary>
    private void ApplyChanges()
    {
        if (_suppressApply) return;
        RaiseLayoutProperties();

        try
        {
            var settings = BuildSettings();
            ActivePattern = QuickPatterns.Detect(settings.Beats);
            _engine.Update(settings); // no-op on the device: snapshot queued for the next slot/bar
            _engine.SetMasterVolume(settings.MasterVolume, IsMuted);
            ScheduleSave();
        }
        catch (MetronomeValidationException ex)
        {
            StatusMessage = ex.Message;
            return;
        }
        UpdateStatus();
    }

    private void RaiseLayoutProperties()
    {
        OnPropertyChanged(nameof(GridColumns));
        OnPropertyChanged(nameof(GridRows));
        OnPropertyChanged(nameof(PlayButtonText));
    }

    private void UpdateStatus()
    {
        if (Beats.Count > 0 && Beats.All(b => !b.IsEnabled))
            StatusMessage = "Tutti i battiti silenziati: conteggio solo visuale.";
        else if (!IsPlaying)
            StatusMessage = "Pronto.";
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveSettingsToDisk()
    {
        try
        {
            _storage.SaveSettings(BuildSettings());
        }
        catch (Exception ex)
        {
            StatusMessage = $"Salvataggio impostazioni non riuscito: {ex.Message}";
        }
    }

    // ---------- property change reactions ----------

    partial void OnBpmChanged(int value)
    {
        if (value < MetronomeSettings.MinBpm) { Bpm = MetronomeSettings.MinBpm; return; }
        if (value > MetronomeSettings.MaxBpm) { Bpm = MetronomeSettings.MaxBpm; return; }
        if (!_suppressApply) BpmText = value.ToString();
        ApplyChanges();
    }

    partial void OnBpmTextChanged(string value)
    {
        if (_suppressApply) return;
        if (int.TryParse(value.Trim(), out int parsed))
        {
            if (parsed is >= MetronomeSettings.MinBpm and <= MetronomeSettings.MaxBpm)
                Bpm = parsed;
            else
                StatusMessage = $"BPM fuori intervallo: ammessi {MetronomeSettings.MinBpm}-{MetronomeSettings.MaxBpm}.";
        }
        // While typing, invalid text is simply not committed; Enter/Escape/focus-lost restore consistency.
    }

    /// <summary>Restores the text box to the last committed BPM (Escape / focus lost with garbage).</summary>
    public void RevertBpmText() => BpmText = Bpm.ToString();

    [RelayCommand]
    private void AdjustBpm(object? parameter)
    {
        int delta = parameter switch
        {
            int i => i,
            string s when int.TryParse(s, out int parsed) => parsed,
            _ => 0,
        };
        Bpm = Math.Clamp(Bpm + delta, MetronomeSettings.MinBpm, MetronomeSettings.MaxBpm);
    }

    /// <summary>Keyboard shortcut variant (Up/Down arrows, Shift = +-5).</summary>
    public void AdjustBpmFromKeyboard(int delta) => AdjustBpm(delta);

    partial void OnNumeratorChanged(int value) => OnMeterChanged();

    partial void OnDenominatorChanged(int value) => OnMeterChanged();

    private void OnMeterChanged()
    {
        if (_suppressApply) return;
        RebuildBeatsForMeter();
        _suppressApply = true;
        TempoUnit = MeterDefaults.SuggestTempoUnit(Numerator, Denominator);
        _suppressApply = false;
        ApplyChanges();
    }

    /// <summary>
    /// Rebuilds the grid on meter change: Enabled flags survive for the slots that still exist,
    /// extra slots are enabled, accents reset to the suggested ones, overflow slots are dropped.
    /// </summary>
    private void RebuildBeatsForMeter()
    {
        var accents = MeterDefaults.SuggestAccents(Numerator, Denominator);
        var old = Beats.ToList();
        _suppressApply = true;
        try
        {
            Beats.Clear();
            for (int i = 0; i < Numerator; i++)
                Beats.Add(new BeatItemViewModel(
                    i,
                    i < old.Count ? old[i].IsEnabled : true,
                    i < accents.Count && accents[i],
                    OnBeatChanged));
        }
        finally
        {
            _suppressApply = false;
        }
    }

    partial void OnTempoUnitChanged(TempoUnit value) => ApplyChanges();

    partial void OnNormalSoundIdChanged(string oldValue, string value)
    {
        // The accent timbre follows the normal one until explicitly differentiated:
        // with the default accent sound, changing SUONO would otherwise leave the
        // accented beat playing the old timbre ("first beat always wood").
        if (!_suppressApply && AccentSoundId == oldValue)
            AccentSoundId = value;
        ApplyChanges();
    }

    partial void OnAccentSoundIdChanged(string value) => ApplyChanges();

    partial void OnAccentModeChanged(AccentMode value)
    {
        OnPropertyChanged(nameof(AccentSoundEditable));
        ApplyChanges();
    }

    partial void OnAccentGainDbChanged(double value) => ApplyChanges();

    partial void OnMasterVolumePercentChanged(double value)
    {
        if (_suppressApply) return;
        _engine.SetMasterVolume(value / 100.0, IsMuted); // immediate, no device restart
        ApplyChanges();
    }

    partial void OnIsMutedChanged(bool value)
    {
        _engine.SetMasterVolume(MasterVolumePercent / 100.0, value);
        if (!_suppressApply) ApplyChanges();
    }

    partial void OnIsPlayingChanged(bool value) => RaiseLayoutProperties();

    private void OnBeatChanged() => ApplyChanges();

    // ---------- quick patterns ----------

    [RelayCommand]
    private void ApplyPattern(string patternName)
    {
        if (!Enum.TryParse<QuickPattern>(patternName, out var pattern) || pattern == QuickPattern.Custom)
            return;

        var current = Beats.Select(b => new BeatConfig(b.Index, b.IsEnabled, b.IsAccented)).ToList();
        var updated = QuickPatterns.Apply(pattern, current);

        _suppressApply = true;
        try
        {
            for (int i = 0; i < Beats.Count; i++)
                Beats[i].IsEnabled = updated[i].Enabled; // accents preserved
        }
        finally
        {
            _suppressApply = false;
        }
        ApplyChanges();
    }

    [RelayCommand]
    private void ToggleBeatEnabled(int index)
    {
        if (index >= 0 && index < Beats.Count)
            Beats[index].IsEnabled = !Beats[index].IsEnabled;
    }

    // ---------- tap tempo ----------

    [RelayCommand]
    private void Tap()
    {
        _tapEstimator.Tap(_tapClock.Elapsed.TotalSeconds);
        if (_tapEstimator.EstimateBpm() is int estimated)
        {
            Bpm = estimated;
            StatusMessage = $"TAP: {estimated} BPM stimati.";
        }
        else
        {
            StatusMessage = "TAP: continua a battere il tempo...";
        }
    }

    // ---------- transport ----------

    [RelayCommand]
    private void TogglePlay()
    {
        if (IsPlaying) StopPlayback();
        else StartPlayback();
    }

    private void StartPlayback()
    {
        try
        {
            // Snapshot at start; the indicator restarts from slot 1 by construction.
            _engine.Start(BuildSettings());
            _engine.SetMasterVolume(MasterVolumePercent / 100.0, IsMuted);
            IsPlaying = true;
            CurrentSlot = -1;
            _indicatorTimer.Start();
            StatusMessage = "In riproduzione.";
            ScheduleSave();
        }
        catch (MetronomeValidationException ex)
        {
            StatusMessage = ex.Message;
        }
    }

    private void StopPlayback()
    {
        _engine.Stop();
        IsPlaying = false;
        _indicatorTimer.Stop();
        CurrentSlot = -1;
        foreach (var beat in Beats)
            beat.IsCurrent = false;
        UpdateStatus();
    }

    /// <summary>Shuts everything down when the window closes.</summary>
    public void Shutdown()
    {
        _indicatorTimer.Stop();
        _saveTimer.Stop();
        SaveSettingsToDisk();
        _engine.EngineError -= OnEngineError;
        _engine.Dispose();
    }

    private void OnIndicatorTick(object? sender, EventArgs e)
    {
        int slot = _engine.CurrentSlot;
        if (slot == CurrentSlot) return;
        CurrentSlot = slot;
        foreach (var beat in Beats)
            beat.IsCurrent = beat.Index == slot;
    }

    private void OnEngineError(object? sender, string message)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            IsPlaying = false;
            _indicatorTimer.Stop();
            StatusMessage = message;
        }
        else
        {
            dispatcher.Invoke(() =>
            {
                IsPlaying = false;
                _indicatorTimer.Stop();
                StatusMessage = message;
            });
        }
    }

    // ---------- presets ----------

    private void LoadBuiltInPresets()
    {
        Presets.Add(new PresetEntry("4/4 Tutti", MetronomeSettings.CreateDefault(), IsBuiltIn: true));

        Presets.Add(new PresetEntry(
            "4/4 Solo 2 e 4",
            MetronomeSettings.Create(120, 4, 4, enabled: new[] { false, true }),
            IsBuiltIn: true));

        Presets.Add(new PresetEntry(
            "3/4 Valzer",
            MetronomeSettings.Create(132, 3, 4),
            IsBuiltIn: true));

        Presets.Add(new PresetEntry(
            "6/8 Composto",
            MetronomeSettings.Create(80, 6, 8),
            IsBuiltIn: true));
    }

    partial void OnSelectedPresetChanged(PresetEntry? value)
    {
        if (_suppressApply || value is null) return;
        ApplySettingsToVm(value.Settings);
        StatusMessage = $"Preset '{value.Name}' caricato.";
    }

    [RelayCommand]
    private void SavePreset()
    {
        try
        {
            string name = AppStorage.ValidatePresetName(NewPresetName);
            var settings = BuildSettings();
            _storage.SavePreset(name, settings);

            for (int i = Presets.Count - 1; i >= 0; i--)
            {
                if (!Presets[i].IsBuiltIn && string.Equals(Presets[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    Presets.RemoveAt(i);
            }
            Presets.Add(new PresetEntry(name, settings, IsBuiltIn: false));
            NewPresetName = string.Empty;
            StatusMessage = $"Preset '{name}' salvato.";
        }
        catch (MetronomeValidationException ex)
        {
            StatusMessage = ex.Message;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Salvataggio preset non riuscito: {ex.Message}";
        }
    }

    [RelayCommand]
    private void DeletePreset()
    {
        if (SelectedPreset is not { IsBuiltIn: false } preset)
        {
            StatusMessage = "Seleziona un preset utente da eliminare.";
            return;
        }
        try
        {
            _storage.DeletePreset(preset.Name);
            Presets.Remove(preset);
            SelectedPreset = null;
            StatusMessage = $"Preset '{preset.Name}' eliminato.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Eliminazione non riuscita: {ex.Message}";
        }
    }
}
