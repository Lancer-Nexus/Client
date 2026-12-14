using System;
using System.Collections.Generic;

namespace LibreLancer.Graphics;

/// <summary>GPU phases currently exposed by the system renderer.</summary>
public enum SystemRenderPass
{
    FrameClear,
    ShadowMap,
    DepthPrepass,
    Opaque,
    StarsAndNebula,
    Transparent,
    AntialiasResolve,
    SsaoDepthPrepass,
    ParticleDepthPrepass
}

[Flags]
public enum SystemRenderResource
{
    None = 0,
    SceneColor = 1 << 0,
    SceneDepth = 1 << 1,
    PresentationColor = 1 << 2,
    SmaaEdges = 1 << 3,
    SmaaWeights = 1 << 4,
    SmaaStencil = 1 << 5,
    SmaaLookupTextures = 1 << 6,
    SmaaDepth = 1 << 7,
    SceneStencil = 1 << 8,
    ShadowDepth = 1 << 9,
    BloomExtractColor = 1 << 10,
    BloomHorizontalColor = 1 << 11,
    BloomBlurredColor = 1 << 12,
    BloomMediumHorizontalColor = 1 << 13,
    BloomMediumBlurredColor = 1 << 14,
    BloomWideHorizontalColor = 1 << 15,
    BloomWideBlurredColor = 1 << 16,
    SampleableSceneDepth = 1 << 17,
    FrameState = 1 << 18,
    ResolvedSceneColor = 1 << 19,
    PostProcessColor = 1 << 20,
    SsaoOutputColor = 1 << 21,
    AntialiasHdrResolveColor = 1 << 22,
    AntialiasLdrResolveColor = 1 << 23,
    AntialiasToneMappedLdrColor = 1 << 24,
    AntialiasSceneColor = 1 << 25,
    AntialiasSceneDepth = 1 << 26,
    AntialiasMultisampleSceneColor = 1 << 27
}

public enum SystemRenderTargetRole
{
    Scene,
    ShadowMap,
    Presentation,
    SmaaEdges,
    SmaaBlendWeights,
    PostProcess
}

public enum SystemRenderAttachmentFormat
{
    ActiveTarget,
    CallerDefined,
    Bgra8,
    MultisampleColor,
    Rgba8,
    Rgba16Float,
    RgbaImplementationDefined,
    Depth24,
    Depth24Stencil8,
    DepthTexture,
    HdrBlendable,
    SceneCompatibleColor
}

public enum SystemRenderLoadOperation { None, Load, Clear, DontCare }
public enum SystemRenderStoreOperation { None, Store, ResolveColor }
public enum SystemRenderSampleCount { Single, ModeSelected }

/// <summary>Describes one attachment's format and content lifetime in a pass.</summary>
public readonly record struct SystemRenderAttachmentContract(
    SystemRenderResource Resource,
    SystemRenderAttachmentFormat Format,
    SystemRenderLoadOperation Load,
    SystemRenderStoreOperation Store,
    bool Optional = false,
    SystemRenderSampleCount Samples = SystemRenderSampleCount.Single);

/// <summary>
/// Metadata for the current forward renderer path. The pass graph schedules
/// callbacks from these contracts; target bindings remain owned by the renderer.
/// </summary>
public readonly record struct SystemRenderPassDescriptor(
    SystemRenderPass Pass,
    string Name,
    SystemRenderResource Reads,
    SystemRenderResource Writes,
    SystemRenderTargetRole Target,
    SystemRenderAttachmentContract? Color,
    SystemRenderAttachmentContract? Depth,
    SystemRenderAttachmentContract? Stencil,
    bool Conditional = false,
    SystemRenderResource OptionalReads = SystemRenderResource.None,
    int ExecutionOrder = -1)
{
    public SystemRenderResourceSet ReadResources => SystemRenderResourceSet.FromMask(Reads);
    public SystemRenderResourceSet WriteResources => SystemRenderResourceSet.FromMask(Writes);
    public SystemRenderResourceSet OptionalReadResources => SystemRenderResourceSet.FromMask(OptionalReads);
}

/// <summary>Checks the pass order and resource dependencies of one real frame.</summary>
public sealed class SystemRenderPassExecution
{
    private static readonly SystemRenderPass[] RequiredPasses =
    [SystemRenderPass.FrameClear, SystemRenderPass.Opaque, SystemRenderPass.Transparent];
    private SystemRenderResourceSet available;
    private SystemRenderResourceSet requiredBeforeTransparent;
    private SystemRenderPass? activePass;
    private int lastOrder = -1;
    private uint completedMask;

    public SystemRenderResource AvailableResources => available.ToMask();

    private bool IsCompleted(SystemRenderPass pass) =>
        (completedMask & (1u << (int)pass)) != 0;

    public void Reset()
    {
        available = SystemRenderResourceSet.Empty;
        requiredBeforeTransparent = SystemRenderResourceSet.Empty;
        activePass = null;
        lastOrder = -1;
        completedMask = 0;
    }

    public void RequireBeforeTransparent(SystemRenderResource resources) =>
        requiredBeforeTransparent = requiredBeforeTransparent.Union(
            SystemRenderResourceSet.FromMask(resources));

    public void Begin(SystemRenderPass pass)
    {
        if (activePass != null)
            throw new InvalidOperationException(
                $"Render pass '{SystemRenderPasses.Get(activePass.Value).Name}' is still active.");

        var order = GetOrder(pass);
        var descriptor = SystemRenderPasses.Get(pass);
        if (order < lastOrder || IsCompleted(pass))
            throw new InvalidOperationException(
                $"Render pass '{descriptor.Name}' is out of order or was executed more than once.");

        var prerequisite = pass switch
        {
            SystemRenderPass.SsaoDepthPrepass or SystemRenderPass.ParticleDepthPrepass or
                SystemRenderPass.DepthPrepass or SystemRenderPass.ShadowMap or
                SystemRenderPass.Opaque => SystemRenderPass.FrameClear,
            SystemRenderPass.StarsAndNebula or SystemRenderPass.Transparent => SystemRenderPass.Opaque,
            _ => (SystemRenderPass?)null
        };
        if (prerequisite is { } requiredPass && !IsCompleted(requiredPass))
            throw new InvalidOperationException(
                $"Render pass '{descriptor.Name}' requires '{SystemRenderPasses.Get(requiredPass).Name}' first.");

        var required = descriptor.ReadResources.Except(descriptor.OptionalReadResources);
        if (pass == SystemRenderPass.Transparent)
            required = required.Union(requiredBeforeTransparent);
        var missing = required.Except(available);
        if (!missing.IsEmpty)
            throw new InvalidOperationException(
                $"Render pass '{descriptor.Name}' reads unavailable frame resources {missing.ToMask()}.");

        lastOrder = order;
        activePass = pass;
    }

