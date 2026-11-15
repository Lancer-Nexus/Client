using System;
using System.Collections.Generic;
using System.Linq;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Maps a shader's original uniform-buffer bindings to SDL_GPU push slots.</summary>
internal sealed class SDL3GpuUniformBindingMap
{
    public const uint VertexUniformSet = 1;
    public const uint FragmentUniformSet = 3;
    private const uint MaxUniformSlotsPerStage = 4;
    private readonly Dictionary<uint, uint> bindingToSlot;
    private readonly SDL3GpuUniformBlockBinding[] uniformBlocks;

    private SDL3GpuUniformBindingMap(Dictionary<uint, uint> bindingToSlot,
        SDL3GpuUniformBlockBinding[] uniformBlocks)
    {
        this.bindingToSlot = bindingToSlot;
        this.uniformBlocks = uniformBlocks;
    }

    public static SDL3GpuUniformBindingMap Create(SDL3GpuCompiledStage stage, uint descriptorSet)
    {
        if (stage.BindingRemaps == null)
            throw new ArgumentException("Shader binding map is null.", nameof(stage));
        if (descriptorSet is not (VertexUniformSet or FragmentUniformSet))
            throw new ArgumentOutOfRangeException(nameof(descriptorSet), descriptorSet,
                "SDL_GPU uniform buffers must use the vertex or fragment uniform descriptor set.");

        var bindings = stage.BindingRemaps
            .Where(x => x.DescriptorSet == descriptorSet)
            .ToArray();
        var uniformBlocks = stage.UniformBlockBindings
            .Where(x => x.DescriptorSet == descriptorSet)
            .ToArray();
        if ((uint)bindings.Length != stage.UniformBuffers)
            throw new InvalidOperationException(
                $"Shader declares {stage.UniformBuffers} uniform buffers but has {bindings.Length} bindings in descriptor set {descriptorSet}.");
        if (uniformBlocks.Length != 0 &&
            (uniformBlocks.Length != bindings.Length || uniformBlocks.Any(x => x.SizeBytes == 0 || (x.SizeBytes & 15) != 0)))
            throw new InvalidOperationException("Shader uniform-block sizes do not match its reflected bindings.");
        if (bindings.Length > MaxUniformSlotsPerStage)
            throw new InvalidOperationException(
                $"Shader requires {bindings.Length} uniform slots (" +
                $"{string.Join(", ", bindings.Select(x => $"b{x.OriginalBinding}->slot{x.SdlBinding}"))}); " +
                $"SDL_GPU supports at most {MaxUniformSlotsPerStage} per stage.");

        var map = new Dictionary<uint, uint>(bindings.Length);
        var slots = new HashSet<uint>();
        foreach (var binding in bindings)
        {
            if (binding.SdlBinding >= MaxUniformSlotsPerStage || !slots.Add(binding.SdlBinding))
                throw new InvalidOperationException("Shader uniform bindings do not map to unique SDL_GPU push slots.");
            if (!map.TryAdd(binding.OriginalBinding, binding.SdlBinding))
                throw new InvalidOperationException("Shader contains duplicate original uniform-buffer bindings.");
        }

        for (uint slot = 0; slot < (uint)bindings.Length; slot++)
            if (!slots.Contains(slot))
                throw new InvalidOperationException("Shader uniform push slots are not compact from zero.");

        return new SDL3GpuUniformBindingMap(map, uniformBlocks);
    }

    public uint SlotCount => checked((uint)bindingToSlot.Count);

    public ReadOnlySpan<SDL3GpuUniformBlockBinding> UniformBlocks => uniformBlocks;

    public uint GetSlot(uint originalBinding) => bindingToSlot.TryGetValue(originalBinding, out var slot)
        ? slot
        : throw new KeyNotFoundException($"Shader has no uniform buffer with original binding {originalBinding}.");
}
