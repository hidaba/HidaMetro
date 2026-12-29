namespace Metronome.App.ViewModels;

/// <summary>ComboBox helper: a value plus its Italian label.</summary>
public sealed record Choice<T>(T Value, string Label)
{
    // ComboBox selection box falls back to ToString when no template is extracted.
    public override string ToString() => Label;
}
