using Metronome.Core;

namespace Metronome.App.ViewModels;

/// <summary>A preset shown in the main-window dropdown.</summary>
public sealed record PresetEntry(string Name, MetronomeSettings Settings, bool IsBuiltIn)
{
    public override string ToString() => IsBuiltIn ? $"{Name} (integrato)" : Name;
}
