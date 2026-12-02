using System;
using System.Linq;
using System.Runtime.InteropServices;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Caches size-aware shader uniform blocks and pushes them by their reflected binding.</summary>
internal sealed class SDL3GpuUniformBlockSet
{
    private sealed class Block
    {
        public readonly int Binding;
        public readonly uint Slot;
        public readonly byte[] Data;

        public Block(SDL3GpuUniformBlockBinding binding)
        {
            Binding = checked((int)binding.OriginalBinding);
            Slot = binding.SdlBinding;
            Data = new byte[checked((int)binding.SizeBytes)];
        }
    }

    private readonly Block[] vertexBlocks;
    private readonly Block[] fragmentBlocks;
    private readonly ulong[] tags = new ulong[32];

    public SDL3GpuUniformBlockSet(SDL3GpuUniformBindingMap vertex, SDL3GpuUniformBindingMap fragment)
    {
        vertexBlocks = CreateBlocks(vertex);
        fragmentBlocks = CreateBlocks(fragment);
    }

    private static Block[] CreateBlocks(SDL3GpuUniformBindingMap bindings)
    {
        if (bindings.SlotCount > 0 && bindings.UniformBlocks.IsEmpty)
            throw new InvalidOperationException("Size-aware SDL_GPU uniform blocks require version-3 shader metadata.");
        return bindings.UniformBlocks
            .ToArray()
            .Select(x => new Block(x))
            .OrderBy(x => x.Slot)
            .ToArray();
    }

    public bool HasUniformBlock(int index) => index >= 0 && index < tags.Length &&
        (vertexBlocks.Any(x => x.Binding == index) || fragmentBlocks.Any(x => x.Binding == index));

    public ref ulong UniformBlockTag(int index) => ref tags[index];

    public void SetUniformBlock(int index, ReadOnlySpan<byte> data, int forceSize = -1)
    {
        if (index < 0 || index >= tags.Length)
            return;
        Set(vertexBlocks, index, data, forceSize);
        Set(fragmentBlocks, index, data, forceSize);
    }

    public void SetUniformBlock<T>(int index, ref T data, bool forceUpdate = false, int forceSize = -1)
        where T : unmanaged =>
        SetUniformBlock(index, MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref data, 1)), forceSize);

    private static void Set(Block[] blocks, int index, ReadOnlySpan<byte> data, int forceSize)
    {
        foreach (var block in blocks)
        {
            if (block.Binding != index)
                continue;
            var copyLength = forceSize >= 0 ? Math.Min(forceSize, data.Length) : data.Length;
            copyLength = Math.Min(copyLength, block.Data.Length);
            data[..copyLength].CopyTo(block.Data);
        }
    }

    public void Push(SDL3GpuUniformPush push)
    {
        foreach (var block in vertexBlocks)
            push.PushVertex(block.Slot, block.Data);
        foreach (var block in fragmentBlocks)
            push.PushFragment(block.Slot, block.Data);
    }
}
