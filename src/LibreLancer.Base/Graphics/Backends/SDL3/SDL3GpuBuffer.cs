using System;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Owns a typed SDL_GPU buffer and retires its handle after queued work completes.</summary>
internal sealed class SDL3GpuBuffer : IDisposable
{
    private readonly SDL3GpuOwnedResource resource;

    public IntPtr Handle => resource.Handle;
    public IntPtr Device => resource.Device;
    public SDL3.SDL_GPUBufferUsageFlags Usage { get; }
    public uint SizeInBytes { get; }

    public SDL3GpuBuffer(IntPtr device, IntPtr handle, SDL3GpuWorkQueue workQueue,
        SDL3.SDL_GPUBufferUsageFlags usage, uint sizeInBytes)
    {
        if ((uint)usage == 0)
            throw new ArgumentOutOfRangeException(nameof(usage));
        if (sizeInBytes == 0)
            throw new ArgumentOutOfRangeException(nameof(sizeInBytes));
        resource = new SDL3GpuOwnedResource(device, handle, workQueue, SDL3.SDL_ReleaseGPUBuffer);
        Usage = usage;
        SizeInBytes = sizeInBytes;
    }

    /// <summary>
    /// Creates a GPU buffer and records its initial data in an existing upload batch.
    /// The caller must keep the returned transfer buffer alive until that batch has
    /// been submitted and its copy has completed.
    /// </summary>
    public static unsafe (SDL3GpuBuffer Buffer, IntPtr TransferBuffer) CreateUploaded(
        IntPtr device, SDL3GpuUploadBatch uploads, SDL3GpuWorkQueue workQueue,
        ReadOnlySpan<byte> data, SDL3.SDL_GPUBufferUsageFlags usage, string label)
    {
        ArgumentNullException.ThrowIfNull(uploads);
        ArgumentNullException.ThrowIfNull(workQueue);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        if (uploads.Device != device || workQueue.Device != device)
            throw new ArgumentException("SDL_GPU buffer, upload batch and retirement queue must use the same device.",
                nameof(device));
        if (data.IsEmpty)
            throw new ArgumentException("SDL_GPU buffer upload data cannot be empty.", nameof(data));
        if ((uint)usage == 0)
            throw new ArgumentOutOfRangeException(nameof(usage));

        var byteSize = checked((uint)data.Length);
        var buffer = SDL3.SDL_CreateGPUBuffer(device, new SDL3.SDL_GPUBufferCreateInfo
        {
            usage = usage,
            size = byteSize
        });
        if (buffer == IntPtr.Zero)
            throw Failure($"Creating the SDL_GPU {label} buffer failed");

        var transfer = SDL3.SDL_CreateGPUTransferBuffer(device, new SDL3.SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL3.SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = byteSize
        });
        if (transfer == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUBuffer(device, buffer);
            throw Failure($"Creating the SDL_GPU {label} upload buffer failed");
        }

        var mapped = SDL3.SDL_MapGPUTransferBuffer(device, transfer, false);
        if (mapped == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUBuffer(device, buffer);
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw Failure($"Mapping the SDL_GPU {label} upload buffer failed");
        }

        fixed (byte* source = data)
            Buffer.MemoryCopy(source, (void*)mapped, byteSize, byteSize);
        SDL3.SDL_UnmapGPUTransferBuffer(device, transfer);

        var ownedBuffer = new SDL3GpuBuffer(device, buffer, workQueue, usage, byteSize);
        try
        {
            var sourceLocation = new SDL3.SDL_GPUTransferBufferLocation
                { transfer_buffer = transfer, offset = 0 };
            var destination = new SDL3.SDL_GPUBufferRegion
                { buffer = buffer, offset = 0, size = byteSize };
            uploads.UploadBuffer(sourceLocation, destination);
        }
        catch
        {
            ownedBuffer.Dispose();
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw;
        }

        return (ownedBuffer, transfer);
    }

    public void Dispose() => resource.Dispose();

    /// <summary>Transfers native-handle ownership to a frame-scoped resource owner.</summary>
    public IntPtr Detach() => resource.Detach();

    private static InvalidOperationException Failure(string operation) =>
        new($"{operation}: {SDL3.SDL_GetError()}");
}
