using System;
using System.Runtime.InteropServices;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Implements the engine index-buffer contract over an SDL_GPU index buffer.</summary>
internal sealed class SDL3GpuElementBuffer : IElementBuffer
{
    private readonly ISDL3GpuBufferHost host;
    private SDL3GpuBuffer? buffer;
    private int maxSetBytes;

    public int IndexCount { get; private set; }
    public SDL3GpuBuffer Buffer => buffer ?? throw new ObjectDisposedException(nameof(SDL3GpuElementBuffer));

    public SDL3GpuElementBuffer(ISDL3GpuBufferHost host, int count, bool isDynamic = false)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count));
        if (host.Device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU buffer host has no device.", nameof(host));
        this.host = host;
        IndexCount = count;
        var created = host.CreateBuffer(Math.Max(1u, checked((uint)(count * sizeof(ushort)))),
            SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX);
        if (created.Device != host.Device ||
            (created.Usage & SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX) == 0 ||
            created.SizeInBytes < Math.Max(1u, checked((uint)(count * sizeof(ushort)))))
        {
            created.Dispose();
            throw new InvalidOperationException("SDL_GPU element buffer does not meet its host's device, usage and size requirements.");
        }
        buffer = created;
    }

    public void SetData(short[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        SetData(MemoryMarshal.AsBytes(data.AsSpan()));
    }

    public void SetData(ReadOnlySpan<ushort> data)
    {
        SetData(MemoryMarshal.AsBytes(data));
    }

    public void SetData(ushort[] data, int count, int start = 0)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (count < 0 || start < 0 || count > data.Length || start > IndexCount - count)
            throw new ArgumentOutOfRangeException(nameof(count), "Index upload range exceeds the SDL_GPU element buffer.");
        if (count == 0)
            return;
        var bytes = MemoryMarshal.AsBytes(data.AsSpan(0, count));
        host.UploadBuffer(Buffer, checked((uint)(start * sizeof(ushort))), bytes);
        maxSetBytes = Math.Max(maxSetBytes, checked((start + count) * sizeof(ushort)));
    }

    private void SetData(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
            return;
        if (bytes.Length > Buffer.SizeInBytes)
            throw new ArgumentException("Index upload data exceeds the SDL_GPU element buffer capacity.", nameof(bytes));
        host.UploadBuffer(Buffer, 0, bytes);
        maxSetBytes = Math.Max(maxSetBytes, bytes.Length);
    }

    public void Expand(int newSize)
    {
        if (newSize < IndexCount)
            throw new InvalidOperationException("An SDL_GPU element buffer cannot be shrunk.");
        if (newSize == IndexCount)
            return;
        var source = Buffer;
        var expanded = host.ExpandBuffer(source, checked((uint)(newSize * sizeof(ushort))),
            checked((uint)maxSetBytes));
        if (ReferenceEquals(expanded, source))
            throw new InvalidOperationException("SDL_GPU element-buffer expansion must return a new buffer.");
        if (expanded.Device != source.Device ||
            (expanded.Usage & SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX) == 0 ||
            expanded.SizeInBytes < checked((uint)(newSize * sizeof(ushort))))
        {
            expanded.Dispose();
            throw new InvalidOperationException("Expanded SDL_GPU element buffer does not preserve its device, usage and capacity.");
        }
        buffer = expanded;
        IndexCount = newSize;
        source.Dispose();
    }

    public bool UsesDevice(IntPtr device) => Buffer.Device == device;

    public void Dispose()
    {
        var owned = buffer;
        buffer = null;
        owned?.Dispose();
    }
}
