using System;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Backends.Null;
using Xunit;

public class BloomPyramidPassTests
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    [InlineData(7, 2)]
    [InlineData(8, 2)]
    public void QuarterResolutionExtractionCoversOddAndSmallEdges(int sourceExtent, int expectedExtent)
    {
        Assert.Equal(expectedExtent, BloomPass.CalculateBloomExtractExtent(sourceExtent));
    }

    [Theory]
    [InlineData(SystemRenderSubpass.BloomMediumHorizontalBlur,
        SystemRenderResource.BloomExtractColor, SystemRenderResource.BloomMediumHorizontalColor)]
    [InlineData(SystemRenderSubpass.BloomMediumVerticalBlur,
        SystemRenderResource.BloomMediumHorizontalColor, SystemRenderResource.BloomMediumBlurredColor)]
    [InlineData(SystemRenderSubpass.BloomWideHorizontalBlur,
        SystemRenderResource.BloomExtractColor, SystemRenderResource.BloomWideHorizontalColor)]
    [InlineData(SystemRenderSubpass.BloomWideVerticalBlur,
        SystemRenderResource.BloomWideHorizontalColor, SystemRenderResource.BloomWideBlurredColor)]
    public void PyramidBlurPassesReadAndWriteTheirDeclaredLevel(
        SystemRenderSubpass pass, SystemRenderResource source, SystemRenderResource destination)
    {
        var descriptor = SystemRenderPasses.GetSubpass(pass);

        Assert.True(descriptor.SourceColor.HasValue);
        Assert.True(descriptor.Color.HasValue);
        Assert.Equal(source, descriptor.SourceColor.Value.Resource);
        Assert.Equal(destination, descriptor.Color.Value.Resource);
        Assert.Equal(destination, descriptor.Writes);
    }

    [Fact]
    public void TargetAllocationFailureIsSwallowedAndBloomOutputsStayUnavailable()
    {
        using var graphics = new RenderContext(new NullRenderContext());
        using var source = new Texture2D(graphics, 640, 360, format: SurfaceFormat.HdrBlendable);
        var backendError = new Exception("Injected OpenGL allocation error");
        var allocationError = new RenderResourceAllocationException(
            SystemRenderResourceId.BloomExtractColor, backendError);
        using var bloom = new BloomPass(graphics, (_, _, _) => throw allocationError);
        var context = new PostProcessContext
        {
            Graphics = graphics,
            Source = source,
            Width = source.Width,
            Height = source.Height,
            BloomEnabled = true,
            BloomThreshold = 1f,
            BloomRadius = 1f,
            BloomResolutionScale = 0.5f,
            BloomKernelPairs = 2
        };
        var graph = new SystemRenderPassGraph();
        bloom.AddToFrameGraph(graph, () => context, value => context = value,
            () =>
            {
                context.BloomTexture = null;
                context.BloomMediumTexture = null;
                context.BloomWideTexture = null;
                context.BloomMediumWeight = 0f;
                context.BloomWideWeight = 0f;
            }, clearOnSuccess: false, priorityBase: 0, namePrefix: "Injected Bloom");

        graph.Execute(SystemRenderResource.PostProcessColor);

        Assert.Null(context.BloomTexture);
        Assert.Null(context.BloomMediumTexture);
        Assert.Null(context.BloomWideTexture);
        Assert.Equal(0f, context.BloomMediumWeight);
        Assert.Equal(0f, context.BloomWideWeight);
    }

    [Fact]
    public void StandaloneExecutionAllocatesBloomTargetsFromTheResourcePlan()
    {
        using var graphics = new RenderContext(new NullRenderContext());
        using var source = new Texture2D(graphics, 640, 360, format: SurfaceFormat.HdrBlendable);
        var allocationFailure = new RenderResourceAllocationException(
            SystemRenderResourceId.BloomExtractColor, new InvalidOperationException("Injected allocation failure"));
        var allocationPlanObserved = false;
        using var bloom = new BloomPass(graphics, (_, plan, _) =>
        {
            var allocations = plan.Allocations.ToArray();
            allocationPlanObserved = allocations.Length == 7 && Array.Exists(allocations,
                x => x.Resource == SystemRenderResourceId.BloomExtractColor);
            throw allocationFailure;
        });
        var context = new PostProcessContext
        {
            Graphics = graphics,
            Source = source,
            Width = source.Width,
            Height = source.Height,
            BloomEnabled = true,
            BloomThreshold = 1f,
            BloomRadius = 1f,
            BloomResolutionScale = 0.5f,
            BloomKernelPairs = 2
        };

        bloom.Execute(ref context);

        Assert.True(allocationPlanObserved);
        Assert.Null(context.BloomTexture);
        Assert.Null(context.BloomMediumTexture);
        Assert.Null(context.BloomWideTexture);
    }

    [Fact]
    public void StandaloneExecutionProducesEveryBloomLevelAtItsPlannedExtent()
    {
        using var graphics = new RenderContext(new NullRenderContext());
        using var source = new Texture2D(graphics, 641, 361, format: SurfaceFormat.HdrBlendable);
        using var bloom = new BloomPass(graphics);
        var context = new PostProcessContext
        {
            Graphics = graphics,
            Source = source,
            Width = source.Width,
            Height = source.Height,
            BloomEnabled = true,
            BloomThreshold = 1f,
            BloomRadius = 1f,
            BloomResolutionScale = 0.5f,
            BloomKernelPairs = 2
        };

        bloom.Execute(ref context);

        Assert.NotNull(context.BloomTexture);
        Assert.Equal((80, 46), (context.BloomTexture!.Width, context.BloomTexture.Height));
        Assert.NotNull(context.BloomMediumTexture);
        Assert.Equal((40, 23), (context.BloomMediumTexture!.Width, context.BloomMediumTexture.Height));
        Assert.NotNull(context.BloomWideTexture);
        Assert.Equal((20, 11), (context.BloomWideTexture!.Width, context.BloomWideTexture.Height));
        Assert.Equal(0.3f, context.BloomMediumWeight);
        Assert.Equal(0.2f, context.BloomWideWeight);
    }

    [Fact]
    public void ToneMapReadsAllBloomLevels()
    {
        var reads = SystemRenderPasses.GetSubpass(SystemRenderSubpass.ToneMap).Reads;

        Assert.True((reads & SystemRenderResource.BloomBlurredColor) != 0);
        Assert.True((reads & SystemRenderResource.BloomMediumBlurredColor) != 0);
        Assert.True((reads & SystemRenderResource.BloomWideBlurredColor) != 0);
    }
}
