using System;
using System.Numerics;
using LibreLancer;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Backends.Null;
using LibreLancer.Render;
using Xunit;

public class SunRendererVertexLayoutTests
{
    [Fact]
    public void ReservesLensGlowVerticesForSpinesWhenGlowDrawIsDisabled()
    {
        var layout = SunRenderer.GetVertexLayout(firstIndex: 12, hasCenter: true, hasLensGlow: true);

        Assert.Equal(12, layout.Center);
        Assert.Equal(18, layout.Glow);
        Assert.Equal(24, layout.LensGlow);
        Assert.Equal(30, layout.Spines);
    }

    [Fact]
    public void OmitsAbsentCenterAndLensGlowQuads()
    {
        var layout = SunRenderer.GetVertexLayout(firstIndex: 12, hasCenter: false, hasLensGlow: false);

        Assert.Equal(-1, layout.Center);
        Assert.Equal(12, layout.Glow);
        Assert.Equal(-1, layout.LensGlow);
        Assert.Equal(18, layout.Spines);
    }
}

public class SunLensFlareMathTests
{
    private sealed class TestCamera : ICamera
    {
        public Matrix4x4 ViewProjection { get; init; } = Matrix4x4.Identity;
        public Matrix4x4 Projection { get; init; } = Matrix4x4.Identity;
        public Matrix4x4 View { get; init; } = Matrix4x4.Identity;
        public Vector3 Position => Vector3.Zero;
        public bool FrustumCheck(BoundingSphere sphere) => true;
        public bool FrustumCheck(BoundingBox box) => true;
    }

    [Fact]
    public void ProjectsRetailBeadAlongSunToScreenCenterRay()
    {
        var camera = new TestCamera();
        Assert.True(SunLensFlareMath.TryProject(new Vector3(0.25f, -0.5f, 0.75f), camera,
            out var clip, out var ndc));
        Assert.Equal(new Vector2(0.25f, -0.5f), ndc);

        Assert.True(SunLensFlareMath.TryGetBeadPosition(clip, 0.5f, camera, out var bead));
        Assert.Equal(new Vector3(-0.125f, 0.25f, 0.75f), bead);
    }

    [Fact]
    public void RadiusUsesRetailClampAndQuadraticVisibilityFade()
    {
        Assert.Equal(22.5f, SunLensFlareMath.GetRadiusPixels(200, 10, 150, 0.5f, 0.2f));
        Assert.Equal(0f, SunLensFlareMath.GetRadiusPixels(50, 10, 150, 0, 1));
        Assert.Equal(0f, SunLensFlareMath.GetRadiusPixels(float.NaN, 10, 150, 1, 1));
    }

    [Fact]
    public void ScreenCenterFadeIsZeroAtCenterAndFullBeyondThreshold()
    {
        Assert.Equal(0f, SunLensFlareMath.GetScreenCenterFade(Vector2.Zero, 1280, 720));
        Assert.Equal(1f, SunLensFlareMath.GetScreenCenterFade(new Vector2(0.2f, 0), 1280, 720));
    }
}

public class SystemRenderPassGraphTests
{
    [Fact]
    public void TypedResourceIdsRoundTripThroughLegacyMaskView()
    {
        foreach (var id in SystemRenderResourceCatalog.Resources)
        {
            var typed = SystemRenderResourceSet.FromIds(id);
            var mask = SystemRenderResourceCatalog.ToMask(id);

            Assert.True(typed.Contains(id));
            Assert.Equal(mask, typed.ToMask());
            Assert.Equal(typed, SystemRenderResourceSet.FromMask(mask));
        }
    }

    [Fact]
    public void TypedResourceSetUnionAndDifferenceAreStable()
    {
        var color = SystemRenderResourceSet.FromIds(SystemRenderResourceId.SceneColor);
        var depth = SystemRenderResourceSet.FromIds(SystemRenderResourceId.SceneDepth);
        var both = color.Union(depth);

        Assert.True(both.Contains(SystemRenderResourceId.SceneColor));
        Assert.True(both.Contains(SystemRenderResourceId.SceneDepth));
        Assert.Equal(depth, both.Except(color));
        Assert.True(both.Except(both).IsEmpty);
    }

    [Fact]
    public void TypedResourceSetRejectsUnknownLegacyBits()
    {
        var unknown = unchecked((SystemRenderResource)(1u << 31));

        Assert.Throws<ArgumentOutOfRangeException>(() => SystemRenderResourceSet.FromMask(unknown));
    }

    [Fact]
    public void GraphRejectsUnknownLegacyBitsAtTheCompatibilityBoundary()
    {
        var graph = new SystemRenderPassGraph();
        var unknown = unchecked((SystemRenderResource)(1u << 31));

        Assert.Throws<ArgumentOutOfRangeException>(() => graph.AddResourceAction(
            "invalid resource", () => { }, unknown, SystemRenderResource.None,
            SystemRenderResource.None, SystemRenderResource.None, priority: 0));
    }

    [Fact]
    public void PassDescriptorsExposeTypedResourceViews()
    {
        var descriptor = SystemRenderPasses.Get(SystemRenderPass.Opaque);

        Assert.Equal(descriptor.Reads, descriptor.ReadResources.ToMask());
        Assert.Equal(descriptor.Writes, descriptor.WriteResources.ToMask());
        Assert.Equal(descriptor.OptionalReads, descriptor.OptionalReadResources.ToMask());
    }

    [Fact]
    public void PostProcessSubpassContractsUseResolvedAndCurrentPostProcessColor()
    {
        var resolve = SystemRenderPasses.GetSubpass(SystemRenderSubpass.MsaaColorResolve);
        var ssao = SystemRenderPasses.GetSubpass(SystemRenderSubpass.ScreenSpaceAmbientOcclusion);
        var bloom = SystemRenderPasses.GetSubpass(SystemRenderSubpass.BloomExtract);
        var toneMap = SystemRenderPasses.GetSubpass(SystemRenderSubpass.ToneMap);
        var smaaEdges = SystemRenderPasses.GetSubpass(SystemRenderSubpass.SmaaEdgeDetection);

        Assert.True((resolve.Writes & SystemRenderResource.ResolvedSceneColor) != 0);
        Assert.True((ssao.Reads & SystemRenderResource.PostProcessColor) != 0);
        Assert.True((ssao.Writes & SystemRenderResource.PostProcessColor) != 0);
        Assert.Equal(SystemRenderResource.PostProcessColor, bloom.Reads);
        Assert.True((toneMap.Reads & SystemRenderResource.PostProcessColor) != 0);
        Assert.Equal(SystemRenderResource.PostProcessColor, smaaEdges.Reads);
        Assert.Equal(SystemRenderResource.PostProcessColor,
            SystemRenderResourceCatalog.ToMask(SystemRenderResourceId.PostProcessColor));
    }