    public void End(SystemRenderPass pass, SystemRenderResource availableWrites)
    {
        if (activePass != pass)
            throw new InvalidOperationException(
                $"Render pass '{SystemRenderPasses.Get(pass).Name}' ended without a matching begin.");
        var descriptor = SystemRenderPasses.Get(pass);
        var typedWrites = SystemRenderResourceSet.FromMask(availableWrites);
        var undeclaredWrites = typedWrites.Except(descriptor.WriteResources);
        if (!undeclaredWrites.IsEmpty)
            throw new InvalidOperationException(
                $"Render pass '{descriptor.Name}' published undeclared resources {undeclaredWrites.ToMask()}.");
        var optionalWrites = SystemRenderResourceSet.FromMask(
            (descriptor.Color is { Optional: true } color ? color.Resource : SystemRenderResource.None) |
            (descriptor.Depth is { Optional: true } depth ? depth.Resource : SystemRenderResource.None) |
            (descriptor.Stencil is { Optional: true } stencil ? stencil.Resource : SystemRenderResource.None));
        var missingRequiredWrites = descriptor.WriteResources.Except(optionalWrites).Except(typedWrites);
        if (!missingRequiredWrites.IsEmpty)
            throw new InvalidOperationException(
                $"Render pass '{descriptor.Name}' did not publish required resources {missingRequiredWrites.ToMask()}.");
        available = available.Union(typedWrites);
        completedMask |= 1u << (int)pass;
        activePass = null;
    }

    public void Abort(SystemRenderPass pass)
    {
        if (activePass != pass)
            throw new InvalidOperationException(
                $"Render pass '{SystemRenderPasses.Get(pass).Name}' aborted without a matching begin.");
        activePass = null;
    }

    public void CompleteFrame()
    {
        if (activePass != null)
            throw new InvalidOperationException(
                $"Render frame ended while pass '{SystemRenderPasses.Get(activePass.Value).Name}' was active.");
        foreach (var required in RequiredPasses)
        {
            if (!IsCompleted(required))
                throw new InvalidOperationException(
                    $"Render frame ended before required pass '{SystemRenderPasses.Get(required).Name}'.");
        }
    }

    private static int GetOrder(SystemRenderPass pass)
    {
        var descriptor = SystemRenderPasses.Get(pass);
        if (descriptor.ExecutionOrder < 0)
            throw new InvalidOperationException(
                $"Pass '{descriptor.Name}' is not part of the SystemRenderer frame sequence.");
        return descriptor.ExecutionOrder;
    }
}

/// <summary>Schedules the executable SystemRenderer pass callbacks by resource and explicit dependencies.</summary>
public sealed class SystemRenderPassGraph
{
    private sealed class Node
    {
        public string Name { get; private set; } = string.Empty;
        public SystemRenderPass? Pass { get; private set; }
        public SystemRenderResourceSet RequiredReads { get; private set; }
        public SystemRenderResourceSet Reads { get; private set; }
        public SystemRenderResourceSet Writes { get; private set; }
        public SystemRenderResourceSet OptionalReads { get; private set; }
        public SystemRenderResourceSet OptionalWrites { get; private set; }
        public Action? Execute { get; private set; }
        public string? After { get; private set; }
        public string[]? AdditionalAfter { get; private set; }
        public int Priority { get; private set; }

        public void Configure(string name, SystemRenderPass? pass, SystemRenderResource requiredReads,
            SystemRenderResource reads, SystemRenderResource writes, SystemRenderResource optionalReads,
            SystemRenderResource optionalWrites, Action execute, string? after,
            string[]? additionalAfter, int priority)
        {
            Name = name;
            Pass = pass;
            RequiredReads = SystemRenderResourceSet.FromMask(requiredReads);
            Reads = SystemRenderResourceSet.FromMask(reads);
            Writes = SystemRenderResourceSet.FromMask(writes);
            OptionalReads = SystemRenderResourceSet.FromMask(optionalReads);
            OptionalWrites = SystemRenderResourceSet.FromMask(optionalWrites);
            Execute = execute;
            After = after;
            AdditionalAfter = additionalAfter;
            Priority = priority;
        }

        public void Reset()
        {
            Name = string.Empty;
            Pass = null;
            RequiredReads = SystemRenderResourceSet.Empty;
            Reads = SystemRenderResourceSet.Empty;
            Writes = SystemRenderResourceSet.Empty;
            OptionalReads = SystemRenderResourceSet.Empty;
            OptionalWrites = SystemRenderResourceSet.Empty;
            Execute = null;
            After = null;
            AdditionalAfter = null;
            Priority = 0;
        }
    }

    private readonly record struct NodeTopology(
        string Name,
        SystemRenderPass? Pass,
        SystemRenderResourceSet RequiredReads,
        SystemRenderResourceSet Reads,
        SystemRenderResourceSet Writes,
        SystemRenderResourceSet OptionalReads,
        SystemRenderResourceSet OptionalWrites,
        string? After,
        string[]? AdditionalAfter,
        int Priority)
    {
        public static NodeTopology Capture(Node node) => new(
            node.Name, node.Pass, node.RequiredReads, node.Reads, node.Writes,
            node.OptionalReads, node.OptionalWrites, node.After,
            node.AdditionalAfter is { } dependencies ? (string[])dependencies.Clone() : null,
            node.Priority);

        public bool Matches(Node node)
        {
            if (!string.Equals(Name, node.Name, StringComparison.Ordinal) || Pass != node.Pass ||
                RequiredReads != node.RequiredReads || Reads != node.Reads || Writes != node.Writes ||
                OptionalReads != node.OptionalReads || OptionalWrites != node.OptionalWrites ||
                !string.Equals(After, node.After, StringComparison.Ordinal) || Priority != node.Priority)
                return false;

            if (AdditionalAfter == null || node.AdditionalAfter == null)
                return AdditionalAfter == node.AdditionalAfter;
            if (AdditionalAfter.Length != node.AdditionalAfter.Length)
                return false;
            for (var i = 0; i < AdditionalAfter.Length; i++)
                if (!string.Equals(AdditionalAfter[i], node.AdditionalAfter[i], StringComparison.Ordinal))
                    return false;
            return true;
        }
    }

