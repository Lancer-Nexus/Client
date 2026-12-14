using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Owns an SDL_GPU shader pair and implements the renderer's uniform-block shader contract.</summary>
internal sealed class SDL3GpuShader : IShader
{
    internal const uint VertexResourceSet = 0;
    internal const uint FragmentResourceSet = 2;
    private readonly SDL3GpuUniformBindingMap vertexUniformBindings;
    private readonly SDL3GpuUniformBindingMap fragmentUniformBindings;
    private readonly SDL3GpuUniformBlockSet uniformBlocks;
    private SDL3GpuOwnedResource? vertexShader;
    private SDL3GpuOwnedResource? fragmentShader;
    private bool disposed;
    private string debugName = "unnamed";

    public SDL3GpuCompiledStage VertexStage { get; }
    public SDL3GpuCompiledStage FragmentStage { get; }
    public SDL3GpuUniformBindingMap VertexUniformBindings => vertexUniformBindings;
    public SDL3GpuUniformBindingMap FragmentUniformBindings => fragmentUniformBindings;
    public IntPtr VertexHandle => vertexShader?.Handle ?? throw new ObjectDisposedException(nameof(SDL3GpuShader));
    public IntPtr FragmentHandle => fragmentShader?.Handle ?? throw new ObjectDisposedException(nameof(SDL3GpuShader));
    public uint VertexUniformSlotCount => vertexUniformBindings.SlotCount;
    public uint FragmentUniformSlotCount => fragmentUniformBindings.SlotCount;
    public int FragmentSamplerCount => checked((int)FragmentStage.Samplers);

    public void SetDebugName(string name) => debugName = name;
    public string DebugName => debugName;

    public bool HasFragmentSamplerBinding(uint originalBinding) =>
        FragmentStage.BindingRemaps.Any(x => x.DescriptorSet == 2 && IsSamplerKind(x.Kind) &&
                                             x.OriginalBinding == originalBinding);

    private static bool IsSamplerKind(SDL3GpuResourceKind kind) =>
        kind is SDL3GpuResourceKind.SampledImage or SDL3GpuResourceKind.SeparateSampler;

    public SDL3GpuShader(IntPtr device, SDL3GpuShaderProgram program, SDL3GpuWorkQueue workQueue)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        VertexStage = program.Vertex;
        FragmentStage = program.Fragment;
        vertexUniformBindings = SDL3GpuUniformBindingMap.Create(VertexStage,
            SDL3GpuUniformBindingMap.VertexUniformSet);
        fragmentUniformBindings = SDL3GpuUniformBindingMap.Create(FragmentStage,
            SDL3GpuUniformBindingMap.FragmentUniformSet);
        uniformBlocks = new SDL3GpuUniformBlockSet(vertexUniformBindings, fragmentUniformBindings);

        var vertex = CreateShader(device, VertexStage, SDL3.SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX);
        IntPtr fragment;
        try
        {
            fragment = CreateShader(device, FragmentStage, SDL3.SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT);
        }
        catch
        {
            SDL3.SDL_ReleaseGPUShader(device, vertex);
            throw;
        }