    [Fact]
    public void SmaaSubpassesCompileIntoTheirResourceDependencyOrder()
    {
        var graph = new SystemRenderPassGraph();
        var order = new System.Collections.Generic.List<string>();
        var passes = new[]
        {
            SystemRenderPasses.GetSubpass(SystemRenderSubpass.SmaaNeighborhoodBlend),
            SystemRenderPasses.GetSubpass(SystemRenderSubpass.SmaaBlendWeights),
            SystemRenderPasses.GetSubpass(SystemRenderSubpass.SmaaEdgeDetection)
        };

        for (var i = 0; i < passes.Length; i++)
        {
            var descriptor = passes[i];
            graph.AddResourceAction(descriptor.Name, () => order.Add(descriptor.Name),
                descriptor.Reads, descriptor.Writes, descriptor.OptionalReads,
                SystemRenderResource.None, i);
        }

        graph.Execute(SystemRenderResource.PostProcessColor |
            SystemRenderResource.PresentationColor | SystemRenderResource.SmaaLookupTextures);

        Assert.Equal(new[]
        {
            "SMAA edge detection",
            "SMAA blend weights",
            "SMAA neighborhood blend"
        }, order);
    }

    [Fact]
    public void BloomSubpassesCompileBeforeTheirConsumersAndToneMap()
    {
        var graph = new SystemRenderPassGraph();
        var order = new System.Collections.Generic.List<string>();
        var passes = new[]
        {
            SystemRenderSubpass.BloomExtract,
            SystemRenderSubpass.BloomWideVerticalBlur,
            SystemRenderSubpass.BloomWideHorizontalBlur,
            SystemRenderSubpass.BloomMediumVerticalBlur,
            SystemRenderSubpass.BloomMediumHorizontalBlur,
            SystemRenderSubpass.BloomVerticalBlur,
            SystemRenderSubpass.BloomHorizontalBlur,
            SystemRenderSubpass.ToneMap
        };

        for (var i = 0; i < passes.Length; i++)
        {
            var descriptor = SystemRenderPasses.GetSubpass(passes[i]);
            graph.AddResourceAction(descriptor.Name, () => order.Add(descriptor.Name),
                descriptor.Reads, descriptor.Writes, descriptor.OptionalReads,
                descriptor.Writes, i);
        }

        graph.Execute(SystemRenderResource.PostProcessColor);

        Assert.True(order.IndexOf("Bloom extraction") < order.IndexOf("Bloom horizontal blur"));
        Assert.True(order.IndexOf("Bloom extraction") < order.IndexOf("Bloom medium horizontal blur"));
        Assert.True(order.IndexOf("Bloom extraction") < order.IndexOf("Bloom wide horizontal blur"));
        Assert.True(order.IndexOf("Bloom horizontal blur") < order.IndexOf("Bloom vertical blur"));
        Assert.True(order.IndexOf("Bloom medium horizontal blur") <
                    order.IndexOf("Bloom medium vertical blur"));
        Assert.True(order.IndexOf("Bloom wide horizontal blur") <
                    order.IndexOf("Bloom wide vertical blur"));
        Assert.True(order.IndexOf("Bloom vertical blur") < order.IndexOf("Tone map"));
        Assert.True(order.IndexOf("Bloom medium vertical blur") < order.IndexOf("Tone map"));
        Assert.True(order.IndexOf("Bloom wide vertical blur") < order.IndexOf("Tone map"));
    }

    [Fact]
    public void AllocationPlanCanIncludeConditionalBloomTargetsForEnabledFrames()
    {
        var graph = new SystemRenderPassGraph();
        var passes = new[]
        {
            SystemRenderSubpass.BloomExtract,
            SystemRenderSubpass.BloomHorizontalBlur,
            SystemRenderSubpass.BloomVerticalBlur,
            SystemRenderSubpass.BloomMediumHorizontalBlur,
            SystemRenderSubpass.BloomMediumVerticalBlur,
            SystemRenderSubpass.BloomWideHorizontalBlur,
            SystemRenderSubpass.BloomWideVerticalBlur
        };
        for (var i = 0; i < passes.Length; i++)
        {
            var descriptor = SystemRenderPasses.GetSubpass(passes[i]);
            var optionalReads = passes[i] == SystemRenderSubpass.BloomExtract
                ? SystemRenderResource.None
                : descriptor.Reads;
            graph.AddResourceAction(descriptor.Name, () => { }, descriptor.Reads, descriptor.Writes,
                optionalReads, descriptor.Writes, i);
        }
        var outputs = SystemRenderResource.BloomBlurredColor |
                      SystemRenderResource.BloomMediumBlurredColor |
                      SystemRenderResource.BloomWideBlurredColor;
        graph.AddResourceAction("Bloom outputs", () => { }, outputs, SystemRenderResource.None,
            outputs, SystemRenderResource.None, passes.Length);

        var lifetimes = graph.AnalyzeResourceLifetimes(SystemRenderResource.PostProcessColor);
        var defaultPlan = SystemRenderResourceAllocationPlan.Create(lifetimes);
        var enabledPlan = SystemRenderResourceAllocationPlan.Create(lifetimes, includeConditional: true);

        Assert.Empty(defaultPlan.Allocations.ToArray());
        Assert.Equal(7, enabledPlan.Allocations.Length);
        Assert.All(enabledPlan.Allocations.ToArray(), allocation =>
            Assert.True(allocation.Description.Extent is SystemRenderResourceExtentKind.BloomQuarter or
                SystemRenderResourceExtentKind.BloomScaled));

        using var context = new RenderContext(new NullRenderContext());
        var extents = new SystemRenderResourceExtentContext(1921, 1081, 1921, 1081, 1024, 1, 0.5f);
        using var targets = SystemRenderResourceTargetSet.Create(context, enabledPlan, extents);
        Assert.Equal((481, 271), (
            targets.GetTarget(SystemRenderResourceId.BloomExtractColor).Width,
            targets.GetTarget(SystemRenderResourceId.BloomExtractColor).Height));
        Assert.Equal((240, 136), (
            targets.GetTarget(SystemRenderResourceId.BloomBlurredColor).Width,
            targets.GetTarget(SystemRenderResourceId.BloomBlurredColor).Height));
        Assert.Equal((120, 68), (
            targets.GetTarget(SystemRenderResourceId.BloomMediumBlurredColor).Width,
            targets.GetTarget(SystemRenderResourceId.BloomMediumBlurredColor).Height));
        Assert.Equal((60, 34), (
            targets.GetTarget(SystemRenderResourceId.BloomWideBlurredColor).Width,
            targets.GetTarget(SystemRenderResourceId.BloomWideBlurredColor).Height));
    }