    private const int InitialNodeCapacity = 16;
    private readonly List<Node> nodes = new(InitialNodeCapacity);
    private int nodeCount;
    private bool[,] edges = new bool[InitialNodeCapacity, InitialNodeCapacity];
    private int[] indegree = new int[InitialNodeCapacity];
    private int[] executionOrder = new int[InitialNodeCapacity];
    private readonly List<int>[] readers = new List<int>[SystemRenderResourceCatalog.Count];
    private readonly List<int>[] writers = new List<int>[SystemRenderResourceCatalog.Count];
    private bool[] executed = new bool[InitialNodeCapacity];
    private int topologyVersion;
    private NodeTopology[]? cachedTopology;
    private SystemRenderResource cachedExternalResources;
    private bool isExecuting;

    public SystemRenderPassGraph()
    {
        for (var i = 0; i < readers.Length; i++)
        {
            readers[i] = new List<int>(InitialNodeCapacity);
            writers[i] = new List<int>(InitialNodeCapacity);
        }
    }

    public int Count => nodeCount;

    public void Reset()
    {
        EnsureNotExecuting("reset");
        for (var i = 0; i < nodeCount; i++)
            nodes[i].Reset();
        nodeCount = 0;
        topologyVersion++;
    }

    public void AddPass(SystemRenderPass pass, Action execute) =>
        AddPassCore(pass, execute, SystemRenderResource.None, null, null);

    public void AddPass(SystemRenderPass pass, Action execute, SystemRenderResource requiredReads) =>
        AddPassCore(pass, execute, requiredReads, null, null);

    public void AddPass(SystemRenderPass pass, Action execute,
        SystemRenderResource requiredReads, string after) =>
        AddPassCore(pass, execute, requiredReads, after, null);

    public void AddPass(SystemRenderPass pass, Action execute,
        SystemRenderResource requiredReads, params string[] after)
    {
        ArgumentNullException.ThrowIfNull(after);
        var first = after.Length > 0 ? after[0] : null;
        var remaining = after.Length > 1 ? after[1..] : null;
        AddPassCore(pass, execute, requiredReads, first, remaining);
    }

    private void AddPassCore(SystemRenderPass pass, Action execute, SystemRenderResource requiredReads,
        string? after, string[]? additionalAfter)
    {
        var descriptor = SystemRenderPasses.Get(pass);
        Add(descriptor.Name, pass, requiredReads, execute, after, additionalAfter,
            checked(descriptor.ExecutionOrder * 2), SystemRenderResource.None,
            SystemRenderResource.None, SystemRenderResource.None, SystemRenderResource.None);
    }

    public void AddAction(string name, Action execute, int priority) =>
        Add(name, null, SystemRenderResource.None, execute, null, null, priority);

    public void AddAction(string name, Action execute, int priority, string after) =>
        Add(name, null, SystemRenderResource.None, execute, after, null, priority);

    public void AddAction(string name, Action execute, int priority, params string[] after)
    {
        ArgumentNullException.ThrowIfNull(after);
        var first = after.Length > 0 ? after[0] : null;
        var remaining = after.Length > 1 ? after[1..] : null;
        Add(name, null, SystemRenderResource.None, execute, first, remaining, priority);
    }

    public void AddResourceAction(string name, Action execute, SystemRenderResource reads,
        SystemRenderResource writes, SystemRenderResource optionalReads,
        SystemRenderResource optionalWrites, int priority) =>
        AddResourceActionCore(name, execute, reads, writes, optionalReads, optionalWrites, priority, null);

    public void AddResourceAction(string name, Action execute, SystemRenderResource reads,
        SystemRenderResource writes, SystemRenderResource optionalReads,
        SystemRenderResource optionalWrites, int priority, string after) =>
        AddResourceActionCore(name, execute, reads, writes, optionalReads, optionalWrites, priority, after);

    private void AddResourceActionCore(string name, Action execute, SystemRenderResource reads,
        SystemRenderResource writes, SystemRenderResource optionalReads,
        SystemRenderResource optionalWrites, int priority, string? after)
    {
        if ((optionalReads & ~reads) != SystemRenderResource.None)
            throw new ArgumentException("Optional graph reads must also be declared as reads.", nameof(optionalReads));
        if ((optionalWrites & ~writes) != SystemRenderResource.None)
            throw new ArgumentException("Optional graph writes must also be declared as writes.", nameof(optionalWrites));
        Add(name, null, SystemRenderResource.None, execute, after, null, priority,
            reads, writes, optionalReads, optionalWrites);
    }

    private void Add(string name, SystemRenderPass? pass, SystemRenderResource requiredReads,
        Action execute, string? after, string[]? additionalAfter, int priority,
        SystemRenderResource reads = SystemRenderResource.None,
        SystemRenderResource writes = SystemRenderResource.None,
        SystemRenderResource optionalReads = SystemRenderResource.None,
        SystemRenderResource optionalWrites = SystemRenderResource.None)
    {
        EnsureNotExecuting("modify");
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(execute);
        for (var i = 0; i < nodeCount; i++)
            if (string.Equals(nodes[i].Name, name, StringComparison.Ordinal))
                throw new InvalidOperationException($"Render graph node '{name}' was added more than once.");

        if (nodeCount == nodes.Count)
            nodes.Add(new Node());
        nodes[nodeCount++].Configure(name, pass, requiredReads, reads, writes, optionalReads,
            optionalWrites, execute, after, additionalAfter, priority);
        topologyVersion++;
    }

    public void Execute(SystemRenderResource externalResources = SystemRenderResource.None)
    {
        BeginExecution();
        try
        {
            EnsureCapacity(nodeCount);
            if (!HasCachedSchedule(externalResources))
            {
                // A failed compilation may have written a partial order buffer. Do not
                // let an older matching topology reuse that buffer on a later frame.
                cachedTopology = null;
                var count = CompileOrder(externalResources, executionOrder);
                CacheSchedule(externalResources);
                ExecuteNodes(executionOrder, count);
                return;
            }
            ExecuteCached();
        }
        finally
        {
            isExecuting = false;
        }
    }

    private void ExecuteCached()
    {
        // HasCachedSchedule already checked that every node still matches this order.
        // Rebuilt frame graphs advance topologyVersion even when their structure is
        // unchanged, so the compiled schedule's original version is no longer useful.
        for (var i = 0; i < nodeCount; i++)
            nodes[executionOrder[i]].Execute!();
    }

    private bool HasCachedSchedule(SystemRenderResource externalResources)
    {
        if (cachedExternalResources != externalResources || cachedTopology is not { } topology ||
            topology.Length != nodeCount)
            return false;
        for (var i = 0; i < topology.Length; i++)
            if (!topology[i].Matches(nodes[i]))
                return false;
        return true;
    }

