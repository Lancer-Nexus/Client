using System;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Validates stage slots and pushes caller-packed std140 data to SDL_GPU command buffers.</summary>
internal sealed class SDL3GpuUniformPush
{
    private const uint MaxUniformSlotsPerStage = 4;
    private readonly IntPtr commandBuffer;
    private readonly uint vertexSlots;
    private readonly uint fragmentSlots;
    private readonly uint computeSlots;

    public SDL3GpuUniformPush(IntPtr commandBuffer, uint vertexSlots, uint fragmentSlots,
        uint computeSlots = 0)
    {
        if (commandBuffer == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU command-buffer handle is null.", nameof(commandBuffer));
        ValidateSlotCount(vertexSlots, nameof(vertexSlots));
        ValidateSlotCount(fragmentSlots, nameof(fragmentSlots));
        ValidateSlotCount(computeSlots, nameof(computeSlots));
        this.commandBuffer = commandBuffer;
        this.vertexSlots = vertexSlots;
        this.fragmentSlots = fragmentSlots;
        this.computeSlots = computeSlots;
    }

    public unsafe void PushVertex(uint slot, ReadOnlySpan<byte> data)
    {
        ValidatePayload(slot, vertexSlots, data, nameof(vertexSlots));
        fixed (byte* pointer = data)
            SDL3.SDL_PushGPUVertexUniformData(commandBuffer, slot, (IntPtr)pointer, (uint)data.Length);
    }

    public unsafe void PushFragment(uint slot, ReadOnlySpan<byte> data)
    {
        ValidatePayload(slot, fragmentSlots, data, nameof(fragmentSlots));
        fixed (byte* pointer = data)
            SDL3.SDL_PushGPUFragmentUniformData(commandBuffer, slot, (IntPtr)pointer, (uint)data.Length);
    }

    public unsafe void PushCompute(uint slot, ReadOnlySpan<byte> data)
    {
        ValidatePayload(slot, computeSlots, data, nameof(computeSlots));
        fixed (byte* pointer = data)
            SDL3.SDL_PushGPUComputeUniformData(commandBuffer, slot, (IntPtr)pointer, (uint)data.Length);
    }

    private static void ValidatePayload(uint slot, uint slotCount, ReadOnlySpan<byte> data, string countName)
    {
        if (slot >= slotCount)
            throw new ArgumentOutOfRangeException(nameof(slot), slot,
                $"Uniform slot {slot} is outside the shader's declared {countName} range ({slotCount}).");
        if (data.IsEmpty || (data.Length & 3) != 0)
            throw new ArgumentException("SDL_GPU uniform payloads must be nonempty and have a 4-byte-aligned size.", nameof(data));
    }

    private static void ValidateSlotCount(uint count, string name)
    {
        if (count > MaxUniformSlotsPerStage)
            throw new ArgumentOutOfRangeException(name, count,
                $"SDL_GPU supports at most {MaxUniformSlotsPerStage} uniform slots per shader stage.");
    }
}