    [Fact]
    public void LifetimeAnalysisFindsDisjointCompatibleRendererResources()
    {
        var graph = new SystemRenderPassGraph();
        graph.AddResourceAction("write edges", () => { }, SystemRenderResource.None,
            SystemRenderResource.SmaaEdges, SystemRenderResource.None,
            SystemRenderResource.None, priority: 0);
        graph.AddResourceAction("read edges", () => { }, SystemRenderResource.SmaaEdges,
            SystemRenderResource.None, SystemRenderResource.None,
            SystemRenderResource.None, priority: 1);
        graph.AddResourceAction("write weights", () => { }, SystemRenderResource.None,
            SystemRenderResource.SmaaWeights, SystemRenderResource.None,
            SystemRenderResource.None, priority: 2);
        graph.AddResourceAction("read weights", () => { }, SystemRenderResource.SmaaWeights,
            SystemRenderResource.None, SystemRenderResource.None,
            SystemRenderResource.None, priority: 3);

        var plan = graph.AnalyzeResourceLifetimes();

        Assert.True(plan.TryGet(SystemRenderResourceId.SmaaEdges, out var edges));
        Assert.True(plan.TryGet(SystemRenderResourceId.SmaaWeights, out var weights));
        Assert.Equal((0, 1), (edges.FirstUse, edges.LastUse));
        Assert.Equal((2, 3), (weights.FirstUse, weights.LastUse));
        Assert.True(plan.CanAlias(SystemRenderResourceId.SmaaEdges,
            SystemRenderResourceId.SmaaWeights));
        Assert.False(plan.CanAlias(SystemRenderResourceId.SmaaEdges,
            SystemRenderResourceId.SmaaEdges));
    }

    [Fact]
    public void LifetimeAnalysisExcludesExternalAndConditionalResourcesFromAliasing()
    {
        var graph = new SystemRenderPassGraph();
        graph.AddResourceAction("read edges", () => { }, SystemRenderResource.SmaaEdges,
            SystemRenderResource.None, SystemRenderResource.None,
            SystemRenderResource.None, priority: 0);
        graph.AddResourceAction("write optional weights", () => { }, SystemRenderResource.None,
            SystemRenderResource.SmaaWeights, SystemRenderResource.None,
            SystemRenderResource.SmaaWeights, priority: 1);

        var plan = graph.AnalyzeResourceLifetimes(SystemRenderResource.SmaaEdges);

        Assert.True(plan.TryGet(SystemRenderResourceId.SmaaEdges, out var edges));
        Assert.True(plan.TryGet(SystemRenderResourceId.SmaaWeights, out var weights));
        Assert.True(edges.IsExternal);
        Assert.True(weights.IsConditional);
        Assert.False(plan.CanAlias(SystemRenderResourceId.SmaaEdges,
            SystemRenderResourceId.SmaaWeights));
    }

    [Fact]
    public void AllocationPlanSharesOnlyDisjointTransientResources()
    {
        var graph = new SystemRenderPassGraph();
        graph.AddResourceAction("write edges", () => { }, SystemRenderResource.None,
            SystemRenderResource.SmaaEdges, SystemRenderResource.None,
            SystemRenderResource.None, priority: 0);
        graph.AddResourceAction("read edges", () => { }, SystemRenderResource.SmaaEdges,
            SystemRenderResource.None, SystemRenderResource.None,
            SystemRenderResource.None, priority: 1);
        graph.AddResourceAction("write weights", () => { }, SystemRenderResource.None,
            SystemRenderResource.SmaaWeights, SystemRenderResource.None,
            SystemRenderResource.None, priority: 2);
        graph.AddResourceAction("read weights", () => { }, SystemRenderResource.SmaaWeights,
            SystemRenderResource.None, SystemRenderResource.None,
            SystemRenderResource.None, priority: 3);
        graph.AddResourceAction("read external depth", () => { }, SystemRenderResource.SmaaDepth,
            SystemRenderResource.None, SystemRenderResource.SmaaDepth,
            SystemRenderResource.None, priority: 4);

        var lifetimes = graph.AnalyzeResourceLifetimes(SystemRenderResource.SmaaDepth);
        var allocations = SystemRenderResourceAllocationPlan.Create(lifetimes);

        Assert.Equal(2, allocations.Allocations.Length);
        Assert.Equal(1, allocations.SlotCount);
        Assert.Equal(allocations.Allocations[0].Slot, allocations.Allocations[1].Slot);
        Assert.DoesNotContain(allocations.Allocations.ToArray(), x =>
            x.Resource == SystemRenderResourceId.SmaaDepth);
    }