    private void CacheSchedule(SystemRenderResource externalResources)
    {
        var topology = new NodeTopology[nodeCount];
        for (var i = 0; i < topology.Length; i++)
            topology[i] = NodeTopology.Capture(nodes[i]);
        cachedTopology = topology;
        cachedExternalResources = externalResources;
    }

    public SystemRenderPassSchedule CompileSchedule(
        SystemRenderResource externalResources = SystemRenderResource.None)
    {
        EnsureNotExecuting("compile a schedule for");
        var order = new int[nodeCount];
        var count = CompileOrder(externalResources, order);
        return new SystemRenderPassSchedule(this, order, count, topologyVersion);
    }

    /// <summary>
    /// Derives conservative logical resource lifetimes from the same schedule
    /// used for execution. This is analysis only; renderer-owned targets are
    /// still allocated by their current owners.
    /// </summary>
    public SystemRenderResourceLifetimePlan AnalyzeResourceLifetimes(
        SystemRenderResource externalResources = SystemRenderResource.None)
    {
        EnsureNotExecuting("analyze resource lifetimes for");
        var order = new int[nodeCount];
        var count = CompileOrder(externalResources, order);
        var firstUse = new int[SystemRenderResourceCatalog.Count];
        var lastUse = new int[SystemRenderResourceCatalog.Count];
        var firstNode = new string?[SystemRenderResourceCatalog.Count];
        var lastNode = new string?[SystemRenderResourceCatalog.Count];
        var conditional = new bool[SystemRenderResourceCatalog.Count];
        Array.Fill(firstUse, -1);
        Array.Fill(lastUse, -1);

        var external = SystemRenderResourceSet.FromMask(externalResources);
        for (var position = 0; position < count; position++)
        {
            var node = nodes[order[position]];
            var reads = node.RequiredReads.Union(node.Reads);
            var writes = node.Writes;
            var conditionalAccess = node.OptionalReads.Union(node.OptionalWrites);
            if (node.Pass is { } pass)
            {
                var descriptor = SystemRenderPasses.Get(pass);
                reads = reads.Union(descriptor.ReadResources);
                writes = descriptor.WriteResources;
                conditionalAccess = conditionalAccess.Union(descriptor.OptionalReadResources)
                    .Union(descriptor.Conditional ? reads.Union(writes) : SystemRenderResourceSet.Empty);
            }

            var access = reads.Union(writes);
            foreach (var resource in SystemRenderResourceCatalog.Resources)
            {
                if (!access.Contains(resource) || resource == SystemRenderResourceId.FrameState)
                    continue;
                var index = (int)resource;
                if (firstUse[index] < 0)
                {
                    firstUse[index] = position;
                    firstNode[index] = node.Name;
                }
                lastUse[index] = position;
                lastNode[index] = node.Name;
                if (conditionalAccess.Contains(resource))
                    conditional[index] = true;
            }
        }

        var lifetimes = new SystemRenderResourceLifetime[SystemRenderResourceCatalog.Count];
        var lifetimeCount = 0;
        foreach (var resource in SystemRenderResourceCatalog.Resources)
        {
            var index = (int)resource;
            if (firstUse[index] < 0)
                continue;
            var metadata = SystemRenderResourceMetadata.Get(resource);
            lifetimes[lifetimeCount++] = new SystemRenderResourceLifetime(resource,
                firstUse[index], lastUse[index], firstNode[index]!, lastNode[index]!,
                external.Contains(resource), conditional[index], metadata);
        }
        Array.Resize(ref lifetimes, lifetimeCount);
        return new SystemRenderResourceLifetimePlan(lifetimes);
    }

    private int CompileOrder(SystemRenderResource externalResources, int[] order)
    {
        var count = nodeCount;
        if (order.Length < count)
            throw new ArgumentException("The render graph order buffer is too small.", nameof(order));
        EnsureCapacity(count);
        Array.Clear(edges);
        Array.Clear(indegree);
        Array.Clear(executed);
        for (var i = 0; i < SystemRenderResourceCatalog.Count; i++)
        {
            readers[i].Clear();
            writers[i].Clear();
        }

        for (var i = 0; i < count; i++)
        {
            if (nodes[i].After is { } dependency)
                AddDependency(count, i, dependency);
            if (nodes[i].AdditionalAfter is { } dependencies)
                foreach (var additionalDependency in dependencies)
                    AddDependency(count, i, additionalDependency);
        }

        for (var i = 0; i < count; i++)
        {
            var node = nodes[i];
            var reads = node.RequiredReads.Union(node.Reads);
            var writes = node.Writes;
            if (node.Pass is { } pass)
            {
                var descriptor = SystemRenderPasses.Get(pass);
                reads = reads.Union(descriptor.ReadResources);
                writes = descriptor.WriteResources;
            }

            for (var index = 0; index < SystemRenderResourceCatalog.Count; index++)
            {
                var resource = SystemRenderResourceCatalog.Resources[index];
                if (reads.Contains(resource))
                    readers[index].Add(i);
                if (writes.Contains(resource))
                    writers[index].Add(i);
            }
        }

        var typedExternalResources = SystemRenderResourceSet.FromMask(externalResources);
        for (var index = 0; index < SystemRenderResourceCatalog.Count; index++)
        {
            var resource = SystemRenderResourceCatalog.Resources[index];
            var resourceReaders = readers[index];
            var resourceWriters = writers[index];

            for (var writerIndex = 1; writerIndex < resourceWriters.Count; writerIndex++)
                AddEdge(resourceWriters[writerIndex - 1], resourceWriters[writerIndex]);

            foreach (var reader in resourceReaders)
            {
                var previousWriter = -1;
                var nextWriter = -1;
                foreach (var writer in resourceWriters)
                {
                    if (writer < reader)
                        previousWriter = writer;
                    else if (writer > reader)
                    {
                        nextWriter = writer;
                        break;
                    }
                }

                if (previousWriter >= 0)
                {
                    AddEdge(previousWriter, reader);
                    if (nextWriter >= 0)
                        AddEdge(reader, nextWriter);
                    continue;
                }

                if (typedExternalResources.Contains(resource))
                {
                    if (nextWriter >= 0)
                        AddEdge(reader, nextWriter);
                    continue;
                }
                if (nextWriter >= 0)
                {
                    AddEdge(nextWriter, reader);
                    continue;
                }

                var node = nodes[reader];
                var optionalReads = node.OptionalReads;
                if (node.Pass is { } pass)
                    optionalReads = optionalReads.Union(SystemRenderPasses.Get(pass).OptionalReadResources);
                if (!node.RequiredReads.Contains(resource) && optionalReads.Contains(resource))
                    continue;
                throw new InvalidOperationException(
                    $"Render graph node '{node.Name}' reads resource '{resource}' without a producer.");
            }
        }

        for (var step = 0; step < count; step++)
        {
            var next = -1;
            for (var i = 0; i < count; i++)
            {
                if (executed[i] || indegree[i] != 0)
                    continue;
                if (next < 0 || nodes[i].Priority < nodes[next].Priority ||
                    (nodes[i].Priority == nodes[next].Priority && i < next))
                    next = i;
            }
            if (next < 0)
                throw new InvalidOperationException("Render graph contains a dependency cycle.");
            order[step] = next;
            executed[next] = true;
            for (var i = 0; i < count; i++)
                if (edges[next, i]) indegree[i]--;
        }
        return count;
    }

