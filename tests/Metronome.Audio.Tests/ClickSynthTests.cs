using System;
using System.Linq;
using Metronome.Audio;
using Metronome.Core;
using Xunit;

namespace Metronome.Audio.Tests;

public class ClickSynthTests
{
    private const int Sr = 48_000;

    [Theory]
    [InlineData(SoundCatalog.WoodId)]
    [InlineData(SoundCatalog.ClickId)]
    [InlineData(SoundCatalog.BeepId)]
    [InlineData(SoundCatalog.BellId)]
    [InlineData(SoundCatalog.HiHatId)]
    public void EverySound_SynthesizesWithSafePeakAndNoEdgeClicks(string id)
    {
        var buffer = ClickSynth.Synthesize(id, Sr);

        Assert.NotEmpty(buffer);
        double peak = buffer.Max(v => Math.Abs((double)v));
        Assert.InRange(peak, 0.5, 0.95);          // normalized around 0.9, never above 1.0
        Assert.True(Math.Abs(buffer[0]) < 0.02, "fade-in mancante: primo campione troppo alto");
        Assert.True(Math.Abs(buffer[^1]) < 0.02, "fade-out mancante: ultimo campione troppo alto");
        Assert.All(buffer, s => Assert.False(float.IsNaN(s) || float.IsInfinity(s)));
    }

    [Fact]
    public void Synthesis_IsDeterministic()
    {
        var a = ClickSynth.Synthesize(SoundCatalog.WoodId, Sr);
        var b = ClickSynth.Synthesize(SoundCatalog.WoodId, Sr);
        Assert.Equal(a, b);
    }

    [Fact]
    public void SoundsAreShort_NoExcessiveTails()
    {
        // Spec: short, clean sounds. Longest timbre (bell) must stay under 250 ms.
        foreach (var sound in SoundCatalog.All)
        {
            var buffer = ClickSynth.Synthesize(sound.Id, Sr);
            Assert.True(buffer.Length <= (int)(Sr * 0.25), $"{sound.Id} troppo lungo");
        }
    }

    [Fact]
    public void UnknownSound_Throws()
        => Assert.Throws<ArgumentException>(() => ClickSynth.Synthesize("does-not-exist", Sr));

    [Fact]
    public void Cache_ContainsAllCatalogSounds()
    {
        var cache = new ClickCache(Sr);
        Assert.Equal(Sr, cache.SampleRate);
        foreach (var sound in SoundCatalog.All)
            Assert.True(cache.Contains(sound.Id));
        Assert.Throws<ArgumentException>(() => cache.Get("nope"));
    }
}
