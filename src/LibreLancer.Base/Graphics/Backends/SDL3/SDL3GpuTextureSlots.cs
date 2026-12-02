using System;
using System.Linq;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Resolves engine texture/sampler slots to reflected SDL_GPU shader bindings.</summary>
internal sealed class SDL3GpuTextureSlots
{
    private readonly Texture?[] textures = new Texture[TextureSlots.Capacity];
    private readonly SamplerState[] samplers = new SamplerState[TextureSlots.Capacity];
    private readonly SDL3GpuSamplerCache samplerCache;
    private int anisotropyLevel = 1;
    public IntPtr Device => samplerCache.Device;
    public int AnisotropyLevel
    {
        get => anisotropyLevel;
        set
        {
            if (value is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(value));
            anisotropyLevel = value;
        }
    }

    public SDL3GpuTextureSlots(SDL3GpuSamplerCache samplerCache)
    {
        this.samplerCache = samplerCache ?? throw new ArgumentNullException(nameof(samplerCache));
        Array.Fill(samplers, SamplerState.LinearRepeat);
    }

    public void SetTextureSlot(int slot, Texture? texture)
    {
        ValidateSlot(slot);
        if (texture?.IsDisposed == true)
            throw new ObjectDisposedException(nameof(texture));
        textures[slot] = texture;
    }

    public void SetSamplerState(int slot, SamplerState samplerState)
    {
        ValidateSlot(slot);
        samplers[slot] = samplerState;
    }

    public void Bind(SDL3GpuShader shader, SDL3GpuRenderPass pass)
    {
        ArgumentNullException.ThrowIfNull(shader);
        ArgumentNullException.ThrowIfNull(pass);
        BindStage(shader, pass, shader.VertexStage, SDL3GpuShader.VertexResourceSet, vertex: true);
        BindStage(shader, pass, shader.FragmentStage, SDL3GpuShader.FragmentResourceSet, vertex: false);
    }

    public SDL3GpuStorageResource ResolveStorageTexture(uint originalBinding)
    {
        if (originalBinding >= textures.Length)
            throw new NotSupportedException($"Storage-image binding {originalBinding} exceeds the engine texture-slot capacity of {textures.Length}.");
        var texture = textures[originalBinding]
                      ?? throw new InvalidOperationException($"No engine texture is assigned to storage-image slot {originalBinding}.");
        if (texture.IsDisposed)
            throw new ObjectDisposedException($"Storage-image texture slot {originalBinding}");
        var resource = texture.Backing switch
        {
            SDL3GpuTexture2D texture2D => texture2D.Resource,
            SDL3GpuTextureCube textureCube => textureCube.Resource,
            _ => throw new ArgumentException($"Texture slot {originalBinding} is not backed by an SDL_GPU texture.")
        };
        if (resource.Device != Device)
            throw new ArgumentException($"Storage-image texture slot {originalBinding} belongs to another SDL_GPU device.");
        if ((resource.Usage & SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_GRAPHICS_STORAGE_READ) == 0)
            throw new NotSupportedException($"Texture slot {originalBinding} was not created for SDL_GPU graphics storage reads.");
        return new SDL3GpuStorageResource(originalBinding, resource.Handle);
    }

    private void BindStage(SDL3GpuShader shader, SDL3GpuRenderPass pass,
        SDL3GpuCompiledStage stage, uint descriptorSet, bool vertex)
    {
        var remaps = stage.BindingRemaps
            .Where(x => x.DescriptorSet == descriptorSet &&
                        x.Kind is SDL3GpuResourceKind.SampledImage or SDL3GpuResourceKind.SeparateSampler)
            .OrderBy(x => x.SdlBinding)
            .ToArray();
        if (remaps.Length == 0 && stage.Samplers == 0)
            return;
        if (remaps.Length == 0)
            throw new NotSupportedException("SDL_GPU shader samplers have no reflected binding map and cannot be resolved to engine texture slots.");
        if ((uint)remaps.Length != stage.Samplers)
            throw new NotSupportedException("SDL_GPU sampler count does not match the reflected sampled-image and separate-sampler bindings.");

        var resources = new SDL3GpuSamplerResource[remaps.Length];
        for (var i = 0; i < remaps.Length; i++)
        {
            var remap = remaps[i];
            uint textureSlot;
            uint samplerSlot;
            if (remap.Kind == SDL3GpuResourceKind.SampledImage)
            {
                textureSlot = remap.OriginalBinding;
                samplerSlot = remap.SamplerSlot;
            }
            else
            {
                // Current engine shaders use matching tN/sN indices. SDL_GPU
                // consumes these as one texture/sampler binding, so pair by
                // source register and reject ambiguous or unpaired resources.
                var pairedImages = stage.BindingRemaps.Where(x =>
                    x.DescriptorSet == descriptorSet &&
                    x.Kind == SDL3GpuResourceKind.SeparateImage &&
                    x.OriginalBinding == remap.OriginalBinding).ToArray();
                if (pairedImages.Length != 1)
                    throw new NotSupportedException($"Separate sampler binding {remap.OriginalBinding} must have exactly one separate image at the matching engine texture slot.");
                textureSlot = pairedImages[0].OriginalBinding;
                samplerSlot = remap.OriginalBinding;
            }

            if (textureSlot >= textures.Length)
                throw new NotSupportedException($"Shader texture binding {textureSlot} exceeds the engine texture-slot capacity of {textures.Length}.");
            if (samplerSlot >= samplers.Length)
                throw new NotSupportedException($"Shader sampler binding {samplerSlot} exceeds the engine sampler-slot capacity of {samplers.Length}.");
            var texture = textures[textureSlot]
                          ?? throw new InvalidOperationException(
                              $"No engine texture is assigned to texture slot {textureSlot} for SDL_GPU shader '{shader.DebugName}' " +
                              $"({(vertex ? "vertex" : "fragment")} stage, binding {remap.SdlBinding}, source binding {remap.OriginalBinding}).");
            if (texture.IsDisposed)
                throw new ObjectDisposedException($"Texture slot {textureSlot}");
            resources[i] = texture.Backing switch
            {
                SDL3GpuTexture2D texture2D => texture2D.GetSamplerResource(remap.OriginalBinding,
                    samplers[samplerSlot], samplerCache, anisotropyLevel),
                SDL3GpuTextureCube textureCube => textureCube.GetSamplerResource(remap.OriginalBinding,
                    samplers[samplerSlot], samplerCache, anisotropyLevel),
                _ => throw new ArgumentException($"Texture slot {textureSlot} is not backed by an SDL_GPU texture.")
            };
        }

        if (vertex)
            shader.BindVertexSamplers(pass, resources);
        else
            shader.BindFragmentSamplers(pass, resources);
    }

    private static void ValidateSlot(int slot)
    {
        if ((uint)slot >= TextureSlots.Capacity)
            throw new ArgumentOutOfRangeException(nameof(slot));
    }
}
