using LibreLancer.Render;
using Xunit;

namespace LibreLancer.Tests;

public sealed class ModelRendererLodTests
{
    [Theory]
    [InlineData(5f, 18f, 90f)]
    [InlineData(5f, -2f, 10f)]
    [InlineData(5f, 0f, 0f)]
    public void BoundsUseAbsoluteRenderScale(float radius, float renderScale, float expected)
    {
        Assert.Equal(expected, ModelRenderer.ScalePartRadius(radius, renderScale));
    }

    [Fact]
    public void UsesMeshSwitchDistancesWhenTheyDifferFromArchetypeRanges()
    {
        float[] modelRanges = [100, 200, 300, 400, 500, 600];
        float[] meshRanges = [50, 150];

        var ranges = ModelRenderer.SelectLodRanges(modelRanges, meshRanges);

        Assert.Same(meshRanges, ranges);
    }

    [Fact]
    public void FallsBackToArchetypeRangesWhenMeshHasNoSwitchDistances()
    {
        float[] modelRanges = [100, 200, 300];

        Assert.Same(modelRanges, ModelRenderer.SelectLodRanges(modelRanges, null));
        Assert.Same(modelRanges, ModelRenderer.SelectLodRanges(modelRanges, []));
    }

    [Fact]
    public void MaximumLodDistanceIncludesMeshRangesBeyondArchetypeCullRange()
    {
        float[] modelRanges = [100, 200, 300];
        float[] meshRanges = [250, 450];

        var maximum = ModelRenderer.MaximumLodDistance(modelRanges, new float[]?[] { meshRanges });

        Assert.Equal(450, maximum);
    }
}
