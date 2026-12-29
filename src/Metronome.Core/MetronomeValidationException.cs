using System;

namespace Metronome.Core;

/// <summary>Thrown when settings/preset values are out of the accepted ranges.</summary>
public sealed class MetronomeValidationException : Exception
{
    public MetronomeValidationException(string message) : base(message) { }
}
