using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using LibreLancer.Graphics;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

internal enum SDL3GpuResourceKind : byte
{
    Unknown,
    SampledImage,
    StorageImage,
    StorageBuffer,
    UniformBuffer,
    SeparateImage,
    SeparateSampler,
    Unsupported
}

internal readonly record struct SDL3GpuBindingRemap(uint DescriptorSet, uint OriginalBinding, uint SdlBinding,
    SDL3GpuResourceKind Kind, uint ResourceSlot, uint SamplerSlot = uint.MaxValue);
internal readonly record struct SDL3GpuSamplerResource(uint OriginalBinding, IntPtr Texture, IntPtr Sampler);
internal readonly record struct SDL3GpuStorageResource(uint OriginalBinding, IntPtr Handle);
internal readonly record struct SDL3GpuUniformBlockBinding(uint DescriptorSet, uint OriginalBinding,
    uint SdlBinding, uint SizeBytes);

internal readonly record struct SDL3GpuCompiledStage(uint Samplers, uint StorageTextures, uint StorageBuffers,
    uint UniformBuffers, SDL3GpuBindingRemap[] BindingRemaps, SDL3GpuUniformBlockBinding[] UniformBlockBindings,
    string Entrypoint, byte[] Code);

internal readonly record struct SDL3GpuShaderProgram(SDL3GpuCompiledStage Vertex, SDL3GpuCompiledStage Fragment);

/// <summary>
/// Reads the SDL_GPU SPIR-V payload and its logical-to-compact descriptor map from a compiled shader.
/// This is shared by the SDL_GPU probe and the renderer backend.
/// </summary>
internal static class SDL3GpuShaderProgramReader
{
    public static SDL3GpuShaderProgram Parse(ReadOnlySpan<byte> shaderBytes)
    {
        var hasBindingMap = ShaderBytecodes.GetVersion(shaderBytes) >= 2;
        var hasUniformBlocks = ShaderBytecodes.GetVersion(shaderBytes) >= 3;
        var hasResourceKinds = ShaderBytecodes.GetVersion(shaderBytes) >= 4;
        var hasResourceSlots = ShaderBytecodes.GetVersion(shaderBytes) >= 5;
        var hasSamplerSlots = ShaderBytecodes.GetVersion(shaderBytes) >= 6;
        var program = ShaderBytecodes.GetSPIRV(shaderBytes);
        var offset = 0;
        var vertex = ReadStage(program, ref offset, hasBindingMap, hasUniformBlocks, hasResourceKinds, hasResourceSlots, hasSamplerSlots);
        var fragment = ReadStage(program, ref offset, hasBindingMap, hasUniformBlocks, hasResourceKinds, hasResourceSlots, hasSamplerSlots);
        if (offset != program.Length)
            throw new InvalidDataException("Unexpected trailing data in SDL_GPU shader program.");

        if (hasBindingMap)
        {
            ValidateBindingRemaps(vertex, hasResourceKinds, hasSamplerSlots);
            ValidateBindingRemaps(fragment, hasResourceKinds, hasSamplerSlots);
        }
        if (hasUniformBlocks)
        {
            ValidateUniformBlocks(vertex, SDL3GpuUniformBindingMap.VertexUniformSet);
            ValidateUniformBlocks(fragment, SDL3GpuUniformBindingMap.FragmentUniformSet);
        }

        return new SDL3GpuShaderProgram(vertex, fragment);
    }