        vertexShader = new SDL3GpuOwnedResource(device, vertex, workQueue, SDL3.SDL_ReleaseGPUShader);
        fragmentShader = new SDL3GpuOwnedResource(device, fragment, workQueue, SDL3.SDL_ReleaseGPUShader);
    }

    public bool HasUniformBlock(int index)
    {
        ThrowIfDisposed();
        return uniformBlocks.HasUniformBlock(index);
    }

    public ref ulong UniformBlockTag(int index)
    {
        ThrowIfDisposed();
        return ref uniformBlocks.UniformBlockTag(index);
    }

    public void SetUniformBlock<T>(int index, ref T data, bool forceUpdate = false, int forceSize = -1)
        where T : unmanaged
    {
        ThrowIfDisposed();
        uniformBlocks.SetUniformBlock(index, ref data, forceUpdate, forceSize);
    }

    public void SetUniformBlock(int index, ReadOnlySpan<byte> data, int forceSize = -1)
    {
        ThrowIfDisposed();
        uniformBlocks.SetUniformBlock(index, data, forceSize);
    }

    public void PushUniforms(IntPtr commandBuffer)
    {
        ThrowIfDisposed();
        var push = new SDL3GpuUniformPush(commandBuffer, VertexUniformSlotCount, FragmentUniformSlotCount);
        uniformBlocks.Push(push);
    }

    public void BindFragmentSamplers(SDL3GpuRenderPass pass, ReadOnlySpan<SDL3GpuSamplerResource> resources) =>
        BindSamplers(pass, FragmentStage, descriptorSet: FragmentResourceSet, resources: resources);

    public void BindVertexSamplers(SDL3GpuRenderPass pass, ReadOnlySpan<SDL3GpuSamplerResource> resources) =>
        BindSamplers(pass, VertexStage, descriptorSet: VertexResourceSet, resources: resources);

    private static void BindSamplers(SDL3GpuRenderPass pass, SDL3GpuCompiledStage stage, uint descriptorSet,
        ReadOnlySpan<SDL3GpuSamplerResource> resources)
    {
        ArgumentNullException.ThrowIfNull(pass);
        var remaps = stage.BindingRemaps.Where(x => x.DescriptorSet == descriptorSet && IsSamplerKind(x.Kind))
            .OrderBy(x => x.SdlBinding).ToArray();
        if ((uint)remaps.Length != stage.Samplers)
            throw new NotSupportedException("SDL_GPU sampler count does not match typed sampled-image bindings; separate image/sampler descriptors are not supported.");
        if (resources.Length != remaps.Length)
            throw new ArgumentException($"Shader expects {remaps.Length} sampler resources, received {resources.Length}.", nameof(resources));

        var assigned = new HashSet<uint>();
        foreach (var resource in resources)
        {
            if (resource.Texture == IntPtr.Zero || resource.Sampler == IntPtr.Zero)
                throw new ArgumentException("SDL_GPU sampler resources require non-null texture and sampler handles.", nameof(resources));
            var index = Array.FindIndex(remaps, x => x.OriginalBinding == resource.OriginalBinding);
            if (index < 0)
                throw new ArgumentException($"Shader has no sampler at original binding {resource.OriginalBinding}.", nameof(resources));
            var remap = remaps[index];
            if (!assigned.Add(remap.SdlBinding))
                throw new ArgumentException($"Sampler binding {resource.OriginalBinding} was provided more than once.", nameof(resources));
            var binding = new SDL3.SDL_GPUTextureSamplerBinding
            {
                texture = resource.Texture,
                sampler = resource.Sampler
            };
            if (descriptorSet == 2)
                pass.BindFragmentSampler(remap.ResourceSlot, in binding);
            else
                pass.BindVertexSampler(remap.ResourceSlot, in binding);
        }

        if (assigned.Count != remaps.Length)
            throw new ArgumentException("One or more shader sampler bindings were not provided.", nameof(resources));
    }

    public void BindVertexStorageBuffers(SDL3GpuRenderPass pass, ReadOnlySpan<SDL3GpuStorageResource> resources) =>
        BindStorageResources(pass, VertexStage, 0, SDL3GpuResourceKind.StorageBuffer,
            VertexStage.StorageBuffers, resources);

    public void BindFragmentStorageBuffers(SDL3GpuRenderPass pass, ReadOnlySpan<SDL3GpuStorageResource> resources) =>
        BindStorageResources(pass, FragmentStage, 2, SDL3GpuResourceKind.StorageBuffer,
            FragmentStage.StorageBuffers, resources);

    public void BindVertexStorageTextures(SDL3GpuRenderPass pass, ReadOnlySpan<SDL3GpuStorageResource> resources) =>
        BindStorageResources(pass, VertexStage, 0, SDL3GpuResourceKind.SeparateImage,
            null, resources);

    public void BindFragmentStorageTextures(SDL3GpuRenderPass pass, ReadOnlySpan<SDL3GpuStorageResource> resources) =>
        BindStorageResources(pass, FragmentStage, 2, SDL3GpuResourceKind.SeparateImage,
            null, resources);

    private static void BindStorageResources(SDL3GpuRenderPass pass, SDL3GpuCompiledStage stage,
        uint descriptorSet, SDL3GpuResourceKind kind, uint? expectedCount,
        ReadOnlySpan<SDL3GpuStorageResource> resources)
    {
        ArgumentNullException.ThrowIfNull(pass);
        var remaps = stage.BindingRemaps.Where(x => x.DescriptorSet == descriptorSet && x.Kind == kind)
            .OrderBy(x => x.ResourceSlot).ToArray();
        if (expectedCount.HasValue && (uint)remaps.Length != expectedCount.Value)
            throw new InvalidOperationException($"Shader declares {expectedCount.Value} {kind} resources but its typed binding map contains {remaps.Length}.");
        if (resources.Length != remaps.Length)
            throw new ArgumentException($"Shader expects {remaps.Length} {kind} resources, received {resources.Length}.", nameof(resources));

        var assigned = new HashSet<uint>();
        foreach (var resource in resources)
        {
            if (resource.Handle == IntPtr.Zero)
                throw new ArgumentException($"SDL_GPU {kind} resources require a non-null handle.", nameof(resources));
            var index = Array.FindIndex(remaps, x => x.OriginalBinding == resource.OriginalBinding);
            if (index < 0)
                throw new ArgumentException($"Shader has no {kind} resource at original binding {resource.OriginalBinding}.", nameof(resources));
            var slot = remaps[index].ResourceSlot;
            if (!assigned.Add(slot))
                throw new ArgumentException($"{kind} binding {resource.OriginalBinding} was provided more than once.", nameof(resources));
            switch (kind, descriptorSet)
            {
                case (SDL3GpuResourceKind.StorageBuffer, 0): pass.BindVertexStorageBuffer(slot, resource.Handle); break;
                case (SDL3GpuResourceKind.StorageBuffer, 2): pass.BindFragmentStorageBuffer(slot, resource.Handle); break;
                case (SDL3GpuResourceKind.StorageImage, 0): pass.BindVertexStorageTexture(slot, resource.Handle); break;
                case (SDL3GpuResourceKind.StorageImage, 2): pass.BindFragmentStorageTexture(slot, resource.Handle); break;
                case (SDL3GpuResourceKind.SeparateImage, 0): pass.BindVertexStorageTexture(slot, resource.Handle); break;
                case (SDL3GpuResourceKind.SeparateImage, 2): pass.BindFragmentStorageTexture(slot, resource.Handle); break;
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported SDL_GPU resource set.");
            }
        }
        if (assigned.Count != remaps.Length)
            throw new ArgumentException($"One or more {kind} resources were not provided.", nameof(resources));
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        vertexShader?.Dispose();
        fragmentShader?.Dispose();
        vertexShader = null;
        fragmentShader = null;
    }

    private static unsafe IntPtr CreateShader(IntPtr device, SDL3GpuCompiledStage stage,
        SDL3.SDL_GPUShaderStage shaderStage)
    {
        var entrypoint = Encoding.UTF8.GetBytes(stage.Entrypoint + "\0");
        fixed (byte* codePtr = stage.Code)
        fixed (byte* entrypointPtr = entrypoint)
        {
            var info = new SDL3.SDL_GPUShaderCreateInfo
            {
                code_size = (UIntPtr)stage.Code.Length,
                code = codePtr,
                entrypoint = entrypointPtr,
                format = SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV,
                stage = shaderStage,
                num_samplers = stage.Samplers,
                num_storage_textures = stage.StorageTextures,
                num_storage_buffers = stage.StorageBuffers,
                num_uniform_buffers = stage.UniformBuffers
            };
            var shader = SDL3.SDL_CreateGPUShader(device, info);
            if (shader == IntPtr.Zero)
                throw new InvalidOperationException($"Creating the SDL_GPU {shaderStage} shader failed: {SDL3.SDL_GetError()}");
            return shader;
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);
}