    private void AddDependency(int count, int dependent, string dependencyName)
    {
        var found = -1;
        for (var j = 0; j < count; j++)
            if (string.Equals(nodes[j].Name, dependencyName, StringComparison.Ordinal))
            {
                found = j;
                break;
            }
        if (found < 0)
            throw new InvalidOperationException(
                $"Render graph node '{nodes[dependent].Name}' depends on missing node '{dependencyName}'.");
        AddEdge(found, dependent);
    }

    private void AddEdge(int from, int to)
    {
        if (from == to || edges[from, to])
            return;
        edges[from, to] = true;
        indegree[to]++;
    }

    internal void ExecuteCompiled(int[] order, int count, int compiledVersion)
    {
        BeginExecution();
        try
        {
            if (compiledVersion != topologyVersion || count != nodeCount || order.Length < count)
                throw new InvalidOperationException("The render graph changed after its execution schedule was compiled.");
            ExecuteNodes(order, count);
        }
        finally
        {
            isExecuting = false;
        }
    }

    private void ExecuteNodes(int[] order, int count)
    {
        for (var i = 0; i < count; i++)
            nodes[order[i]].Execute!();
    }

    private void BeginExecution()
    {
        EnsureNotExecuting("execute");
        isExecuting = true;
    }

    private void EnsureNotExecuting(string operation)
    {
        if (isExecuting)
            throw new InvalidOperationException($"Cannot {operation} a render graph while it is executing.");
    }

    private void EnsureCapacity(int required)
    {
        if (required <= indegree.Length)
            return;

        var capacity = Math.Max(required, checked(indegree.Length * 2));
        edges = new bool[capacity, capacity];
        Array.Resize(ref indegree, capacity);
        Array.Resize(ref executionOrder, capacity);
        Array.Resize(ref executed, capacity);
        foreach (var resourceReaders in readers)
            resourceReaders.Capacity = Math.Max(resourceReaders.Capacity, capacity);
        foreach (var resourceWriters in writers)
            resourceWriters.Capacity = Math.Max(resourceWriters.Capacity, capacity);
    }

    public static string Name(SystemRenderPass pass) => SystemRenderPasses.Get(pass).Name;
}

/// <summary>An immutable execution order compiled from a SystemRenderPassGraph.</summary>
public sealed class SystemRenderPassSchedule
{
    private readonly SystemRenderPassGraph owner;
    private readonly int[] order;
    private readonly int topologyVersion;

    internal SystemRenderPassSchedule(SystemRenderPassGraph owner, int[] order, int count, int topologyVersion)
    {
        this.owner = owner;
        this.order = order;
        Count = count;
        this.topologyVersion = topologyVersion;
    }

    public int Count { get; }

    internal int GetNodeIndex(int scheduleIndex) => order[scheduleIndex];

    public void Execute() => owner.ExecuteCompiled(order, Count, topologyVersion);
}

public enum SystemRenderSubpass
{
    SmaaEdgeDetection,
    SmaaBlendWeights,
    SmaaNeighborhoodBlend,
    MsaaColorResolve,
    BloomExtract,
    BloomHorizontalBlur,
    BloomVerticalBlur,
    BloomMediumHorizontalBlur,
    BloomMediumVerticalBlur,
    BloomWideHorizontalBlur,
    BloomWideVerticalBlur,
    ToneMap,
    ScreenSpaceAmbientOcclusion,
    AntialiasSceneTarget
}

public enum SystemRenderSubpassEvent
{
    Begin,
    End,
    Abort
}

public readonly record struct SystemRenderSubpassDescriptor(
    SystemRenderSubpass Pass,
    string Name,
    SystemRenderTargetRole Target,
    SystemRenderResource Reads,
    SystemRenderResource Writes,
    SystemRenderAttachmentContract? Color,
    SystemRenderAttachmentContract? Depth,
    SystemRenderAttachmentContract? Stencil,
    bool Conditional = true,
    SystemRenderAttachmentContract? SourceColor = null,
    SystemRenderAttachmentContract? SourceDepth = null,
    SystemRenderResource OptionalReads = SystemRenderResource.None)
{
    public SystemRenderResourceSet ReadResources => SystemRenderResourceSet.FromMask(Reads);
    public SystemRenderResourceSet WriteResources => SystemRenderResourceSet.FromMask(Writes);
    public SystemRenderResourceSet OptionalReadResources => SystemRenderResourceSet.FromMask(OptionalReads);
}

/// <summary>Checks resource dependencies between post-process passes in one frame.</summary>
public sealed class SystemRenderSubpassExecution
{
    private SystemRenderResourceSet available;
    private SystemRenderSubpass? activePass;

    public void Reset(SystemRenderResource externalResources) =>
        (available, activePass) = (SystemRenderResourceSet.FromMask(externalResources), null);

    public void Begin(SystemRenderSubpass pass)
    {
        if (activePass != null)
            throw new InvalidOperationException(
                $"Render subpass '{SystemRenderPasses.GetSubpass(activePass.Value).Name}' is still active.");

        var descriptor = SystemRenderPasses.GetSubpass(pass);
        var required = descriptor.ReadResources.Except(descriptor.OptionalReadResources);
        var missing = required.Except(available);
        if (!missing.IsEmpty)
            throw new InvalidOperationException(
                $"Render subpass '{descriptor.Name}' reads unavailable frame resources {missing.ToMask()}.");

        activePass = pass;
    }