    [Fact]
    public void TargetSetCreatesAliasedColorSlotsAndSharedDepthStencilBacking()
    {
        using var context = new RenderContext(new NullRenderContext());
        var graph = new SystemRenderPassGraph();
        graph.AddResourceAction("write edges", () => { }, SystemRenderResource.None,
            SystemRenderResource.SmaaEdges, SystemRenderResource.None,
            SystemRenderResource.None, priority: 0);
        graph.AddResourceAction("read edges", () => { }, SystemRenderResource.SmaaEdges,
            SystemRenderResource.None, SystemRenderResource.None,
            SystemRenderResource.None, priority: 1);
        graph.AddResourceAction("write weights", () => { }, SystemRenderResource.None,
            SystemRenderResource.SmaaWeights, SystemRenderResource.None,
            SystemRenderResource.None, priority: 2);
        graph.AddResourceAction("read weights", () => { }, SystemRenderResource.SmaaWeights,
            SystemRenderResource.None, SystemRenderResource.None,
            SystemRenderResource.None, priority: 3);
        var allocationPlan = SystemRenderResourceAllocationPlan.Create(graph.AnalyzeResourceLifetimes());
        var extents = new SystemRenderResourceExtentContext(640, 360, 640, 360, 1024, 2);

        using var targetSet = SystemRenderResourceTargetSet.Create(context, allocationPlan, extents);

        var edgesTarget = targetSet.GetTarget(SystemRenderResourceId.SmaaEdges);
        Assert.Same(edgesTarget, targetSet.GetTarget(SystemRenderResourceId.SmaaWeights));
        Assert.Equal((640, 360), (edgesTarget.Width, edgesTarget.Height));
        Assert.Equal(SurfaceFormat.Bgra8, edgesTarget.Texture.Format);
        Assert.Same(edgesTarget.DepthBuffer, targetSet.GetDepthBuffer(SystemRenderResourceId.SmaaDepth));
        Assert.Same(edgesTarget.DepthBuffer, targetSet.GetDepthBuffer(SystemRenderResourceId.SmaaStencil));
        Assert.True(edgesTarget.DepthBuffer!.HasStencil);
        Assert.True(targetSet.EstimatedMemoryBytes > 0);
    }

    [Fact]
    public void TargetAllocationErrorsPreserveTheResourceAndBackendFailure()
    {
        using var context = new RenderContext(new NullRenderContext());
        var graph = new SystemRenderPassGraph();
        graph.AddResourceAction("write edges", () => { }, SystemRenderResource.None,
            SystemRenderResource.SmaaEdges, SystemRenderResource.None,
            SystemRenderResource.None, priority: 0);
        var allocations = SystemRenderResourceAllocationPlan.Create(graph.AnalyzeResourceLifetimes());
        var backendFailure = new Exception("Injected backend framebuffer allocation failure");

        var thrown = Assert.Throws<RenderResourceAllocationException>(() =>
            SystemRenderResourceTargetSet.Create(context, allocations,
                new SystemRenderResourceExtentContext(640, 360, 640, 360, 1, 1), null,
                resource => resource == SystemRenderResourceId.SmaaEdges ? backendFailure : null));

        Assert.Equal(SystemRenderResourceId.SmaaEdges, thrown.Resource);
        Assert.Same(backendFailure, thrown.InnerException);
    }

    [Fact]
    public void TargetSetDisposesPartialAllocationsWhenTargetCreationFails()
    {
        using var context = new RenderContext(new NullRenderContext());
        var graph = new SystemRenderPassGraph();
        graph.AddResourceAction("write edges", () => { }, SystemRenderResource.None,
            SystemRenderResource.SmaaEdges, SystemRenderResource.None,
            SystemRenderResource.None, priority: 0);
        graph.AddResourceAction("read edges", () => { }, SystemRenderResource.SmaaEdges,
            SystemRenderResource.None, SystemRenderResource.None,
            SystemRenderResource.None, priority: 1);
        var allocations = SystemRenderResourceAllocationPlan.Create(graph.AnalyzeResourceLifetimes());
        RenderTarget2D? partialTarget = null;
        var failure = new InvalidOperationException("Injected target allocation failure");

        var thrown = Assert.Throws<InvalidOperationException>(() => SystemRenderResourceTargetSet.Create(
            context, allocations, new SystemRenderResourceExtentContext(640, 360, 640, 360, 1, 1),
            target =>
            {
                partialTarget = target;
                throw failure;
            }));

        Assert.Same(failure, thrown);
        Assert.NotNull(partialTarget);
        Assert.True(partialTarget!.Texture.IsDisposed);
    }

    [Fact]
    public void AntialiasTargetBuildsSmaaAttachmentsThroughTheAllocationPlan()
    {
        using var context = new RenderContext(new NullRenderContext());
        using var target = new AntialiasTarget(context, 640, 360, AntialiasMode.SMAALow);

        Assert.Equal(AntialiasMode.SMAALow, target.Mode);
        Assert.Equal(640, target.Width);
        Assert.Equal(360, target.Height);
        Assert.NotNull(target.Target);
    }

    [Theory]
    [InlineData(AntialiasMode.MSAA2x, 2)]
    [InlineData(AntialiasMode.MSAA4x, 4)]
    [InlineData(AntialiasMode.MSAA8x, 8)]
    public void AntialiasMultisampleTargetUsesTheAllocationPlan(AntialiasMode mode, int samples)
    {
        using var context = new RenderContext(new NullRenderContext());
        using var target = new AntialiasTarget(context, 1279, 719, mode);

        Assert.Equal(samples, target.Samples);
        Assert.NotNull(target.Target);
        Assert.True(target.EstimatedMemoryBytes > 0);
        Assert.Equal(SystemRenderResourceResolveBehavior.ColorResolveSource,
            SystemRenderResourceMetadata.Get(
                SystemRenderResourceId.AntialiasMultisampleSceneColor).Resolve);
    }

    [Fact]
    public void AntialiasTargetBuildsSsaoDepthThroughTheAllocationPlan()
    {
        using var context = new RenderContext(new NullRenderContext());
        using var target = new AntialiasTarget(context, 1279, 719, AntialiasMode.None,
            hdrOutput: false, ssao: true);

        Assert.NotNull(target.SsaoDepthTarget);
        Assert.Equal((1279, 719), (target.SsaoDepthTarget!.Width, target.SsaoDepthTarget.Height));
        Assert.Equal(SurfaceFormat.Depth, target.SsaoDepthTarget.Texture.Format);
        Assert.True(target.SsaoDepthTarget.HasDepth);
        Assert.Null(target.SsaoDepthTarget.DepthBuffer);
        Assert.True(target.EstimatedMemoryBytes > 0);
    }

