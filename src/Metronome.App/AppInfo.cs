using System;
using System.Reflection;

namespace Metronome.App;

/// <summary>
/// Application version shown in the title bar ("METRONOME - ver. X.Y").
/// Single source of truth: the &lt;Version&gt; property in Metronome.App.csproj
/// (the SDK derives AssemblyVersion as Major.Minor.0.0 from it).
/// Versioning rule: the second digit advances at every modification (1.0, 1.1, 1.2, ...).
/// </summary>
public static class AppInfo
{
    public static string Version { get; } = Format(typeof(AppInfo).Assembly.GetName().Version);

    private static string Format(Version? v) => v is null ? "0.0" : $"{v.Major}.{v.Minor}";
}