    public void End(SystemRenderSubpass pass)
    {
        if (activePass != pass)
            throw new InvalidOperationException(
                $"Render subpass '{SystemRenderPasses.GetSubpass(pass).Name}' ended without a matching begin.");
        available = available.Union(SystemRenderPasses.GetSubpass(pass).WriteResources);
        activePass = null;
    }

    public void Abort(SystemRenderSubpass pass)
    {
        if (activePass != pass)
            throw new InvalidOperationException(
                $"Render subpass '{SystemRenderPasses.GetSubpass(pass).Name}' aborted without a matching begin.");
        activePass = null;
    }

    public void CompleteFrame()
    {
        if (activePass != null)
            throw new InvalidOperationException(
                $"Render frame ended while subpass '{SystemRenderPasses.GetSubpass(activePass.Value).Name}' was active.");
    }
}

public static class SystemRenderPasses
{
    private static readonly SystemRenderPassDescriptor[] Descriptors =
    [
        new(SystemRenderPass.FrameClear, "Clear", SystemRenderResource.None,
            SystemRenderResource.SceneColor | SystemRenderResource.SceneDepth |
            SystemRenderResource.SceneStencil,
            SystemRenderTargetRole.Scene,
            new(SystemRenderResource.SceneColor, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store),
            new(SystemRenderResource.SceneDepth, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store, Optional: true),
            new(SystemRenderResource.SceneStencil, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store, Optional: true),
            ExecutionOrder: 0),
        new(SystemRenderPass.ShadowMap, "Shadow map", SystemRenderResource.None,
            SystemRenderResource.ShadowDepth, SystemRenderTargetRole.ShadowMap,
            null,
            new(SystemRenderResource.ShadowDepth, SystemRenderAttachmentFormat.DepthTexture,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store), null,
            Conditional: true, ExecutionOrder: 3),
        new(SystemRenderPass.DepthPrepass, "Depth",
            SystemRenderResource.SceneDepth,
            SystemRenderResource.SceneDepth, SystemRenderTargetRole.Scene,
            null,
            new(SystemRenderResource.SceneDepth, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.Store, Optional: true), null,
            Conditional: true, OptionalReads: SystemRenderResource.SceneDepth, ExecutionOrder: 2),
        new(SystemRenderPass.Opaque, "Opaque",
            SystemRenderResource.SceneColor | SystemRenderResource.SceneDepth | SystemRenderResource.ShadowDepth,
            SystemRenderResource.SceneColor | SystemRenderResource.SceneDepth,
            SystemRenderTargetRole.Scene,
            new(SystemRenderResource.SceneColor, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.Store),
            new(SystemRenderResource.SceneDepth, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.Store, Optional: true), null,
            OptionalReads: SystemRenderResource.SceneDepth | SystemRenderResource.ShadowDepth,
            ExecutionOrder: 4),
        new(SystemRenderPass.StarsAndNebula, "Stars / nebula",
            SystemRenderResource.SceneColor | SystemRenderResource.SceneDepth,
            SystemRenderResource.SceneColor, SystemRenderTargetRole.Scene,
            new(SystemRenderResource.SceneColor, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.Store),
            new(SystemRenderResource.SceneDepth, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None, Optional: true), null,
            Conditional: true, OptionalReads: SystemRenderResource.SceneDepth, ExecutionOrder: 5),
        new(SystemRenderPass.Transparent, "Transparent",
            SystemRenderResource.SceneColor | SystemRenderResource.SceneDepth,
            SystemRenderResource.SceneColor, SystemRenderTargetRole.Scene,
            new(SystemRenderResource.SceneColor, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.Store),
            new(SystemRenderResource.SceneDepth, SystemRenderAttachmentFormat.ActiveTarget,
            SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None, Optional: true), null,
            OptionalReads: SystemRenderResource.SceneDepth, ExecutionOrder: 6),
        new(SystemRenderPass.AntialiasResolve, "AA resolve",
            SystemRenderResource.SceneColor | SystemRenderResource.PresentationColor,
            SystemRenderResource.PresentationColor, SystemRenderTargetRole.Presentation,
            new(SystemRenderResource.PresentationColor, SystemRenderAttachmentFormat.CallerDefined,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.Store), null, null,
            Conditional: true, ExecutionOrder: 7),
        new(SystemRenderPass.SsaoDepthPrepass, "SSAO depth prepass",
            SystemRenderResource.None, SystemRenderResource.SampleableSceneDepth,
            SystemRenderTargetRole.PostProcess, null,
            new(SystemRenderResource.SampleableSceneDepth, SystemRenderAttachmentFormat.DepthTexture,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store), null,
            Conditional: true, ExecutionOrder: 1),
        new(SystemRenderPass.ParticleDepthPrepass, "Particle depth prepass",
            SystemRenderResource.None, SystemRenderResource.SampleableSceneDepth,
            SystemRenderTargetRole.PostProcess, null,
            new(SystemRenderResource.SampleableSceneDepth, SystemRenderAttachmentFormat.DepthTexture,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store), null,
            Conditional: true, ExecutionOrder: 1)
    ];

