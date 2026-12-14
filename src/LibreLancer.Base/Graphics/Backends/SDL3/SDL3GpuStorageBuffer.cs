using System;
using System.Collections.Generic;
using LibreLancer;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

internal readonly record struct SDL3GpuStorageBinding(SDL3GpuStorageBuffer Buffer, IntPtr Handle);

/// <summary>Implements range-aware SDL_GPU storage bindings and staged streaming uploads.</summary>
internal sealed class SDL3GpuStorageBuffer : IStorageBuffer
{
    private readonly SDL3GpuBufferHost host;
    private readonly int size;
    private readonly int stride;
    private readonly NativeBuffer data;
    private readonly Dictionary<(int Start, int Count, ulong Revision), IntPtr> rangeViews = new();
    private SDL3GpuFrame? cachedFrame;
    private ulong dataRevision;
    private bool streaming;
    private bool disposed;
    private SDL3GpuBuffer? buffer;

    public SDL3GpuBuffer Buffer => buffer ?? throw new ObjectDisposedException(nameof(SDL3GpuStorageBuffer));

    public SDL3GpuStorageBuffer(SDL3GpuBufferHost host, int size, int stride)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (size <= 0)
            throw new ArgumentOutOfRangeException(nameof(size));
        if (stride <= 0 || stride % 16 != 0)
            throw new ArgumentOutOfRangeException(nameof(stride), "SDL_GPU storage-buffer strides must be positive multiples of 16 bytes.");
        this.host = host;
        this.size = size;
        this.stride = stride;
        data = UnsafeHelpers.Allocate(checked(size * stride));
        unsafe { new Span<byte>((void*)data.Handle, checked(size * stride)).Clear(); }
        try
        {
            buffer = host.CreateBuffer(checked((uint)(size * stride)),
                SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ);
        }
        catch
        {
            data.Dispose();
            throw;
        }
    }

    public int GetAlignedIndex(int input)
    {
        if (input < 0 || input >= size)
            throw new ArgumentOutOfRangeException(nameof(input));
        var byteOffset = checked(input * stride);
        var alignedOffset = checked((byteOffset + 3) & ~3);
        return alignedOffset / stride;
    }

    public void BindTo(int binding, int start = 0, int count = 0)
    {
        ObjectDisposedException.ThrowIf(buffer == null, this);
        if (start < 0 || count < 0 || start > size)
            throw new ArgumentOutOfRangeException(nameof(start));
        var rangeCount = count <= 0 ? size : count;
        if (rangeCount > size - start)
            throw new IndexOutOfRangeException();
        if (rangeCount == 0)
            throw new ArgumentOutOfRangeException(nameof(count), "SDL_GPU storage-buffer ranges cannot be empty.");
        var handle = Buffer.Handle;
        if (start != 0 || rangeCount != size)
        {
            var frame = host.ActiveFrame
                        ?? throw new InvalidOperationException("SDL_GPU storage-buffer ranges require an active frame.");
            if (!ReferenceEquals(frame, cachedFrame))
            {
                rangeViews.Clear();
                cachedFrame = frame;
            }
            var key = (start, rangeCount, dataRevision);
            if (!rangeViews.TryGetValue(key, out handle))
            {
                unsafe
                {
                    var bytes = new ReadOnlySpan<byte>((byte*)data.Handle + checked(start * stride),
                        checked(rangeCount * stride));
                    handle = host.CreateTransientStorageBuffer(bytes);
                }
                rangeViews.Add(key, handle);
            }
        }
        host.SetStorageBinding(binding, this, handle);
    }

    public unsafe ref T Data<T>(int i) where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if ((uint)i >= (uint)size)
            throw new IndexOutOfRangeException();
        if (!streaming)
            throw new InvalidOperationException("Storage buffer is not being streamed.");
        if (sizeof(T) > stride)
            throw new ArgumentException("The requested data type is larger than the storage-buffer stride.", nameof(T));
        return ref *(T*)((byte*)data.Handle + checked(i * stride));
    }

    public IntPtr BeginStreaming()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (streaming)
            throw new InvalidOperationException("Storage buffer is already being streamed.");
        ObjectDisposedException.ThrowIf(buffer == null, this);
        streaming = true;
        return data.Handle;
    }

    public void EndStreaming(int count)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!streaming)
            throw new InvalidOperationException("Storage buffer is not being streamed.");
        if ((uint)count > (uint)size)
            throw new ArgumentOutOfRangeException(nameof(count));
        streaming = false;
        try
        {
            if (count > 0)
            {
                unsafe
                {
                    var bytes = new ReadOnlySpan<byte>((void*)data.Handle, checked(count * stride));
                    host.UploadBuffer(Buffer, 0, bytes);
                }
            }
        }
        finally
        {
            dataRevision = checked(dataRevision + 1);
            rangeViews.Clear();
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        host.RemoveStorageBuffer(this);
        data.Dispose();
        var owned = buffer;
        buffer = null;
        owned?.Dispose();
    }
}
