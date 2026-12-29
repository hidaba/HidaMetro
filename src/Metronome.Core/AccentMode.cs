namespace Metronome.Core;

/// <summary>How an accented beat differs sonically from a normal beat.</summary>
public enum AccentMode
{
    /// <summary>Accent flags are kept but produce no audible difference.</summary>
    None,

    /// <summary>Accent raises the click level by <c>AccentGainDb</c>.</summary>
    Volume,

    /// <summary>Accent plays a different timbre (AccentSoundId).</summary>
    Timbre,

    /// <summary>Accent combines gain and different timbre.</summary>
    Both,
}