    private static readonly SystemRenderSubpassDescriptor[] Subpasses =
    [
        new(SystemRenderSubpass.SmaaEdgeDetection, "SMAA edge detection",
            SystemRenderTargetRole.SmaaEdges, SystemRenderResource.PostProcessColor,
            SystemRenderResource.SmaaEdges | SystemRenderResource.SmaaDepth |
            SystemRenderResource.SmaaStencil,
            new(SystemRenderResource.SmaaEdges, SystemRenderAttachmentFormat.Bgra8,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store),
            new(SystemRenderResource.SmaaDepth, SystemRenderAttachmentFormat.Depth24Stencil8,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store),
            new(SystemRenderResource.SmaaStencil, SystemRenderAttachmentFormat.Depth24Stencil8,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store),
            SourceColor: new(SystemRenderResource.PostProcessColor, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.SmaaBlendWeights, "SMAA blend weights",
            SystemRenderTargetRole.SmaaBlendWeights,
            SystemRenderResource.SmaaEdges | SystemRenderResource.SmaaDepth |
            SystemRenderResource.SmaaStencil |
            SystemRenderResource.SmaaLookupTextures, SystemRenderResource.SmaaWeights,
            new(SystemRenderResource.SmaaWeights, SystemRenderAttachmentFormat.Bgra8,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store),
            new(SystemRenderResource.SmaaDepth, SystemRenderAttachmentFormat.Depth24Stencil8,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None),
            new(SystemRenderResource.SmaaStencil, SystemRenderAttachmentFormat.Depth24Stencil8,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.SmaaNeighborhoodBlend, "SMAA neighborhood blend",
            SystemRenderTargetRole.Presentation,
            SystemRenderResource.PostProcessColor | SystemRenderResource.SmaaWeights |
            SystemRenderResource.PresentationColor,
            SystemRenderResource.PresentationColor,
            new(SystemRenderResource.PresentationColor, SystemRenderAttachmentFormat.CallerDefined,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.Store), null, null,
            SourceColor: new(SystemRenderResource.PostProcessColor, SystemRenderAttachmentFormat.ActiveTarget,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.MsaaColorResolve, "MSAA color resolve",
            SystemRenderTargetRole.Presentation,
            SystemRenderResource.SceneColor | SystemRenderResource.PresentationColor,
            SystemRenderResource.ResolvedSceneColor | SystemRenderResource.PresentationColor,
            new(SystemRenderResource.ResolvedSceneColor, SystemRenderAttachmentFormat.CallerDefined,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.ResolveColor), null, null,
            SourceColor: new(SystemRenderResource.SceneColor, SystemRenderAttachmentFormat.MultisampleColor,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None,
                Samples: SystemRenderSampleCount.ModeSelected)),
        new(SystemRenderSubpass.BloomExtract, "Bloom extraction",
            SystemRenderTargetRole.PostProcess, SystemRenderResource.PostProcessColor,
            SystemRenderResource.BloomExtractColor,
            new(SystemRenderResource.BloomExtractColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store), null, null,
            SourceColor: new(SystemRenderResource.PostProcessColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.BloomHorizontalBlur, "Bloom horizontal blur",
            SystemRenderTargetRole.PostProcess, SystemRenderResource.BloomExtractColor,
            SystemRenderResource.BloomHorizontalColor,
            new(SystemRenderResource.BloomHorizontalColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store), null, null,
            SourceColor: new(SystemRenderResource.BloomExtractColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.BloomVerticalBlur, "Bloom vertical blur",
            SystemRenderTargetRole.PostProcess, SystemRenderResource.BloomHorizontalColor,
            SystemRenderResource.BloomBlurredColor,
            new(SystemRenderResource.BloomBlurredColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store), null, null,
            SourceColor: new(SystemRenderResource.BloomHorizontalColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.BloomMediumHorizontalBlur, "Bloom medium horizontal blur",
            SystemRenderTargetRole.PostProcess, SystemRenderResource.BloomExtractColor,
            SystemRenderResource.BloomMediumHorizontalColor,
            new(SystemRenderResource.BloomMediumHorizontalColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store), null, null,
            SourceColor: new(SystemRenderResource.BloomExtractColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.BloomMediumVerticalBlur, "Bloom medium vertical blur",
            SystemRenderTargetRole.PostProcess, SystemRenderResource.BloomMediumHorizontalColor,
            SystemRenderResource.BloomMediumBlurredColor,
            new(SystemRenderResource.BloomMediumBlurredColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store), null, null,
            SourceColor: new(SystemRenderResource.BloomMediumHorizontalColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.BloomWideHorizontalBlur, "Bloom wide horizontal blur",
            SystemRenderTargetRole.PostProcess, SystemRenderResource.BloomExtractColor,
            SystemRenderResource.BloomWideHorizontalColor,
            new(SystemRenderResource.BloomWideHorizontalColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store), null, null,
            SourceColor: new(SystemRenderResource.BloomExtractColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.BloomWideVerticalBlur, "Bloom wide vertical blur",
            SystemRenderTargetRole.PostProcess, SystemRenderResource.BloomWideHorizontalColor,
            SystemRenderResource.BloomWideBlurredColor,
            new(SystemRenderResource.BloomWideBlurredColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store), null, null,
            SourceColor: new(SystemRenderResource.BloomWideHorizontalColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.ToneMap, "Tone map",
            SystemRenderTargetRole.Presentation,
            SystemRenderResource.PostProcessColor | SystemRenderResource.BloomBlurredColor |
            SystemRenderResource.BloomMediumBlurredColor | SystemRenderResource.BloomWideBlurredColor,
            SystemRenderResource.PostProcessColor | SystemRenderResource.PresentationColor,
            new(SystemRenderResource.PostProcessColor, SystemRenderAttachmentFormat.CallerDefined,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store), null, null,
            Conditional: true,
            SourceColor: new(SystemRenderResource.PostProcessColor, SystemRenderAttachmentFormat.HdrBlendable,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None),
            OptionalReads: SystemRenderResource.BloomBlurredColor |
                SystemRenderResource.BloomMediumBlurredColor | SystemRenderResource.BloomWideBlurredColor),
        new(SystemRenderSubpass.ScreenSpaceAmbientOcclusion, "SSAO",
            SystemRenderTargetRole.PostProcess,
            SystemRenderResource.PostProcessColor | SystemRenderResource.SampleableSceneDepth,
            SystemRenderResource.PostProcessColor | SystemRenderResource.PresentationColor,
            new(SystemRenderResource.PostProcessColor, SystemRenderAttachmentFormat.CallerDefined,
                SystemRenderLoadOperation.DontCare, SystemRenderStoreOperation.Store), null, null,
            SourceColor: new(SystemRenderResource.PostProcessColor, SystemRenderAttachmentFormat.CallerDefined,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None),
            SourceDepth: new(SystemRenderResource.SampleableSceneDepth, SystemRenderAttachmentFormat.DepthTexture,
                SystemRenderLoadOperation.Load, SystemRenderStoreOperation.None)),
        new(SystemRenderSubpass.AntialiasSceneTarget, "Antialias scene target",
            SystemRenderTargetRole.Scene, SystemRenderResource.None,
            SystemRenderResource.AntialiasSceneColor | SystemRenderResource.AntialiasSceneDepth,
            new(SystemRenderResource.AntialiasSceneColor, SystemRenderAttachmentFormat.SceneCompatibleColor,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store),
            new(SystemRenderResource.AntialiasSceneDepth, SystemRenderAttachmentFormat.Depth24,
                SystemRenderLoadOperation.Clear, SystemRenderStoreOperation.Store), null)
    ];

    static SystemRenderPasses()
    {
        for (var i = 0; i < Descriptors.Length; i++)
        {
            if (Descriptors[i].Pass != (SystemRenderPass)i)
                throw new InvalidOperationException("System render pass descriptors must match their enum index.");
            if (Descriptors[i].ExecutionOrder < 0)
                throw new InvalidOperationException(
                    $"System render pass '{Descriptors[i].Name}' has no execution order.");
        }
        foreach (var descriptor in Descriptors)
            ValidateAttachments(descriptor.Name, descriptor.Reads, descriptor.Writes,
                descriptor.Color, descriptor.Depth, descriptor.Stencil);
        foreach (var descriptor in Subpasses)
            ValidateAttachments(descriptor.Name, descriptor.Reads, descriptor.Writes,
                descriptor.Color, descriptor.Depth, descriptor.Stencil,
                descriptor.SourceColor, descriptor.SourceDepth);

        ValidateSequence("SystemRenderer", Descriptors,
            SystemRenderResource.PresentationColor);
        ValidateSequence("SMAA", [Subpasses[0], Subpasses[1], Subpasses[2]],
            SystemRenderResource.PostProcessColor | SystemRenderResource.PresentationColor |
            SystemRenderResource.SmaaLookupTextures);
        ValidateSequence("MSAA", [Subpasses[3]],
            SystemRenderResource.SceneColor | SystemRenderResource.PresentationColor);
        ValidateSequence("SSAO", [Subpasses[(int)SystemRenderSubpass.ScreenSpaceAmbientOcclusion]],
            SystemRenderResource.PostProcessColor | SystemRenderResource.SampleableSceneDepth);
        ValidateSequence("HDR post-processing", [
            Subpasses[(int)SystemRenderSubpass.BloomExtract],
            Subpasses[(int)SystemRenderSubpass.BloomHorizontalBlur],
            Subpasses[(int)SystemRenderSubpass.BloomVerticalBlur],
            Subpasses[(int)SystemRenderSubpass.BloomMediumHorizontalBlur],
            Subpasses[(int)SystemRenderSubpass.BloomMediumVerticalBlur],
            Subpasses[(int)SystemRenderSubpass.BloomWideHorizontalBlur],
            Subpasses[(int)SystemRenderSubpass.BloomWideVerticalBlur],
            Subpasses[(int)SystemRenderSubpass.ToneMap]
        ], SystemRenderResource.PostProcessColor);
    }

    private static void ValidateSequence(
        string sequenceName,
        SystemRenderPassDescriptor[] passes,
        SystemRenderResource externalResources)
    {
        var available = SystemRenderResourceSet.FromMask(externalResources);
        foreach (var descriptor in passes)
        {
            var requiredReads = descriptor.ReadResources.Except(descriptor.OptionalReadResources);
            var missing = requiredReads.Except(available);
            if (!missing.IsEmpty)
                throw new InvalidOperationException(
                    $"Render sequence '{sequenceName}' reads uninitialized resources " +
                    $"{missing.ToMask()} in pass '{descriptor.Name}'.");
            available = available.Union(descriptor.WriteResources);
        }
    }

    private static void ValidateSequence(
        string sequenceName,
        SystemRenderSubpassDescriptor[] passes,
        SystemRenderResource externalResources)
    {
        var available = SystemRenderResourceSet.FromMask(externalResources);
        foreach (var descriptor in passes)
        {
            var requiredReads = descriptor.ReadResources.Except(descriptor.OptionalReadResources);
            var missing = requiredReads.Except(available);
            if (!missing.IsEmpty)
                throw new InvalidOperationException(
                    $"Render sequence '{sequenceName}' reads uninitialized resources " +
                    $"{missing.ToMask()} in subpass '{descriptor.Name}'.");
            available = available.Union(descriptor.WriteResources);
        }
    }

    private static void ValidateAttachments(
        string name,
        SystemRenderResource reads,
        SystemRenderResource writes,
        SystemRenderAttachmentContract? color,
        SystemRenderAttachmentContract? depth,
        SystemRenderAttachmentContract? stencil,
        SystemRenderAttachmentContract? sourceColor = null,
        SystemRenderAttachmentContract? sourceDepth = null)
    {
        ValidateAttachment(name, "color", color, reads, writes, isSource: false);
        ValidateAttachment(name, "depth", depth, reads, writes, isSource: false);
        ValidateAttachment(name, "stencil", stencil, reads, writes, isSource: false);
        ValidateAttachment(name, "source color", sourceColor, reads, writes, isSource: true);
        ValidateAttachment(name, "source depth", sourceDepth, reads, writes, isSource: true);
    }

    private static void ValidateAttachment(
        string name,
        string attachmentName,
        SystemRenderAttachmentContract? attachment,
        SystemRenderResource reads,
        SystemRenderResource writes,
        bool isSource)
    {
        if (attachment is not { } contract)
            return;

        var resource = (int)contract.Resource;
        if (resource == 0 || (resource & (resource - 1)) != 0)
            throw new InvalidOperationException(
                $"Render pass '{name}' {attachmentName} must name exactly one resource.");

        if (contract.Load == SystemRenderLoadOperation.Load &&
            (reads & contract.Resource) != contract.Resource)
            throw new InvalidOperationException(
                $"Render pass '{name}' loads {attachmentName} without declaring its resource as read.");

        if (isSource)
            return;

        var stored = contract.Store is SystemRenderStoreOperation.Store or SystemRenderStoreOperation.ResolveColor;
        var declaredWrite = (writes & contract.Resource) == contract.Resource;
        if (stored != declaredWrite)
            throw new InvalidOperationException(
                $"Render pass '{name}' {attachmentName} store operation and declared write do not match.");
        if (contract.Store == SystemRenderStoreOperation.ResolveColor && attachmentName != "color")
            throw new InvalidOperationException(
                $"Render pass '{name}' resolves a non-color {attachmentName} attachment.");
    }

    public static int Count => Descriptors.Length;
    public static int SubpassCount => Subpasses.Length;

    public static SystemRenderPassDescriptor Get(SystemRenderPass pass)
    {
        var index = (int)pass;
        if ((uint)index >= (uint)Descriptors.Length)
            throw new ArgumentOutOfRangeException(nameof(pass));
        return Descriptors[index];
    }

    public static SystemRenderPassDescriptor Get(int index)
    {
        if ((uint)index >= (uint)Descriptors.Length)
            throw new ArgumentOutOfRangeException(nameof(index));
        return Descriptors[index];
    }

    public static SystemRenderSubpassDescriptor GetSubpass(SystemRenderSubpass pass)
    {
        var index = (int)pass;
        if ((uint)index >= (uint)Subpasses.Length)
            throw new ArgumentOutOfRangeException(nameof(pass));
        return Subpasses[index];
    }

    public static SystemRenderSubpassDescriptor GetSubpass(int index)
    {
        if ((uint)index >= (uint)Subpasses.Length)
            throw new ArgumentOutOfRangeException(nameof(index));
        return Subpasses[index];
    }
}
