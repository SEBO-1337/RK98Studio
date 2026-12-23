using RK98Studio.Core.Live;

namespace RK98Studio.Core.Tests;

public class LiveEffectNamesTests
{
    [Fact]
    public void Deutsche_Namen_aus_alten_Einstellungen_treffen_die_heutigen_Effekte()
    {
        ILiveEffect[] effects = [new FireEffect(), new RainbowWaveEffect(), new ReactiveEffect(), new AudioSpectrumEffect(), new CpuLoadEffect()];
        string[] old = ["Feuer", "Regenbogenwelle", "Tipp-Reaktion", "Musik", "CPU-Last"];
        Assert.Equal(effects.Select(e => e.Name), old.Select(LiveEffectNames.Upgrade));
    }

    [Theory]
    [InlineData("Fire")]
    [InlineData("")]
    public void Andere_Namen_bleiben(string name) => Assert.Equal(name, LiveEffectNames.Upgrade(name));
}
