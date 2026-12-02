using System;
using System.Collections.Generic;
using LibreLancer.Graphics.Backends;

namespace LibreLancer.Graphics;

/// <summary>
/// Backend-created targets for a resolved allocation plan. Each physical slot
/// owns one color target; shared depth/stencil attachments are retained once
/// and attached to every compatible target that declares them.
/// </summary>
public sealed class SystemRenderResourceTargetSet : IDisposable
{
    private readonly Dictionary<SystemRenderResourceId, RenderTarget2D> targets;
    private readonly Dictionary<SystemRenderResourceId, IMultisampleTarget> multisampleTargets;
    private readonly Dictionary<SystemRenderResourceId, DepthBuffer> depthBuffers;
    private readonly RenderResourceScope ownedResources;
    private bool disposed;

    private SystemRenderResourceTargetSet(Dictionary<SystemRenderResourceId, RenderTarget2D> targets,
        Dictionary<SystemRenderResourceId, IMultisampleTarget> multisampleTargets,
        Dictionary<SystemRenderResourceId, DepthBuffer> depthBuffers, RenderResourceScope ownedResources)
    {
        this.targets = targets;
        this.multisampleTargets = multisampleTargets;
        this.depthBuffers = depthBuffers;
        this.ownedResources = ownedResources;
    }