    private static SDL3GpuCompiledStage ReadStage(ReadOnlySpan<byte> program, ref int offset, bool hasBindingMap,
        bool hasUniformBlocks, bool hasResourceKinds, bool hasResourceSlots, bool hasSamplerSlots)
    {
        var samplers = ReadVarUInt32(program, ref offset);
        var storageTextures = ReadVarUInt32(program, ref offset);
        var storageBuffers = ReadVarUInt32(program, ref offset);
        var uniformBuffers = ReadVarUInt32(program, ref offset);
        var bindingCount = hasBindingMap ? checked((int)ReadVarUInt32(program, ref offset)) : 0;
        if (bindingCount > 128)
            throw new InvalidDataException("SDL_GPU shader has an unreasonable binding map size.");

        var bindingRemaps = new SDL3GpuBindingRemap[bindingCount];
        for (var i = 0; i < bindingRemaps.Length; i++)
        {
            var descriptorSet = ReadVarUInt32(program, ref offset);
            var originalBinding = ReadVarUInt32(program, ref offset);
            var sdlBinding = ReadVarUInt32(program, ref offset);
            var kind = hasResourceKinds
                ? (SDL3GpuResourceKind)ReadVarUInt32(program, ref offset)
                : SDL3GpuResourceKind.Unknown;
            if (!Enum.IsDefined(kind) || (hasResourceKinds && kind == SDL3GpuResourceKind.Unknown))
                throw new InvalidDataException("SDL_GPU shader binding metadata has an unknown resource kind.");
            var resourceSlot = hasResourceSlots ? ReadVarUInt32(program, ref offset) : sdlBinding;
            var samplerSlot = hasSamplerSlots ? ReadVarUInt32(program, ref offset) : uint.MaxValue;
            bindingRemaps[i] = new SDL3GpuBindingRemap(descriptorSet, originalBinding, sdlBinding,
                kind, resourceSlot, samplerSlot);
        }
        if (hasResourceKinds && !hasResourceSlots)
            AssignLegacyResourceSlots(bindingRemaps);

        var uniformBlockCount = hasUniformBlocks ? checked((int)ReadVarUInt32(program, ref offset)) : 0;
        if (uniformBlockCount > 128)
            throw new InvalidDataException("SDL_GPU shader has an unreasonable uniform-block metadata count.");
        var uniformBlocks = new SDL3GpuUniformBlockBinding[uniformBlockCount];
        for (var i = 0; i < uniformBlocks.Length; i++)
        {
            var descriptorSet = ReadVarUInt32(program, ref offset);
            var originalBinding = ReadVarUInt32(program, ref offset);
            var sizeBytes = ReadVarUInt32(program, ref offset);
            var remap = bindingRemaps.FirstOrDefault(x =>
                x.DescriptorSet == descriptorSet && x.OriginalBinding == originalBinding);
            if (remap.DescriptorSet != descriptorSet || remap.OriginalBinding != originalBinding || sizeBytes == 0)
                throw new InvalidDataException("SDL_GPU shader uniform-block metadata has no matching binding or valid size.");
            uniformBlocks[i] = new SDL3GpuUniformBlockBinding(descriptorSet, originalBinding,
                remap.ResourceSlot, sizeBytes);
        }

        var entrypointLength = checked((int)ReadVarUInt32(program, ref offset));
        EnsureAvailable(program, offset, entrypointLength);
        var entrypoint = Encoding.UTF8.GetString(program.Slice(offset, entrypointLength));
        offset += entrypointLength;

        var codeLength = checked((int)ReadVarUInt32(program, ref offset));
        EnsureAvailable(program, offset, codeLength);
        var code = program.Slice(offset, codeLength).ToArray();
        offset += codeLength;

        return new SDL3GpuCompiledStage(samplers, storageTextures, storageBuffers, uniformBuffers,
            bindingRemaps, uniformBlocks, entrypoint, code);
    }

    private static void ValidateUniformBlocks(SDL3GpuCompiledStage stage, uint descriptorSet)
    {
        var blocks = stage.UniformBlockBindings;
        if ((uint)blocks.Length != stage.UniformBuffers)
            throw new InvalidDataException("SDL_GPU shader uniform-block metadata count does not match reflection.");
        var bindings = new System.Collections.Generic.HashSet<uint>();
        foreach (var block in blocks)
        {
            if (block.DescriptorSet != descriptorSet || block.SizeBytes == 0 || (block.SizeBytes & 15) != 0 ||
                !bindings.Add(block.OriginalBinding))
                throw new InvalidDataException("SDL_GPU shader uniform-block metadata has an invalid set, size, or duplicate binding.");
            if (!stage.BindingRemaps.Any(x => x.DescriptorSet == descriptorSet &&
                    x.OriginalBinding == block.OriginalBinding && x.ResourceSlot == block.SdlBinding))
                throw new InvalidDataException("SDL_GPU shader uniform-block metadata disagrees with the descriptor remap.");
        }
    }