    [Fact]
    public void AntialiasResolveAndToneMapTargetsUseResourcePlan()
    {
        using var context = new RenderContext(new NullRenderContext());
        using var targets = AntialiasTarget.CreateAntialiasOutputTargets(
            context, 1279, 719, hdrResolve: true, ldrResolve: true, ldrToneMap: true);
        var hdr = targets.GetTarget(SystemRenderResourceId.AntialiasHdrResolveColor);
        var ldr = targets.GetTarget(SystemRenderResourceId.AntialiasLdrResolveColor);
        var toneMap = targets.GetTarget(SystemRenderResourceId.AntialiasToneMappedLdrColor);

        Assert.Equal((1279, 719), (hdr.Width, hdr.Height));
        Assert.Equal((1279, 719), (ldr.Width, ldr.Height));
        Assert.Equal((1279, 719), (toneMap.Width, toneMap.Height));
        Assert.Equal(SurfaceFormat.HdrBlendable, hdr.Texture.Format);
        Assert.Equal(SurfaceFormat.Bgra8, ldr.Texture.Format);
        Assert.Equal(SurfaceFormat.Bgra8, toneMap.Texture.Format);
        Assert.NotSame(ldr, toneMap);
        Assert.Equal(SystemRenderResourceResolveBehavior.ColorResolveDestination,
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.AntialiasHdrResolveColor).Resolve);
        Assert.Equal(SystemRenderResourceResolveBehavior.ColorResolveDestination,
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.AntialiasLdrResolveColor).Resolve);
        Assert.Null(hdr.DepthBuffer);
        Assert.Null(ldr.DepthBuffer);
        Assert.Null(toneMap.DepthBuffer);
        Assert.True(targets.EstimatedMemoryBytes > 0);
    }

    [Theory]
    [InlineData(SurfaceFormat.Bgra8)]
    [InlineData(SurfaceFormat.HdrBlendable)]
    public void AntialiasSceneTargetPlanCreatesSeparateD24Depth(SurfaceFormat format)
    {
        using var context = new RenderContext(new NullRenderContext());
        using var targets = AntialiasTarget.CreateAntialiasSceneTarget(context, 1279, 719, format);
        var scene = targets.GetTarget(SystemRenderResourceId.AntialiasSceneColor);
        var depth = targets.GetDepthBuffer(SystemRenderResourceId.AntialiasSceneDepth);

        Assert.Equal((1279, 719), (scene.Width, scene.Height));
        Assert.Equal(format, scene.Texture.Format);
        Assert.True(scene.HasDepth);
        Assert.Same(depth, scene.DepthBuffer);
        Assert.False(depth.HasStencil);
        Assert.True(targets.EstimatedMemoryBytes > 0);
    }

    [Theory]
    [InlineData(AntialiasMode.None, true, false)]
    [InlineData(AntialiasMode.None, false, true)]
    [InlineData(AntialiasMode.SMAALow, true, false)]
    public void AntialiasSceneModeKeepsPlannedColorAndDepthAttachments(
        AntialiasMode mode, bool hdr, bool ssao)
    {
        using var context = new RenderContext(new NullRenderContext());
        using var target = new AntialiasTarget(context, 1279, 719, mode, hdr, ssao);

        Assert.True(target.Target!.HasColor);
        Assert.True(target.Target.HasDepth);
    }

    [Theory]
    [InlineData(SurfaceFormat.Bgra8)]
    [InlineData(SurfaceFormat.HdrBlendable)]
    public void SsaoIntermediateUsesGraphAllocationAndRetainsSceneFormat(SurfaceFormat format)
    {
        using var context = new RenderContext(new NullRenderContext());
        using var targets = ScreenSpaceAmbientOcclusionPass.CreateIntermediateTargets(
            context, 1279, 719, format);
        var target = targets.GetTarget(SystemRenderResourceId.SsaoOutputColor);

        Assert.Equal((1279, 719), (target.Width, target.Height));
        Assert.Equal(format, target.Texture.Format);
        Assert.True(targets.EstimatedMemoryBytes > 0);
    }

    [Fact]
    public void AntialiasTargetFallbackRetriesWithoutSsaoAfterTypedDepthAllocationFailure()
    {
        using var context = new RenderContext(new NullRenderContext());
        var backendFailure = new InvalidOperationException("Injected sampleable depth allocation failure");
        var allocationFailure = new RenderResourceAllocationException(
            SystemRenderResourceId.SampleableSceneDepth, backendFailure);
        var attempts = new System.Collections.Generic.List<(bool Hdr, bool Ssao)>();
        var warnings = new System.Collections.Generic.List<string>();

        var result = AntialiasTargetFallback.Create(
            context, 640, 360, AntialiasMode.None, hdrRequested: true, ssaoRequested: true,
            (renderContext, width, height, mode, hdr, ssao) =>
            {
                attempts.Add((hdr, ssao));
                if (ssao)
                    throw allocationFailure;
                return new AntialiasTarget(renderContext, width, height, mode, hdr, ssao);
            },
            (message, _) => warnings.Add(message));

        Assert.Equal(new[] { (true, true), (true, false) }, attempts);
        Assert.True(result.SsaoAllocationFailed);
        Assert.False(result.HdrAllocationFailed);
        Assert.NotNull(result.Target);
        Assert.True(result.Target!.HdrOutputEnabled);
        Assert.False(result.Target.SsaoEnabled);
        Assert.Single(warnings);
        result.Target.Dispose();
    }

    [Fact]
    public void AntialiasTargetFallbackDropsHdrWhenOnlyHdrAllocationFails()
    {
        using var context = new RenderContext(new NullRenderContext());
        var attempts = 0;

        var result = AntialiasTargetFallback.Create(
            context, 640, 360, AntialiasMode.None, hdrRequested: true, ssaoRequested: false,
            (_, _, _, _, hdr, _) =>
            {
                attempts++;
                Assert.True(hdr);
                throw new RenderResourceAllocationException(SystemRenderResourceId.PostProcessColor,
                    new InvalidOperationException("Injected HDR target allocation failure"));
            });

        Assert.Equal(1, attempts);
        Assert.True(result.HdrAllocationFailed);
        Assert.False(result.SsaoAllocationFailed);
        Assert.Null(result.Target);
    }

    [Fact]
    public void AntialiasTargetFallbackDropsHdrAfterSsaoRetryAlsoFails()
    {
        using var context = new RenderContext(new NullRenderContext());
        var attempts = new System.Collections.Generic.List<(bool Hdr, bool Ssao)>();

        var result = AntialiasTargetFallback.Create(
            context, 640, 360, AntialiasMode.None, hdrRequested: true, ssaoRequested: true,
            (_, _, _, _, hdr, ssao) =>
            {
                attempts.Add((hdr, ssao));
                throw new RenderResourceAllocationException(
                    ssao ? SystemRenderResourceId.SampleableSceneDepth : SystemRenderResourceId.PostProcessColor,
                    new InvalidOperationException("Injected optional target allocation failure"));
            });

        Assert.Equal(new[] { (true, true), (true, false) }, attempts);
        Assert.True(result.SsaoAllocationFailed);
        Assert.True(result.HdrAllocationFailed);
        Assert.Null(result.Target);
    }

    [Fact]
    public void ResourceMetadataCoversEveryLogicalId()
    {
        Assert.Equal(SystemRenderResourceCatalog.Count, SystemRenderResourceMetadata.All.Length);
        foreach (var id in SystemRenderResourceCatalog.Resources)
            Assert.Equal(id, SystemRenderResourceMetadata.Get(id).Id);
    }

    [Fact]
    public void ResourceMetadataDescribesModeDependentTargetsAndExternalInputs()
    {
        var sceneColor = SystemRenderResourceMetadata.Get(SystemRenderResourceId.SceneColor);
        var resolvedColor = SystemRenderResourceMetadata.Get(SystemRenderResourceId.ResolvedSceneColor);
        var postProcessColor = SystemRenderResourceMetadata.Get(SystemRenderResourceId.PostProcessColor);
        var lookup = SystemRenderResourceMetadata.Get(SystemRenderResourceId.SmaaLookupTextures);
        var frameState = SystemRenderResourceMetadata.Get(SystemRenderResourceId.FrameState);

        Assert.Equal(SystemRenderResourceOwner.FrameTargetProvider, sceneColor.Owner);
        Assert.Equal(SystemRenderResourceExtentKind.Framebuffer, sceneColor.Extent);
        Assert.Equal(SystemRenderResourceResolveBehavior.ConfigurationDependent, sceneColor.Resolve);
        Assert.Equal(SystemRenderResourceResolveBehavior.ColorResolveDestination, resolvedColor.Resolve);
        Assert.Equal(SystemRenderResourceOwner.FrameTargetProvider, postProcessColor.Owner);
        Assert.Equal(SystemRenderResourceAspect.Color, postProcessColor.Aspect);
        Assert.Equal(SystemRenderResourceOwner.AssetManager, lookup.Owner);
        Assert.Equal(SystemRenderResourceExtentKind.AssetDefined, lookup.Extent);
        Assert.Equal(2, lookup.BackingCount);
        Assert.Equal(SystemRenderResourceUsage.None, frameState.Usage);
    }

    [Fact]
    public void BloomPyramidMetadataMatchesRuntimeResolutionScales()
    {
        Assert.Equal(SystemRenderResourceExtentKind.BloomQuarter,
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.BloomExtractColor).Extent);
        Assert.Equal(1f,
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.BloomBlurredColor).ScaleMultiplier);
        Assert.Equal(0.5f,
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.BloomMediumBlurredColor).ScaleMultiplier);
        Assert.Equal(0.25f,
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.BloomWideBlurredColor).ScaleMultiplier);
    }

    [Fact]
    public void ExtentResolverMatchesFramebufferPresentationShadowAndBloomDimensions()
    {
        var context = new SystemRenderResourceExtentContext(
            FramebufferWidth: 1921,
            FramebufferHeight: 1081,
            PresentationWidth: 1280,
            PresentationHeight: 720,
            ShadowMapResolution: 2048,
            ShadowCascadeCount: 4);

        AssertExtent(SystemRenderResourceId.SceneColor, context, 1921, 1081);
        AssertExtent(SystemRenderResourceId.PresentationColor, context, 1280, 720);
        AssertExtent(SystemRenderResourceId.ShadowDepth, context, 2048, 8192);
        AssertExtent(SystemRenderResourceId.BloomExtractColor, context, 481, 271);
        AssertExtent(SystemRenderResourceId.BloomBlurredColor, context, 481, 271);
        AssertExtent(SystemRenderResourceId.BloomMediumBlurredColor, context, 240, 136);
        AssertExtent(SystemRenderResourceId.BloomWideBlurredColor, context, 120, 68);

        var halfResolution = context with { BloomResolutionScale = 0.5f };
        AssertExtent(SystemRenderResourceId.BloomBlurredColor, halfResolution, 240, 136);
        AssertExtent(SystemRenderResourceId.BloomMediumBlurredColor, halfResolution, 120, 68);
        AssertExtent(SystemRenderResourceId.BloomWideBlurredColor, halfResolution, 60, 34);
    }

    [Fact]
    public void ShadowAtlasDepthTextureUsesTheRendererAllocationPlan()
    {
        var graph = new SystemRenderPassGraph();
        graph.AddPass(SystemRenderPass.ShadowMap, static () => { });
        var lifetimes = graph.AnalyzeResourceLifetimes();
        Assert.True(lifetimes.TryGet(SystemRenderResourceId.ShadowDepth, out var lifetime));
        Assert.True(lifetime.IsConditional);
        Assert.True(lifetimes.CanAllocateTransient(SystemRenderResourceId.ShadowDepth,
            includeConditional: true));
        var plan = SystemRenderResourceAllocationPlan.Create(lifetimes, includeConditional: true);
        Assert.Single(plan.Allocations.ToArray());
        Assert.Equal(SystemRenderResourceId.ShadowDepth, plan.Allocations[0].Resource);

        using var context = new RenderContext(new NullRenderContext());
        using var targets = SystemRenderResourceTargetSet.Create(context, plan,
            new SystemRenderResourceExtentContext(640, 360, 640, 360, 1024, 2));
        var target = targets.GetTarget(SystemRenderResourceId.ShadowDepth);

        Assert.Equal((1024, 2048), (target.Width, target.Height));
        Assert.Equal(SurfaceFormat.Depth, target.Texture.Format);
        Assert.True(target.HasDepth);
        Assert.Null(target.DepthBuffer);
        Assert.True(targets.EstimatedMemoryBytes > 0);
    }

    [Fact]
    public void SampleableSceneDepthUsesTheRendererAllocationPlan()
    {
        var graph = new SystemRenderPassGraph();
        graph.AddPass(SystemRenderPass.ParticleDepthPrepass, static () => { });
        var lifetimes = graph.AnalyzeResourceLifetimes();
        Assert.True(lifetimes.TryGet(SystemRenderResourceId.SampleableSceneDepth, out var lifetime));
        Assert.True(lifetime.IsConditional);
        Assert.True(lifetimes.CanAllocateTransient(SystemRenderResourceId.SampleableSceneDepth,
            includeConditional: true));
        var plan = SystemRenderResourceAllocationPlan.Create(lifetimes, includeConditional: true);
        Assert.Single(plan.Allocations.ToArray());
        Assert.Equal(SystemRenderResourceId.SampleableSceneDepth, plan.Allocations[0].Resource);

        using var context = new RenderContext(new NullRenderContext());
        using var targets = SystemRenderResourceTargetSet.Create(context, plan,
            new SystemRenderResourceExtentContext(1279, 719, 1280, 720, 1024, 2));
        var target = targets.GetTarget(SystemRenderResourceId.SampleableSceneDepth);

        Assert.Equal((1279, 719), (target.Width, target.Height));
        Assert.Equal(SurfaceFormat.Depth, target.Texture.Format);
        Assert.True(target.HasDepth);
        Assert.Null(target.DepthBuffer);
        Assert.True(targets.EstimatedMemoryBytes > 0);
    }

    [Fact]
    public void SampleableSceneDepthAllocationFailureKeepsItsResourceIdentity()
    {
        using var context = new RenderContext(new NullRenderContext());
        var graph = new SystemRenderPassGraph();
        graph.AddPass(SystemRenderPass.ParticleDepthPrepass, static () => { });
        var plan = SystemRenderResourceAllocationPlan.Create(
            graph.AnalyzeResourceLifetimes(), includeConditional: true);
        var backendFailure = new InvalidOperationException("Injected depth texture allocation failure");

        var thrown = Assert.Throws<RenderResourceAllocationException>(() =>
            SystemRenderResourceTargetSet.Create(context, plan,
                new SystemRenderResourceExtentContext(640, 360, 640, 360, 1024, 2), null,
                resource => resource == SystemRenderResourceId.SampleableSceneDepth ? backendFailure : null));

        Assert.Equal(SystemRenderResourceId.SampleableSceneDepth, thrown.Resource);
        Assert.Same(backendFailure, thrown.InnerException);
    }

    [Fact]
    public void ExtentResolverLeavesImportedAndNonGpuResourcesUnresolved()
    {
        var context = new SystemRenderResourceExtentContext(1920, 1080, 1920, 1080, 2048, 4);

        Assert.False(SystemRenderResourceExtentResolver.TryResolve(
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.SmaaLookupTextures), context, out _));
        Assert.False(SystemRenderResourceExtentResolver.TryResolve(
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.FrameState), context, out _));
    }

    [Fact]
    public void ExtentResolverRejectsInvalidInputsAndCheckedShadowOverflow()
    {
        var invalidFramebuffer = new SystemRenderResourceExtentContext(0, 1080, 1920, 1080, 2048, 4);
        var overflowShadow = new SystemRenderResourceExtentContext(1920, 1080, 1920, 1080, int.MaxValue, 2);

        Assert.Throws<ArgumentOutOfRangeException>(() => SystemRenderResourceExtentResolver.TryResolve(
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.SceneColor), invalidFramebuffer, out _));
        Assert.Throws<OverflowException>(() => SystemRenderResourceExtentResolver.TryResolve(
            SystemRenderResourceMetadata.Get(SystemRenderResourceId.ShadowDepth), overflowShadow, out _));
    }

    private static void AssertExtent(
        SystemRenderResourceId id,
        SystemRenderResourceExtentContext context,
        int expectedWidth,
        int expectedHeight)
    {
        Assert.True(SystemRenderResourceExtentResolver.TryResolve(
            SystemRenderResourceMetadata.Get(id), context, out var dimensions));
        Assert.Equal(new SystemRenderResourceDimensions(expectedWidth, expectedHeight), dimensions);
    }

    [Fact]
    public void ReusesCachedScheduleAfterEquivalentFrameGraphRebuild()
    {
        var graph = new SystemRenderPassGraph();
        var executions = 0;

        graph.AddAction("Frame setup", () => executions++, priority: 0);
        graph.Execute();

        graph.Reset();
        graph.AddAction("Frame setup", () => executions++, priority: 0);
        graph.Execute();

        Assert.Equal(2, executions);
    }

    [Fact]
    public void ResourceReadRunsBeforeNextWriterEvenWhenItsPriorityIsLater()
    {
        var graph = new SystemRenderPassGraph();
        var executionOrder = new System.Collections.Generic.List<string>();

        graph.AddPass(SystemRenderPass.FrameClear, () => executionOrder.Add("clear"));
        graph.AddResourceAction("Resolve", () => executionOrder.Add("resolve"),
            reads: SystemRenderResource.SceneColor,
            writes: SystemRenderResource.PresentationColor,
            optionalReads: SystemRenderResource.None,
            optionalWrites: SystemRenderResource.None,
            priority: 100);
        graph.AddPass(SystemRenderPass.Opaque, () => executionOrder.Add("opaque"));

        graph.Execute();

        Assert.Equal(new[] { "clear", "resolve", "opaque" }, executionOrder);
    }

    [Fact]
    public void FrameStateResourceSchedulesForwardRendererPasses()
    {
        var graph = new SystemRenderPassGraph();
        var executionOrder = new System.Collections.Generic.List<string>();

        graph.AddPass(SystemRenderPass.FrameClear, () => executionOrder.Add("clear"));
        graph.AddResourceAction("Frame setup", () => executionOrder.Add("setup"),
            reads: SystemRenderResource.None,
            writes: SystemRenderResource.FrameState,
            optionalReads: SystemRenderResource.None,
            optionalWrites: SystemRenderResource.None,
            priority: 1,
            after: SystemRenderPassGraph.Name(SystemRenderPass.FrameClear));
        graph.AddPass(SystemRenderPass.SsaoDepthPrepass, () => executionOrder.Add("sampleable depth"),
            SystemRenderResource.FrameState);
        graph.AddPass(SystemRenderPass.DepthPrepass, () => executionOrder.Add("depth"),
            SystemRenderResource.FrameState);
        graph.AddPass(SystemRenderPass.ShadowMap, () => executionOrder.Add("shadow"),
            SystemRenderResource.FrameState);
        graph.AddPass(SystemRenderPass.Opaque, () => executionOrder.Add("opaque"),
            SystemRenderResource.FrameState);
        graph.AddPass(SystemRenderPass.StarsAndNebula, () => executionOrder.Add("stars"),
            SystemRenderResource.FrameState);
        graph.AddResourceAction("Opaque hook", () => executionOrder.Add("opaque hook"),
            reads: SystemRenderResource.FrameState | SystemRenderResource.SceneColor |
                   SystemRenderResource.SceneDepth,
            writes: SystemRenderResource.SceneColor | SystemRenderResource.SceneDepth,
            optionalReads: SystemRenderResource.SceneDepth,
            optionalWrites: SystemRenderResource.SceneDepth,
            priority: 11);
        graph.AddPass(SystemRenderPass.Transparent, () => executionOrder.Add("transparent"),
            SystemRenderResource.FrameState);
        graph.AddResourceAction("Physics hook", () => executionOrder.Add("physics"),
            reads: SystemRenderResource.FrameState | SystemRenderResource.SceneColor |
                   SystemRenderResource.SceneDepth,
            writes: SystemRenderResource.SceneColor,
            optionalReads: SystemRenderResource.SceneDepth,
            optionalWrites: SystemRenderResource.None,
            priority: 13);
        graph.AddResourceAction("Debug overlay", () => executionOrder.Add("debug"),
            reads: SystemRenderResource.FrameState | SystemRenderResource.SceneColor |
                   SystemRenderResource.SceneDepth,
            writes: SystemRenderResource.SceneColor,
            optionalReads: SystemRenderResource.SceneDepth,
            optionalWrites: SystemRenderResource.None,
            priority: 14);
        graph.AddResourceAction("AA resolve", () => executionOrder.Add("resolve"),
            reads: SystemRenderResource.FrameState | SystemRenderResource.SceneColor,
            writes: SystemRenderResource.PresentationColor,
            optionalReads: SystemRenderResource.None,
            optionalWrites: SystemRenderResource.None,
            priority: 15);

        graph.Execute();

        Assert.Equal(new[]
        {
            "clear", "setup", "sampleable depth", "depth", "shadow", "opaque", "stars",
            "opaque hook", "transparent", "physics", "debug", "resolve"
        }, executionOrder);
    }
}

