using System.Buffers.Binary;

namespace LLShaderCompiler;

public readonly record struct SpirvBindingRemap(uint DescriptorSet, uint OriginalBinding, uint SdlBinding,
    SpirvResourceKind Kind = SpirvResourceKind.Unknown, uint ResourceSlot = 0,
    uint SamplerSlot = uint.MaxValue);

internal static class SpirvBindingCompactor
{
    private const uint SpirvMagic = 0x07230203;
    private const ushort OpDecorate = 71;
    private const ushort OpGroupDecorate = 74;
    private const ushort DecorationBinding = 33;
    private const ushort DecorationDescriptorSet = 34;

    public static (byte[] Code, SpirvBindingRemap[] Bindings) Compact(byte[] code, string file,
        ShaderStage stage, IReadOnlyDictionary<uint, SpirvResourceKind>? resourceKinds = null)
    {
        if (code.Length < 20 || (code.Length & 3) != 0)
            throw BindingError(file, stage, "Invalid SPIR-V module length");

        var words = new uint[code.Length / 4];
        for (var i = 0; i < words.Length; i++)
            words[i] = BinaryPrimitives.ReadUInt32LittleEndian(code.AsSpan(i * 4, 4));
        if (words[0] != SpirvMagic)
            throw BindingError(file, stage, "Invalid SPIR-V module signature");

        var bindings = new Dictionary<uint, uint>();
        var descriptorSets = new Dictionary<uint, uint>();
        var instructionOffsets = new List<(int Offset, int Count)>();
        for (var offset = 5; offset < words.Length;)
        {
            var header = words[offset];
            var wordCount = checked((int)(header >> 16));
            var opcode = (ushort)header;
            if (wordCount == 0 || wordCount > words.Length - offset)
                throw BindingError(file, stage, "Malformed SPIR-V instruction length");
            instructionOffsets.Add((offset, wordCount));

            if (opcode == OpDecorate && wordCount >= 4)
            {
                var target = words[offset + 1];
                var decoration = (ushort)words[offset + 2];
                if (decoration == DecorationBinding)
                    bindings[target] = words[offset + 3];
                else if (decoration == DecorationDescriptorSet)
                    descriptorSets[target] = words[offset + 3];
            }
            offset += wordCount;
        }

        foreach (var (offset, wordCount) in instructionOffsets)
        {
            if ((ushort)words[offset] != OpGroupDecorate || wordCount < 3)
                continue;
            var groupId = words[offset + 1];
            if (bindings.ContainsKey(groupId) || descriptorSets.ContainsKey(groupId))
                throw BindingError(file, stage,
                    "SDL_GPU binding compaction does not support SPIR-V decoration groups");
        }

        var resources = bindings
            .Where(x => descriptorSets.ContainsKey(x.Key))
            .Select(x =>
            {
                var set = descriptorSets[x.Key];
                var kind = resourceKinds != null && resourceKinds.TryGetValue(x.Key, out var reflectedKind)
                    ? reflectedKind
                    : SpirvResourceKind.Unsupported;
                return (Id: x.Key, Set: set, Binding: x.Value, Kind: kind);
            })
            .ToArray();
        var remaps = resources
            .GroupBy(x => x.Set)
            .SelectMany(group =>
            {
                var unique = group.Select(x => (x.Binding, x.Kind)).Distinct().ToArray();
                var resourceSlots = unique.GroupBy(x => ResourceCategory(x.Kind))
                    .SelectMany(category => category.OrderBy(x => x.Binding).ThenBy(x => x.Kind)
                        .Select((resource, slot) => (resource, Slot: checked((uint)slot))))
                    .ToDictionary(x => x.resource, x => x.Slot);
                return unique.OrderBy(x => BindingOrder(x.Kind)).ThenBy(x => x.Binding).ThenBy(x => x.Kind)
                    .Select((resource, slot) => new SpirvBindingRemap(group.Key, resource.Binding,
                        checked((uint)slot), resource.Kind, resourceSlots[resource]));
            })
            .OrderBy(x => x.DescriptorSet)
            .ThenBy(x => x.OriginalBinding)
            .ThenBy(x => x.Kind)
            .ToArray();

        var compactSlots = remaps.ToDictionary(x => (x.DescriptorSet, x.OriginalBinding, x.Kind), x => x.SdlBinding);
        var compactById = resources.ToDictionary(x => x.Id,
            x => compactSlots[(x.Set, x.Binding, x.Kind)]);
        foreach (var (offset, wordCount) in instructionOffsets)
        {
            if ((ushort)words[offset] != OpDecorate || wordCount < 4 ||
                (ushort)words[offset + 2] != DecorationBinding)
                continue;
            if (compactById.TryGetValue(words[offset + 1], out var compactBinding))
                words[offset + 3] = compactBinding;
        }

        var compactCode = new byte[code.Length];
        for (var i = 0; i < words.Length; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(compactCode.AsSpan(i * 4, 4), words[i]);
        return (compactCode, remaps);
    }

    private static int ResourceCategory(SpirvResourceKind kind) => kind switch
    {
        SpirvResourceKind.SampledImage or SpirvResourceKind.SeparateSampler => 0,
        SpirvResourceKind.StorageImage or SpirvResourceKind.SeparateImage => 1,
        SpirvResourceKind.StorageBuffer => 2,
        SpirvResourceKind.UniformBuffer => 0,
        _ => 3
    };

    private static int BindingOrder(SpirvResourceKind kind) => kind switch
    {
        SpirvResourceKind.SampledImage or SpirvResourceKind.SeparateSampler => 0,
        SpirvResourceKind.StorageImage or SpirvResourceKind.SeparateImage => 1,
        SpirvResourceKind.StorageBuffer => 2,
        SpirvResourceKind.UniformBuffer => 0,
        _ => 3
    };

    private static ShaderCompilerException BindingError(string file, ShaderStage stage, string message) =>
        new(ShaderError.SdlGpuBindingError, file, 0, 0,
            $"Cannot compact {stage.ToString().ToLowerInvariant()} SPIR-V bindings for SDL_GPU: {message}");
}