    public long EstimatedMemoryBytes
    {
        get
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            long total = 0;
            var countedTargets = new HashSet<RenderTarget2D>();
            foreach (var target in targets.Values)
                if (countedTargets.Add(target))
                    total = checked(total + target.Texture.EstimatedTextureMemory);
            var countedMultisample = new HashSet<IMultisampleTarget>();
            foreach (var target in multisampleTargets.Values)
                if (countedMultisample.Add(target))
                    total = checked(total + target.EstimatedMemoryBytes);
            var countedDepth = new HashSet<DepthBuffer>();
            foreach (var depth in depthBuffers.Values)
                if (countedDepth.Add(depth))
                    total = checked(total + depth.EstimatedMemoryBytes);
            return total;
        }
    }

    public static SystemRenderResourceTargetSet Create(RenderContext context,
        SystemRenderResourceAllocationPlan plan, SystemRenderResourceExtentContext extents) =>
        Create(context, plan, extents, null);

    internal static SystemRenderResourceTargetSet Create(RenderContext context,
        SystemRenderResourceAllocationPlan plan, SystemRenderResourceExtentContext extents,
        Action<RenderTarget2D>? targetCreated,
        Func<SystemRenderResourceId, Exception?>? allocationFailure = null,
        Func<SystemRenderResourceId, SurfaceFormat?>? formatOverride = null,
        Func<SystemRenderResourceId, int?>? sampleCountOverride = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(plan);
        var scope = new RenderResourceScope();
        var targets = new Dictionary<SystemRenderResourceId, RenderTarget2D>();
        var multisampleTargets = new Dictionary<SystemRenderResourceId, IMultisampleTarget>();
        var depthBuffers = new Dictionary<SystemRenderResourceId, DepthBuffer>();
        var sharedDepths = new Dictionary<(SystemRenderResource Depth, SystemRenderResource Stencil),
            (DepthBuffer Buffer, int Width, int Height)>();
        try
        {
            for (var slot = 0; slot < plan.SlotCount; slot++)
            {
                var description = plan.GetSlotDescription(slot);
                if (!SystemRenderResourceExtentResolver.TryResolve(description, extents, out var dimensions))
                    throw new NotSupportedException(
                        $"Render resource '{description.Id}' has no resolvable allocation extent.");
                var members = GetSlotMembers(plan, slot);
                if (members.Length == 0)
                    throw new InvalidOperationException($"Allocation slot {slot} has no logical resources.");

                if (IsMultisampleColor(description))
                {
                    ValidateMultisampleDescription(description);
                    var samples = sampleCountOverride?.Invoke(members[0]) ?? 0;
                    if (samples < 2)
                        throw new NotSupportedException(
                            $"Render resource '{description.Id}' requires a selected multisample count of at least two.");
                    var multisampleFormat = formatOverride?.Invoke(members[0]) ??
                        throw new NotSupportedException(
                            $"Render resource '{description.Id}' requires a multisample color format override.");
                    var multisampleTarget = scope.Own(Allocate(members[0],
                        () => context.Backend.CreateMultisampleTarget(
                            dimensions.Width, dimensions.Height, samples, multisampleFormat), allocationFailure));
                    foreach (var member in members)
                        multisampleTargets.Add(member, multisampleTarget);
                    continue;
                }

                if (IsSampleableDepthTexture(description))
                {
                    ValidateDepthTextureDescription(description);
                    var depthTarget = scope.Own(Allocate(members[0],
                        () => new RenderTarget2D(context, dimensions.Width, dimensions.Height, SurfaceFormat.Depth),
                        allocationFailure));
                    foreach (var member in members)
                        targets.Add(member, depthTarget);
                    targetCreated?.Invoke(depthTarget);
                    continue;
                }

                ValidateColorDescription(description);
                var format = ResolveColorFormat(description, formatOverride?.Invoke(members[0]));
                var auxiliary = GetAuxiliaryAttachments(members[0]);
                for (var i = 1; i < members.Length; i++)
                    if (GetAuxiliaryAttachments(members[i]) != auxiliary)
                        throw new InvalidOperationException(
                            $"Allocation slot {slot} aliases resources with different depth/stencil attachments.");

                DepthBuffer? depthBuffer = null;
                if (auxiliary.Depth != SystemRenderResource.None || auxiliary.Stencil != SystemRenderResource.None)
                {
                    var key = auxiliary;
                    if (sharedDepths.TryGetValue(key, out var existing))
                    {
                        if (existing.Width != dimensions.Width || existing.Height != dimensions.Height)
                            throw new InvalidOperationException(
                                $"Shared depth/stencil attachment for slot {slot} has incompatible dimensions.");
                        depthBuffer = existing.Buffer;
                    }
                    else
                    {
                        var depthResource = FirstResource(auxiliary.Depth, auxiliary.Stencil);
                        var depthDescription = SystemRenderResourceMetadata.Get(depthResource);
                        if (!SystemRenderResourceExtentResolver.TryResolve(depthDescription, extents,
                                out var depthDimensions) || depthDimensions != dimensions)
                            throw new InvalidOperationException(
                                $"Depth/stencil attachment '{depthResource}' does not match color target dimensions.");
                        var stencil = auxiliary.Stencil != SystemRenderResource.None;
                        ValidateDepthAttachment(auxiliary, stencil);
                        depthBuffer = scope.Own(Allocate(FirstResource(auxiliary.Depth, auxiliary.Stencil),
                            () => new DepthBuffer(context, dimensions.Width, dimensions.Height, stencil),
                            allocationFailure));
                        sharedDepths.Add(key, (depthBuffer, dimensions.Width, dimensions.Height));
                        AddDepthAliases(depthBuffers, auxiliary, depthBuffer);
                    }
                }

                var target = scope.Own(Allocate(members[0],
                    () => new RenderTarget2D(context, dimensions.Width, dimensions.Height,
                        depthBuffer, false, format), allocationFailure));
                foreach (var member in members)
                    targets.Add(member, target);
                targetCreated?.Invoke(target);
            }
            return new SystemRenderResourceTargetSet(targets, multisampleTargets, depthBuffers, scope);
        }
        catch (Exception constructionError)
        {
            try
            {
                scope.Dispose();
            }
            catch (Exception disposalError)
            {
                throw new AggregateException(
                    "Render-resource target creation failed and partial resources could not all be released.",
                    constructionError, disposalError);
            }
            throw;
        }
    }

    private static T Allocate<T>(SystemRenderResourceId resource, Func<T> create,
        Func<SystemRenderResourceId, Exception?>? allocationFailure) where T : class
    {
        try
        {
            var injected = allocationFailure?.Invoke(resource);
            if (injected != null)
                throw injected;
            return create();
        }
        catch (Exception ex) when (ex is not RenderResourceAllocationException)
        {
            throw new RenderResourceAllocationException(resource, ex);
        }
    }

    public RenderTarget2D GetTarget(SystemRenderResourceId resource)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return targets.TryGetValue(resource, out var target)
            ? target
            : throw new KeyNotFoundException($"Render resource '{resource}' has no allocated color target.");
    }

    internal IMultisampleTarget GetMultisampleTarget(SystemRenderResourceId resource)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return multisampleTargets.TryGetValue(resource, out var target)
            ? target
            : throw new KeyNotFoundException(
                $"Render resource '{resource}' has no allocated multisample target.");
    }

    public DepthBuffer GetDepthBuffer(SystemRenderResourceId resource)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return depthBuffers.TryGetValue(resource, out var depth)
            ? depth
            : throw new KeyNotFoundException($"Render resource '{resource}' has no allocated depth/stencil buffer.");
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        try
        {
            ownedResources.Dispose();
        }
        finally
        {
            targets.Clear();
            multisampleTargets.Clear();
            depthBuffers.Clear();
        }
    }

    private static SystemRenderResourceId[] GetSlotMembers(
        SystemRenderResourceAllocationPlan plan, int slot)
    {
        var members = new List<SystemRenderResourceId>();
        foreach (var allocation in plan.Allocations)
            if (allocation.Slot == slot)
                members.Add(allocation.Resource);
        return members.ToArray();
    }

    private static bool IsSampleableDepthTexture(SystemRenderResourceDescription description) =>
        description.Aspect == SystemRenderResourceAspect.Depth &&
        description.Format == SystemRenderAttachmentFormat.DepthTexture;

    private static bool IsMultisampleColor(SystemRenderResourceDescription description) =>
        description.Aspect == SystemRenderResourceAspect.Color &&
        description.Format == SystemRenderAttachmentFormat.MultisampleColor;

    private static void ValidateMultisampleDescription(SystemRenderResourceDescription description)
    {
        var requiredUsage = SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.ResolveSource;
        if (!IsMultisampleColor(description) ||
            description.Extent != SystemRenderResourceExtentKind.Framebuffer ||
            (description.Usage & requiredUsage) != requiredUsage ||
            description.Samples != SystemRenderSampleCount.ModeSelected ||
            description.Resolve != SystemRenderResourceResolveBehavior.ColorResolveSource ||
            description.BackingCount != 1)
            throw new NotSupportedException(
                $"Render resource '{description.Id}' is not a supported mode-selected multisample color target.");
    }

    private static void ValidateDepthTextureDescription(SystemRenderResourceDescription description)
    {
        var requiredUsage = SystemRenderResourceUsage.DepthStencilAttachment | SystemRenderResourceUsage.Sampled;
        if (!IsSampleableDepthTexture(description) ||
            description.Extent is not (SystemRenderResourceExtentKind.Framebuffer or
                SystemRenderResourceExtentKind.ShadowAtlas) ||
            (description.Usage & requiredUsage) != requiredUsage ||
            description.Samples != SystemRenderSampleCount.Single ||
            description.Resolve != SystemRenderResourceResolveBehavior.None || description.BackingCount != 1)
            throw new NotSupportedException(
                $"Render resource '{description.Id}' is not a supported single-sample depth texture.");
    }

    private static void ValidateColorDescription(SystemRenderResourceDescription description)
    {
        if (description.Aspect != SystemRenderResourceAspect.Color ||
            (description.Usage & SystemRenderResourceUsage.ColorAttachment) == 0)
            throw new NotSupportedException(
                $"Render resource '{description.Id}' is not a color attachment allocation.");
        if (description.Samples != SystemRenderSampleCount.Single ||
            description.Resolve is not (SystemRenderResourceResolveBehavior.None or
                SystemRenderResourceResolveBehavior.ColorResolveDestination) ||
            (description.Resolve == SystemRenderResourceResolveBehavior.ColorResolveDestination &&
                (description.Usage & SystemRenderResourceUsage.ResolveDestination) == 0) ||
            description.BackingCount != 1)
            throw new NotSupportedException(
                $"Render resource '{description.Id}' requires unsupported sample or resolve behavior.");
    }

    private static SurfaceFormat ResolveColorFormat(SystemRenderResourceDescription description,
        SurfaceFormat? formatOverride) =>
        description.Format switch
        {
            SystemRenderAttachmentFormat.Bgra8 => SurfaceFormat.Bgra8,
            SystemRenderAttachmentFormat.HdrBlendable => SurfaceFormat.HdrBlendable,
            SystemRenderAttachmentFormat.SceneCompatibleColor => formatOverride ??
                throw new NotSupportedException(
                    $"Render resource '{description.Id}' requires a scene-compatible format override."),
            _ => throw new NotSupportedException(
                $"Render resource '{description.Id}' format '{description.Format}' has no target mapping.")
        };

    private static (SystemRenderResource Depth, SystemRenderResource Stencil)
        GetAuxiliaryAttachments(SystemRenderResourceId resource)
    {
        var colorMask = SystemRenderResourceCatalog.ToMask(resource);
        var depth = SystemRenderResource.None;
        var stencil = SystemRenderResource.None;
        foreach (var pass in Enum.GetValues<SystemRenderSubpass>())
        {
            var descriptor = SystemRenderPasses.GetSubpass(pass);
            if (descriptor.Color?.Resource != colorMask)
                continue;
            depth |= descriptor.Depth?.Resource ?? SystemRenderResource.None;
            stencil |= descriptor.Stencil?.Resource ?? SystemRenderResource.None;
        }
        if (!IsSingleResourceOrNone(depth) || !IsSingleResourceOrNone(stencil))
            throw new InvalidOperationException(
                $"Resource '{resource}' is attached with conflicting depth/stencil resources.");
        return (depth, stencil);
    }

    private static SystemRenderResourceId FirstResource(SystemRenderResource depth,
        SystemRenderResource stencil)
    {
        var resources = depth != SystemRenderResource.None ? depth : stencil;
        foreach (var id in SystemRenderResourceCatalog.Resources)
            if ((SystemRenderResourceCatalog.ToMask(id) & resources) != SystemRenderResource.None)
                return id;
        throw new InvalidOperationException("A depth/stencil attachment has no logical resource ID.");
    }

    private static void ValidateDepthAttachment(
        (SystemRenderResource Depth, SystemRenderResource Stencil) attachments, bool hasStencil)
    {
        if (attachments.Depth != SystemRenderResource.None && attachments.Stencil != SystemRenderResource.None &&
            attachments.Depth != attachments.Stencil)
        {
            var depthDescription = GetDescriptionForMask(attachments.Depth);
            var stencilDescription = GetDescriptionForMask(attachments.Stencil);
            if (depthDescription.Format != SystemRenderAttachmentFormat.Depth24Stencil8 ||
                stencilDescription.Format != SystemRenderAttachmentFormat.Depth24Stencil8)
                throw new NotSupportedException("Separate depth/stencil IDs must declare a combined D24S8 backing.");
        }
        else
        {
            var description = GetDescriptionForMask(attachments.Depth | attachments.Stencil);
            if (description.Format is not (SystemRenderAttachmentFormat.Depth24 or
                SystemRenderAttachmentFormat.Depth24Stencil8))
                throw new NotSupportedException(
                    $"Depth attachment format '{description.Format}' has no renderbuffer mapping.");
            if (hasStencil && description.Format != SystemRenderAttachmentFormat.Depth24Stencil8)
                throw new NotSupportedException("Stencil attachment requires a D24S8 backing.");
        }
    }

    private static bool IsSingleResourceOrNone(SystemRenderResource resources)
    {
        var bits = (uint)resources;
        return bits == 0 || (bits & (bits - 1)) == 0;
    }

    private static SystemRenderResourceDescription GetDescriptionForMask(SystemRenderResource resource) =>
        SystemRenderResourceMetadata.Get(FirstResource(resource, SystemRenderResource.None));

    private static void AddDepthAliases(
        Dictionary<SystemRenderResourceId, DepthBuffer> destination,
        (SystemRenderResource Depth, SystemRenderResource Stencil) attachments,
        DepthBuffer buffer)
    {
        foreach (var id in SystemRenderResourceCatalog.Resources)
        {
            var mask = SystemRenderResourceCatalog.ToMask(id);
            if (((attachments.Depth | attachments.Stencil) & mask) != SystemRenderResource.None)
                destination[id] = buffer;
        }
    }
}
