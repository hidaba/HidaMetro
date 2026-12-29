namespace Metronome.Core;

/// <summary>
/// Per-slot beat configuration. <see cref="Enabled"/> and <see cref="Accented"/> are
/// independent: a muted beat keeps advancing the internal clock, and an accent flag can
/// be stored on a muted beat (it produces no audio until the beat is enabled).
/// </summary>
/// <param name="Index">0-based slot index inside the bar (displayed as Index + 1).</param>
/// <param name="Enabled">False = silent click; the time grid still advances.</param>
/// <param name="Accented">Different sound/level, only audible when <see cref="Enabled"/>.</param>
public sealed record BeatConfig(int Index, bool Enabled, bool Accented);
