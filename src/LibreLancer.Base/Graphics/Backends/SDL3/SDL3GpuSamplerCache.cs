using System;
using System.Collections.Generic;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Caches immutable SDL_GPU samplers by engine filtering and wrap state.</summary>
internal sealed class SDL3GpuSamplerCache : IDisposable
{
    private readonly IntPtr device;
    private readonly SDL3GpuWorkQueue workQueue;
    private readonly int maxAnisotropy;
    private readonly Dictionary<(SamplerState State, int MaxMipLevel, int Anisotropy), SDL3GpuOwnedResource> samplers = new();
    private bool disposed;

    public IntPtr Device => !disposed ? device : throw new ObjectDisposedException(nameof(SDL3GpuSamplerCache));
    public int Count => samplers.Count;

    public SDL3GpuSamplerCache(IntPtr device, SDL3GpuWorkQueue workQueue, int maxAnisotropy = 1)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        if (workQueue.Device != device)
            throw new ArgumentException("SDL_GPU sampler cache and work queue must use the same device.", nameof(workQueue));
        if (maxAnisotropy < 1)
            throw new ArgumentOutOfRangeException(nameof(maxAnisotropy));
        this.device = device;
        this.workQueue = workQueue;
        this.maxAnisotropy = maxAnisotropy;
    }

    public IntPtr Get(SamplerState state, int maxMipLevel = int.MaxValue, int anisotropyLevel = 1)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (maxMipLevel < 0)
            throw new ArgumentOutOfRangeException(nameof(maxMipLevel));
        if (anisotropyLevel is < 1 || anisotropyLevel > maxAnisotropy)
            throw new ArgumentOutOfRangeException(nameof(anisotropyLevel));

        var (min, mag, mipmap, maxLod, anisotropic) = Filtering(state.Filtering);
        var effectiveAnisotropy = anisotropic ? anisotropyLevel : 1;
        if (samplers.TryGetValue((state, maxMipLevel, effectiveAnisotropy), out var existing))
            return existing.Handle;
        maxLod = Math.Min(maxLod, maxMipLevel);
        var sampler = SDL3.SDL_CreateGPUSampler(device, new SDL3.SDL_GPUSamplerCreateInfo
        {
            min_filter = min,
            mag_filter = mag,
            mipmap_mode = mipmap,
            address_mode_u = Address(state.WrapS),
            address_mode_v = Address(state.WrapT),
            address_mode_w = SDL3.SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_REPEAT,
            max_lod = maxLod,
            max_anisotropy = effectiveAnisotropy,
            enable_anisotropy = effectiveAnisotropy > 1
        });
        if (sampler == IntPtr.Zero)
            throw new InvalidOperationException($"Creating an SDL_GPU sampler failed: {SDL3.SDL_GetError()}");
        try
        {
            var owned = new SDL3GpuOwnedResource(device, sampler, workQueue, SDL3.SDL_ReleaseGPUSampler);
            samplers.Add((state, maxMipLevel, effectiveAnisotropy), owned);
            return owned.Handle;
        }
        catch
        {
            SDL3.SDL_ReleaseGPUSampler(device, sampler);
            throw;
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        List<Exception>? errors = null;
        foreach (var sampler in samplers.Values)
        {
            try { sampler.Dispose(); }
            catch (Exception exception) { (errors ??= new()).Add(exception); }
        }
        samplers.Clear();
        if (errors != null)
            throw new AggregateException("SDL_GPU sampler-cache retirement failed.", errors);
    }

    private (SDL3.SDL_GPUFilter Min, SDL3.SDL_GPUFilter Mag,
        SDL3.SDL_GPUSamplerMipmapMode Mipmap, float MaxLod, bool Anisotropic) Filtering(TextureFiltering filtering) => filtering switch
    {
        TextureFiltering.Trilinear => (SDL3.SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            SDL3.SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            SDL3.SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_LINEAR, float.MaxValue, false),
        TextureFiltering.Bilinear => (SDL3.SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            SDL3.SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            SDL3.SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST, float.MaxValue, false),
        TextureFiltering.Linear => (SDL3.SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            SDL3.SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            SDL3.SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST, 0, false),
        TextureFiltering.Nearest => (SDL3.SDL_GPUFilter.SDL_GPU_FILTER_NEAREST,
            SDL3.SDL_GPUFilter.SDL_GPU_FILTER_NEAREST,
            SDL3.SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST, 0, false),
        TextureFiltering.Anisotropic => (SDL3.SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            SDL3.SDL_GPUFilter.SDL_GPU_FILTER_LINEAR,
            SDL3.SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_LINEAR, float.MaxValue, true),
        var value => throw new ArgumentOutOfRangeException(nameof(filtering), value, "Unsupported SDL_GPU filter mode.")
    };

    private static SDL3.SDL_GPUSamplerAddressMode Address(WrapMode mode) => mode switch
    {
        WrapMode.Repeat => SDL3.SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_REPEAT,
        WrapMode.MirroredRepeat => SDL3.SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_MIRRORED_REPEAT,
        WrapMode.ClampToEdge => SDL3.SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
        WrapMode.ClampToBorder => throw new NotSupportedException("SDL_GPU samplers do not support ClampToBorder."),
        var value => throw new ArgumentOutOfRangeException(nameof(mode), value, "Unsupported SDL_GPU address mode.")
    };
}