    private static void ValidateBindingRemaps(SDL3GpuCompiledStage stage, bool hasResourceKinds, bool hasSamplerSlots)
    {
        if (stage.Code.Length < 20 || (stage.Code.Length & 3) != 0 ||
            BinaryPrimitives.ReadUInt32LittleEndian(stage.Code) != 0x07230203)
            throw new InvalidDataException("SDL_GPU shader contains invalid SPIR-V.");

        var descriptorSets = new System.Collections.Generic.Dictionary<uint, uint>();
        var bindings = new System.Collections.Generic.Dictionary<uint, uint>();
        var words = new uint[stage.Code.Length / 4];
        for (var i = 0; i < words.Length; i++)
            words[i] = BinaryPrimitives.ReadUInt32LittleEndian(stage.Code.AsSpan(i * 4, 4));

        for (var offset = 5; offset < words.Length;)
        {
            var wordCount = checked((int)(words[offset] >> 16));
            if (wordCount == 0 || wordCount > words.Length - offset)
                throw new InvalidDataException("SDL_GPU shader contains a malformed SPIR-V instruction.");

            if ((ushort)words[offset] == 71 && wordCount >= 4)
            {
                var target = words[offset + 1];
                var decoration = (ushort)words[offset + 2];
                if (decoration == 33)
                    bindings[target] = words[offset + 3];
                else if (decoration == 34)
                    descriptorSets[target] = words[offset + 3];
            }
            offset += wordCount;
        }

        var actualBindings = new System.Collections.Generic.HashSet<(uint Set, uint SdlBinding)>();
        foreach (var binding in bindings)
        {
            if (descriptorSets.TryGetValue(binding.Key, out var set))
                actualBindings.Add((set, binding.Value));
        }

        if (actualBindings.Count != stage.BindingRemaps.Length)
            throw new InvalidDataException("SDL_GPU shader binding map does not cover every SPIR-V descriptor.");

        var remappedBindings = new System.Collections.Generic.HashSet<(uint Set, uint Original, SDL3GpuResourceKind Kind)>();
        foreach (var group in stage.BindingRemaps.GroupBy(x => x.DescriptorSet))
        {
            var ordered = group.OrderBy(x => BindingOrder(x.Kind)).ThenBy(x => x.OriginalBinding).ThenBy(x => x.Kind).ToArray();
            for (var i = 0; i < ordered.Length; i++)
            {
                var remap = ordered[i];
                if (remap.SdlBinding != (uint)i)
                    throw new InvalidDataException($"SDL_GPU descriptor set {group.Key} is not compact.");
                if (!actualBindings.Contains((remap.DescriptorSet, remap.SdlBinding)))
                    throw new InvalidDataException("SDL_GPU shader binding map refers to a missing compact SPIR-V binding.");
                if (!remappedBindings.Add((remap.DescriptorSet, remap.OriginalBinding, remap.Kind)))
                    throw new InvalidDataException("SDL_GPU shader binding map contains a duplicate original binding.");
                if (hasResourceKinds && remap.Kind == SDL3GpuResourceKind.Unknown)
                    throw new InvalidDataException("SDL_GPU shader binding map omits a descriptor resource kind.");
                if (hasSamplerSlots && remap.Kind == SDL3GpuResourceKind.SampledImage &&
                    remap.SamplerSlot >= TextureSlots.Capacity)
                    throw new InvalidDataException($"SDL_GPU sampled-image binding {remap.OriginalBinding} has no valid engine sampler-slot mapping.");
            }
            if (hasResourceKinds)
            {
                foreach (var category in group.GroupBy(x => ResourceCategory(x.Kind)))
                {
                    var categoryBindings = category.OrderBy(x => x.OriginalBinding).ThenBy(x => x.Kind).ToArray();
                    for (var i = 0; i < categoryBindings.Length; i++)
                        if (categoryBindings[i].ResourceSlot != (uint)i)
                            throw new InvalidDataException($"SDL_GPU descriptor set {group.Key} has a non-compact resource-kind slot.");
                }
            }
        }
    }

    private static void AssignLegacyResourceSlots(SDL3GpuBindingRemap[] remaps)
    {
        foreach (var group in remaps.Select((value, index) => (value, index)).GroupBy(x =>
                     (x.value.DescriptorSet, Category: ResourceCategory(x.value.Kind))))
        {
            var ordered = group.OrderBy(x => x.value.OriginalBinding).ThenBy(x => x.value.Kind).ToArray();
            for (var i = 0; i < ordered.Length; i++)
                remaps[ordered[i].index] = ordered[i].value with { ResourceSlot = (uint)i };
        }
    }

    private static int ResourceCategory(SDL3GpuResourceKind kind) => kind switch
    {
        SDL3GpuResourceKind.SampledImage or SDL3GpuResourceKind.SeparateSampler => 0,
        SDL3GpuResourceKind.StorageImage or SDL3GpuResourceKind.SeparateImage => 1,
        SDL3GpuResourceKind.StorageBuffer => 2,
        SDL3GpuResourceKind.UniformBuffer => 0,
        _ => 3
    };

    private static int BindingOrder(SDL3GpuResourceKind kind) => kind switch
    {
        SDL3GpuResourceKind.SampledImage or SDL3GpuResourceKind.SeparateSampler => 0,
        SDL3GpuResourceKind.StorageImage or SDL3GpuResourceKind.SeparateImage => 1,
        SDL3GpuResourceKind.StorageBuffer => 2,
        SDL3GpuResourceKind.UniformBuffer => 0,
        _ => 3
    };

    private static uint ReadVarUInt32(ReadOnlySpan<byte> data, ref int offset)
    {
        EnsureAvailable(data, offset, 1);
        var b = data[offset++];
        uint value = (uint)(b & 0x7F);
        var extraCount = 0;
        while ((b & 0x80) != 0 && extraCount < 4)
        {
            EnsureAvailable(data, offset, 1);
            b = data[offset++];
            var shift = 7 * (++extraCount);
            var mask = extraCount == 4 ? 0x0F : 0x7F;
            value |= (uint)(b & mask) << shift;
        }

        value += extraCount switch
        {
            1 => 128u,
            2 => 16512u,
            3 => 2113663u,
            4 => 270549119u,
            _ => 0u
        };
        if ((b & 0x80) != 0)
            throw new InvalidDataException("Invalid variable-length integer in SDL_GPU shader program.");
        return value;
    }

    private static void EnsureAvailable(ReadOnlySpan<byte> data, int offset, int count)
    {
        if (offset < 0 || count < 0 || offset > data.Length - count)
            throw new InvalidDataException("Truncated SDL_GPU shader program.");
    }
}
