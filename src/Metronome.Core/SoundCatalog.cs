using System.Collections.Generic;
using System.Linq;

namespace Metronome.Core;

/// <summary>Offline click timbres. All sounds are synthesized at startup: no assets, no disk I/O.</summary>
public sealed record SoundInfo(string Id, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public static class SoundCatalog
{
    public const string WoodId = "wood";
    public const string ClickId = "click";
    public const string BeepId = "beep";
    public const string BellId = "bell";
    public const string HiHatId = "hihat";

    public static readonly IReadOnlyList<SoundInfo> All = new[]
    {
        new SoundInfo(WoodId, "Legno"),
        new SoundInfo(ClickId, "Click digitale"),
        new SoundInfo(BeepId, "Beep"),
        new SoundInfo(BellId, "Campanella"),
        new SoundInfo(HiHatId, "Rim / Hi-hat"),
    };

    public static bool Contains(string? id) => id is not null && All.Any(s => s.Id == id);

    public static string DefaultId => WoodId;
}
