using System;
using System.Collections.Generic;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Caches immutable SDL_GPU pipelines for the lifetime of one render device.</summary>
/// <remarks>All calls must run on the owning render thread. Dispose before the shader owners and work queue.</remarks>
internal sealed class SDL3GpuGraphicsPipelineCache : IDisposable
{
    private readonly IntPtr device;
    private readonly SDL3GpuWorkQueue workQueue;
    private readonly int ownerThread = Environment.CurrentManagedThreadId;
    private readonly Dictionary<PipelineKey, SDL3GpuGraphicsPipeline> pipelines = new();
    private bool disposed;

    public IntPtr Device => device;
    public int Count => pipelines.Count;

    public SDL3GpuGraphicsPipelineCache(IntPtr device, SDL3GpuWorkQueue workQueue)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        this.device = device;
        this.workQueue = workQueue ?? throw new ArgumentNullException(nameof(workQueue));
    }

    public SDL3GpuGraphicsPipeline GetOrCreate(IntPtr vertexShader, IntPtr fragmentShader,
        SDL3.SDL_GPUTextureFormat colorFormat, in SDL3GpuPipelineState state,
        SDL3GpuVertexInputLayout? vertexLayout = null, PrimitiveTypes primitiveType = PrimitiveTypes.TriangleList,
        SDL3.SDL_GPUTextureFormat depthFormat = SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID,
        SDL3.SDL_GPUSampleCount sampleCount = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        var key = new PipelineKey(vertexShader, fragmentShader, colorFormat, depthFormat, sampleCount,
            state, vertexLayout, primitiveType);
        if (pipelines.TryGetValue(key, out var existing))
            return existing;

        var created = SDL3GpuGraphicsPipeline.Create(device, vertexShader, fragmentShader,
            workQueue, colorFormat, in state, vertexLayout, primitiveType, depthFormat, sampleCount);
        pipelines.Add(key, created);
        return created;
    }

    public void Dispose()
    {
        CheckThread();
        if (disposed)
            return;
        disposed = true;
        List<Exception>? errors = null;
        foreach (var pipeline in pipelines.Values)
        {
            try { pipeline.Dispose(); }
            catch (Exception ex) { (errors ??= new()).Add(ex); }
        }
        pipelines.Clear();
        if (errors != null)
            throw new AggregateException("SDL_GPU pipeline cache retirement failed", errors);
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != ownerThread)
            throw new InvalidOperationException("SDL_GPU pipeline cache operations require its render thread.");
    }

    private sealed class PipelineKey : IEquatable<PipelineKey>
    {
        private readonly IntPtr vertexShader;
        private readonly IntPtr fragmentShader;
        private readonly SDL3.SDL_GPUTextureFormat colorFormat;
        private readonly SDL3.SDL_GPUTextureFormat depthFormat;
        private readonly SDL3.SDL_GPUSampleCount sampleCount;
        private readonly SDL3GpuPipelineState state;
        private readonly uint stride;
        private readonly PrimitiveTypes primitiveType;
        private readonly SDL3.SDL_GPUVertexAttribute[]? attributes;
        private readonly int hashCode;

        public PipelineKey(IntPtr vertexShader, IntPtr fragmentShader,
            SDL3.SDL_GPUTextureFormat colorFormat, SDL3.SDL_GPUTextureFormat depthFormat,
            SDL3.SDL_GPUSampleCount sampleCount, SDL3GpuPipelineState state,
            SDL3GpuVertexInputLayout? layout, PrimitiveTypes primitiveType)
        {
            this.vertexShader = vertexShader;
            this.fragmentShader = fragmentShader;
            this.colorFormat = colorFormat;
            this.depthFormat = depthFormat;
            this.sampleCount = sampleCount;
            this.state = state;
            this.primitiveType = primitiveType;
            stride = layout?.Stride ?? 0;
            attributes = layout?.Attributes is { } source ? (SDL3.SDL_GPUVertexAttribute[])source.Clone() : null;

            var hash = new HashCode();
            hash.Add(vertexShader);
            hash.Add(fragmentShader);
            hash.Add(colorFormat);
            hash.Add(depthFormat);
            hash.Add(sampleCount);
            hash.Add(state);
            hash.Add(primitiveType);
            hash.Add(stride);
            if (attributes != null)
            {
                hash.Add(attributes.Length);
                foreach (var attribute in attributes)
                {
                    hash.Add(attribute.location);
                    hash.Add(attribute.buffer_slot);
                    hash.Add(attribute.format);
                    hash.Add(attribute.offset);
                }
            }
            hashCode = hash.ToHashCode();
        }

        public bool Equals(PipelineKey? other)
        {
            if (ReferenceEquals(this, other))
                return true;
            if (other is null || hashCode != other.hashCode ||
                vertexShader != other.vertexShader || fragmentShader != other.fragmentShader ||
                colorFormat != other.colorFormat || depthFormat != other.depthFormat || sampleCount != other.sampleCount ||
                state != other.state || primitiveType != other.primitiveType ||
                stride != other.stride)
                return false;
            if (attributes == null || other.attributes == null)
                return attributes == null && other.attributes == null;
            if (attributes.Length != other.attributes.Length)
                return false;
            for (var i = 0; i < attributes.Length; i++)
            {
                var left = attributes[i];
                var right = other.attributes[i];
                if (left.location != right.location || left.buffer_slot != right.buffer_slot ||
                    left.format != right.format || left.offset != right.offset)
                    return false;
            }
            return true;
        }

        public override bool Equals(object? obj) => obj is PipelineKey other && Equals(other);
        public override int GetHashCode() => hashCode;
    }
}
