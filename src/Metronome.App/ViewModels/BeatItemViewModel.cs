using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Metronome.App.ViewModels;

/// <summary>One slot of the beat grid: number, ON/OFF and accent state, plus the "current" highlight.</summary>
public partial class BeatItemViewModel : ObservableObject
{
    private readonly Action _onChanged;

    public BeatItemViewModel(int index, bool enabled, bool accented, Action onChanged)
    {
        Index = index;
        _isEnabled = enabled;
        _isAccented = accented;
        _onChanged = onChanged;
    }

    /// <summary>0-based slot index.</summary>
    public int Index { get; }

    /// <summary>1-based number shown in the UI.</summary>
    public int Number => Index + 1;

    [ObservableProperty]
    private bool _isEnabled;

    [ObservableProperty]
    private bool _isAccented;

    /// <summary>True while this slot is the one currently passing under the playhead (even if muted).</summary>
    [ObservableProperty]
    private bool _isCurrent;

    /// <summary>An accented beat that is also enabled: the accent is audible.</summary>
    public bool IsAccentAudible => IsAccented && IsEnabled;

    partial void OnIsEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(IsAccentAudible));
        _onChanged();
    }

    partial void OnIsAccentedChanged(bool value)
    {
        OnPropertyChanged(nameof(IsAccentAudible));
        _onChanged();
    }
}