public class SystemRenderPassExecutionTests
{
    [Fact]
    public void EndRejectsMissingRequiredColorAttachmentWrite()
    {
        var execution = new SystemRenderPassExecution();
        execution.Begin(SystemRenderPass.FrameClear);

        var error = Assert.Throws<InvalidOperationException>(() =>
            execution.End(SystemRenderPass.FrameClear,
                SystemRenderResource.SceneDepth | SystemRenderResource.SceneStencil));

        Assert.Contains("SceneColor", error.Message);
    }

    [Fact]
    public void EndAllowsMissingOptionalDepthAndStencilWrites()
    {
        var execution = new SystemRenderPassExecution();
        execution.Begin(SystemRenderPass.FrameClear);

        execution.End(SystemRenderPass.FrameClear, SystemRenderResource.SceneColor);

        Assert.Equal(SystemRenderResource.SceneColor, execution.AvailableResources);
    }
}

public class SystemRenderSubpassExecutionTests
{
    [Fact]
    public void AbortedSubpassDoesNotPublishItsOutputs()
    {
        var execution = new SystemRenderSubpassExecution();
        execution.Reset(SystemRenderResource.SceneColor | SystemRenderResource.PostProcessColor);
        execution.Begin(SystemRenderSubpass.BloomExtract);

        execution.Abort(SystemRenderSubpass.BloomExtract);

        var error = Assert.Throws<InvalidOperationException>(() =>
            execution.Begin(SystemRenderSubpass.BloomHorizontalBlur));
        Assert.Contains("BloomExtractColor", error.Message);
    }

