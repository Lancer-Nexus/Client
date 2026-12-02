using LibreLancer.Render;
using Xunit;

public class ParticleEffectRendererTests
{
    [Fact]
    public void MissingParticleEffectStartsFinished()
    {
        var renderer = new ParticleEffectRenderer(null);

        Assert.True(renderer.Finished);
    }
}