    [Fact]
    public void CompletedSubpassPublishesItsOutputToFollowingPass()
    {
        var execution = new SystemRenderSubpassExecution();
        execution.Reset(SystemRenderResource.SceneColor | SystemRenderResource.PostProcessColor);
        execution.Begin(SystemRenderSubpass.BloomExtract);
        execution.End(SystemRenderSubpass.BloomExtract);

        execution.Begin(SystemRenderSubpass.BloomHorizontalBlur);
        execution.Abort(SystemRenderSubpass.BloomHorizontalBlur);
    }

    [Fact]
    public void MismatchedAbortDoesNotCloseActiveSubpass()
    {
        var execution = new SystemRenderSubpassExecution();
        execution.Reset(SystemRenderResource.SceneColor | SystemRenderResource.PostProcessColor);
        execution.Begin(SystemRenderSubpass.BloomExtract);

        var error = Assert.Throws<InvalidOperationException>(() =>
            execution.Abort(SystemRenderSubpass.BloomHorizontalBlur));

        Assert.Contains("aborted without a matching begin", error.Message);
        Assert.Throws<InvalidOperationException>(() =>
            execution.Begin(SystemRenderSubpass.BloomHorizontalBlur));
        execution.Abort(SystemRenderSubpass.BloomExtract);
    }
}
