using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Owns mesh buffer allocation and batches staging uploads for one SDL_GPU device.</summary>
internal sealed class SDL3GpuBufferHost : ISDL3GpuBufferHost, IDisposable
{
    private readonly SDL3GpuWorkQueue workQueue;
    private readonly List<IntPtr> stagingBuffers = new();
    private readonly Dictionary<int, SDL3GpuStorageBinding> storageBindings = new();
    private SDL3GpuUploadBatch? uploads;
    private SDL3GpuFrame? activeFrame;
    private IntPtr device;

    public IntPtr Device => device != IntPtr.Zero
        ? device
        : throw new ObjectDisposedException(nameof(SDL3GpuBufferHost));

    public IStorageBuffer CreateStorageBuffer(int size, int stride) =>
        new SDL3GpuStorageBuffer(this, size, stride);

    internal void SetStorageBinding(int binding, SDL3GpuStorageBuffer buffer, IntPtr handle)
    {
        EnsureDevice();
        if (binding < 0)
            throw new ArgumentOutOfRangeException(nameof(binding));
        ArgumentNullException.ThrowIfNull(buffer);
        if (handle == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU storage-buffer binding handle is null.", nameof(handle));
        storageBindings[binding] = new SDL3GpuStorageBinding(buffer, handle);
    }

    internal void RemoveStorageBuffer(SDL3GpuStorageBuffer buffer)
    {
        foreach (var binding in storageBindings.Where(x => ReferenceEquals(x.Value.Buffer, buffer))
                     .Select(x => x.Key).ToArray())
            storageBindings.Remove(binding);
    }

    internal SDL3GpuFrame? ActiveFrame => activeFrame;

    internal void SetActiveFrame(SDL3GpuFrame? frame)
    {
        EnsureDevice();
        if (frame != null && frame.Device != device)
            throw new ArgumentException("SDL_GPU storage-buffer frame belongs to another device.", nameof(frame));
        activeFrame = frame;
    }

    internal IntPtr CreateTransientStorageBuffer(ReadOnlySpan<byte> data)
    {
        EnsureDevice();
        var frame = activeFrame ?? throw new InvalidOperationException("SDL_GPU storage-buffer ranges require an active frame.");
        if (data.IsEmpty)
            throw new ArgumentException("SDL_GPU storage-buffer range cannot be empty.", nameof(data));
        var transient = CreateBuffer(checked((uint)data.Length),
            SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ);
        try
        {
            UploadBuffer(transient, 0, data);
            // The frame owner flushes this staging copy before submitting or
            // cancelling the frame, so the draw and the upload stay ordered.
            try
            {
                frame.RetireAfterSubmit(transient.Dispose);
            }
            catch
            {
                transient.Dispose();
                throw;
            }
            return transient.Handle;
        }
        catch
        {
            transient.Dispose();
            throw;
        }
    }

    public void BindStorageResources(SDL3GpuShader shader, SDL3GpuRenderPass pass,
        SDL3GpuTextureSlots? textureSlots)
    {
        ArgumentNullException.ThrowIfNull(shader);
        ArgumentNullException.ThrowIfNull(pass);
        BindStorageBuffers(shader, pass, shader.VertexStage, vertex: true);
        BindStorageBuffers(shader, pass, shader.FragmentStage, vertex: false);
        BindStorageTextures(shader, pass, shader.VertexStage, textureSlots, vertex: true);
        BindStorageTextures(shader, pass, shader.FragmentStage, textureSlots, vertex: false);
    }

    private void BindStorageBuffers(SDL3GpuShader shader, SDL3GpuRenderPass pass,
        SDL3GpuCompiledStage stage, bool vertex)
    {
        var remaps = stage.BindingRemaps
            .Where(x => x.Kind == SDL3GpuResourceKind.StorageBuffer && x.DescriptorSet == (vertex ? 0u : 2u))
            .ToArray();
        var resources = new SDL3GpuStorageResource[remaps.Length];
        for (var i = 0; i < remaps.Length; i++)
        {
            var bound = storageBindings.TryGetValue(checked((int)remaps[i].OriginalBinding), out var resource)
                ? resource
                : throw new InvalidOperationException($"SDL_GPU storage binding {remaps[i].OriginalBinding} has no buffer.");
            _ = bound.Buffer.Buffer.Handle; // Fail if the engine disposed a still-bound resource.
            resources[i] = new SDL3GpuStorageResource(remaps[i].OriginalBinding, bound.Handle);
        }
        if (vertex)
            shader.BindVertexStorageBuffers(pass, resources);
        else
            shader.BindFragmentStorageBuffers(pass, resources);
    }

    private static void BindStorageTextures(SDL3GpuShader shader, SDL3GpuRenderPass pass,
        SDL3GpuCompiledStage stage, SDL3GpuTextureSlots? textureSlots, bool vertex)
    {
        if (stage.StorageTextures == 0)
            return;
        var images = stage.BindingRemaps
            .Where(x => x.Kind == SDL3GpuResourceKind.SeparateImage &&
                        x.DescriptorSet == (vertex ? 0u : 2u))
            .OrderBy(x => x.ResourceSlot)
            .ToArray();
        if ((uint)images.Length != stage.StorageTextures)
            throw new NotSupportedException("SDL_GPU graphics storage-image writes are unsupported; only unpaired read-only images can be bound.");
        var slots = textureSlots
                    ?? throw new InvalidOperationException("SDL_GPU storage images have no engine texture-slot resolver.");
        var resources = new SDL3GpuStorageResource[images.Length];
        for (var i = 0; i < images.Length; i++)
            resources[i] = slots.ResolveStorageTexture(images[i].OriginalBinding);
        if (vertex)
            shader.BindVertexStorageTextures(pass, resources);
        else
            shader.BindFragmentStorageTextures(pass, resources);
    }

    /// <summary>Raised by the render-pass owner to encode the requested draw in its active pass.</summary>
    public Action<SDL3GpuVertexBuffer, PrimitiveTypes, int, int, int>? IndexedDraw { get; set; }
    public Action<SDL3GpuVertexBuffer, PrimitiveTypes, int, int>? DrawVertices { get; set; }
    public Action<SDL3GpuVertexBuffer, PrimitiveTypes, int, ReadOnlyMemory<ushort>>? DrawImmediate { get; set; }

    public SDL3GpuBufferHost(IntPtr device, SDL3GpuWorkQueue workQueue)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        if (workQueue.Device != device)
            throw new ArgumentException("SDL_GPU buffer host and retirement queue must use the same device.", nameof(workQueue));
        this.device = device;
        this.workQueue = workQueue;
    }

    public SDL3GpuBuffer CreateBuffer(uint sizeInBytes, SDL3.SDL_GPUBufferUsageFlags usage)
    {
        EnsureDevice();
        if (sizeInBytes == 0)
            throw new ArgumentOutOfRangeException(nameof(sizeInBytes));
        if ((uint)usage == 0)
            throw new ArgumentOutOfRangeException(nameof(usage));
        var handle = SDL3.SDL_CreateGPUBuffer(device, new SDL3.SDL_GPUBufferCreateInfo
        {
            usage = usage,
            size = sizeInBytes
        });
        if (handle == IntPtr.Zero)
            throw Failure("Creating the SDL_GPU mesh buffer failed");
        try
        {
            return new SDL3GpuBuffer(device, handle, workQueue, usage, sizeInBytes);
        }
        catch
        {
            SDL3.SDL_ReleaseGPUBuffer(device, handle);
            throw;
        }
    }

    public SDL3GpuBuffer ExpandBuffer(SDL3GpuBuffer source, uint newSizeInBytes, uint preserveSizeInBytes)
    {
        EnsureBuffer(source);
        if (newSizeInBytes <= source.SizeInBytes || newSizeInBytes == 0)
            throw new ArgumentOutOfRangeException(nameof(newSizeInBytes), "Expanded SDL_GPU buffers must be larger than their source.");
        if (preserveSizeInBytes > source.SizeInBytes || preserveSizeInBytes > newSizeInBytes)
            throw new ArgumentOutOfRangeException(nameof(preserveSizeInBytes));
        var expanded = CreateBuffer(newSizeInBytes, source.Usage);
        try
        {
            if (preserveSizeInBytes != 0)
            {
                var batch = EnsureUploads();
                batch.CopyBuffer(
                    new SDL3.SDL_GPUBufferLocation { buffer = source.Handle, offset = 0 },
                    new SDL3.SDL_GPUBufferLocation { buffer = expanded.Handle, offset = 0 },
                    preserveSizeInBytes);
                // The wrappers retire the old buffer immediately after this call. Submit the
                // copy first so its retirement fence is ordered after the copy on the GPU queue.
                SubmitUploads();
            }
            return expanded;
        }
        catch
        {
            expanded.Dispose();
            throw;
        }
    }

    public unsafe void UploadBuffer(SDL3GpuBuffer destination, uint offsetInBytes, ReadOnlySpan<byte> data)
    {
        EnsureBuffer(destination);
        if (data.IsEmpty)
            return;
        if (offsetInBytes > destination.SizeInBytes || (uint)data.Length > destination.SizeInBytes - offsetInBytes)
            throw new ArgumentOutOfRangeException(nameof(data), "SDL_GPU buffer upload exceeds its destination capacity.");
        var size = checked((uint)data.Length);
        var transfer = SDL3.SDL_CreateGPUTransferBuffer(device, new SDL3.SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL3.SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = size
        });
        if (transfer == IntPtr.Zero)
            throw Failure("Creating an SDL_GPU mesh staging buffer failed");
        var mapped = SDL3.SDL_MapGPUTransferBuffer(device, transfer, false);
        if (mapped == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw Failure("Mapping an SDL_GPU mesh staging buffer failed");
        }
        fixed (byte* source = data)
            Buffer.MemoryCopy(source, (void*)mapped, size, size);
        SDL3.SDL_UnmapGPUTransferBuffer(device, transfer);

        try
        {
            EnsureUploads().UploadBuffer(
                new SDL3.SDL_GPUTransferBufferLocation { transfer_buffer = transfer, offset = 0 },
                new SDL3.SDL_GPUBufferRegion { buffer = destination.Handle, offset = offsetInBytes, size = size });
            stagingBuffers.Add(transfer);
        }
        catch
        {
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw;
        }
    }

    public unsafe void UploadTexture(SDL3GpuTexture destination, uint mipLevel,
        uint x, uint y, uint width, uint height, ReadOnlySpan<byte> data,
        uint pixelsPerRow, uint rowsPerLayer, uint layer = 0)
    {
        ArgumentNullException.ThrowIfNull(destination);
        EnsureDevice();
        if (destination.Device != device)
            throw new ArgumentException("SDL_GPU texture belongs to another device.", nameof(destination));
        if (data.IsEmpty || width == 0 || height == 0 || pixelsPerRow < width || rowsPerLayer < height)
            throw new ArgumentOutOfRangeException(nameof(data), "SDL_GPU texture upload dimensions and source layout must be nonzero and large enough.");
        if (mipLevel >= destination.LevelCount)
            throw new ArgumentOutOfRangeException(nameof(mipLevel));
        var size = checked((uint)data.Length);
        var transfer = SDL3.SDL_CreateGPUTransferBuffer(device, new SDL3.SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL3.SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = size
        });
        if (transfer == IntPtr.Zero)
            throw Failure("Creating an SDL_GPU texture staging buffer failed");
        var mapped = SDL3.SDL_MapGPUTransferBuffer(device, transfer, false);
        if (mapped == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw Failure("Mapping an SDL_GPU texture staging buffer failed");
        }
        fixed (byte* source = data)
            Buffer.MemoryCopy(source, (void*)mapped, size, size);
        SDL3.SDL_UnmapGPUTransferBuffer(device, transfer);

        try
        {
            EnsureUploads().UploadTexture(
                new SDL3.SDL_GPUTextureTransferInfo
                {
                    transfer_buffer = transfer,
                    offset = 0,
                    pixels_per_row = pixelsPerRow,
                    rows_per_layer = rowsPerLayer
                },
                new SDL3.SDL_GPUTextureRegion
                {
                    texture = destination.Handle,
                    mip_level = mipLevel,
                    layer = layer,
                    x = x,
                    y = y,
                    z = 0,
                    w = width,
                    h = height,
                    d = 1
                });
            stagingBuffers.Add(transfer);
        }
        catch
        {
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw;
        }
    }

    /// <summary>Uploads immediate 16-bit indices and retires their GPU buffer with the owning frame.</summary>
    public IntPtr UploadImmediateIndices(ReadOnlySpan<ushort> indices, SDL3GpuFrame frame)
    {
        EnsureDevice();
        ArgumentNullException.ThrowIfNull(frame);
        if (indices.IsEmpty)
            throw new ArgumentException("Immediate SDL_GPU index data cannot be empty.", nameof(indices));
        var byteData = MemoryMarshal.AsBytes(indices);
        var temporary = CreateBuffer(checked((uint)byteData.Length),
            SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX);
        try
        {
            UploadBuffer(temporary, 0, byteData);
            SubmitUploads();
            var handle = temporary.Detach();
            var submittedDevice = device;
            try
            {
                frame.RetireAfterSubmit(() => SDL3.SDL_ReleaseGPUBuffer(submittedDevice, handle));
            }
            catch
            {
                workQueue.CompleteGpuWork();
                SDL3.SDL_ReleaseGPUBuffer(device, handle);
                throw;
            }
            return handle;
        }
        catch
        {
            temporary.Dispose();
            throw;
        }
    }

    /// <summary>Submits all recorded buffer copies and uploads, retaining staging memory until completion.</summary>
    public void SubmitUploads()
    {
        EnsureDevice();
        var batch = uploads;
        if (batch == null)
            return;
        uploads = null;
        try
        {
            batch.Submit();
        }
        catch
        {
            batch.Dispose();
            ReleaseStagingImmediately();
            throw;
        }
        batch.Dispose();
        var ownedTransfers = stagingBuffers.ToArray();
        stagingBuffers.Clear();
        if (ownedTransfers.Length > 0)
        {
            try
            {
                var submittedDevice = device;
                workQueue.AfterGpuWork(() => ReleaseStaging(submittedDevice, ownedTransfers));
            }
            catch
            {
                // Submission has already queued reads from these transfer buffers.
                // Keep them alive until device teardown if a retirement fence cannot be recorded.
                stagingBuffers.AddRange(ownedTransfers);
                throw;
            }
        }
    }

    public void Draw(SDL3GpuVertexBuffer vertexBuffer, PrimitiveTypes primitiveType,
        int baseVertex, int startIndex, int primitiveCount)
    {
        ArgumentNullException.ThrowIfNull(vertexBuffer);
        EnsureBuffer(vertexBuffer.Buffer);
        if (startIndex < 0 || primitiveCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(startIndex));
        (IndexedDraw ?? throw new InvalidOperationException("SDL_GPU indexed draw requires an active render-pass dispatcher."))
            (vertexBuffer, primitiveType, baseVertex, startIndex, primitiveCount);
    }

    public void Draw(SDL3GpuVertexBuffer vertexBuffer, PrimitiveTypes primitiveType,
        int startVertex, int primitiveCount)
    {
        ArgumentNullException.ThrowIfNull(vertexBuffer);
        EnsureBuffer(vertexBuffer.Buffer);
        if (startVertex < 0 || primitiveCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(startVertex));
        (DrawVertices ?? throw new InvalidOperationException("SDL_GPU vertex draw requires an active render-pass dispatcher."))
            (vertexBuffer, primitiveType, startVertex, primitiveCount);
    }

    public void DrawImmediateElements(SDL3GpuVertexBuffer vertexBuffer, PrimitiveTypes primitiveType,
        int baseVertex, ReadOnlySpan<ushort> indices)
    {
        ArgumentNullException.ThrowIfNull(vertexBuffer);
        EnsureBuffer(vertexBuffer.Buffer);
        var dispatcher = DrawImmediate ?? throw new InvalidOperationException("SDL_GPU immediate draw requires an active render-pass dispatcher.");
        dispatcher(vertexBuffer, primitiveType, baseVertex, indices.ToArray());
    }

    public void Dispose()
    {
        if (device == IntPtr.Zero)
            return;
        activeFrame = null;
        storageBindings.Clear();
        Exception? error = null;
        try { SubmitUploads(); }
        catch (Exception ex) { error = ex; }
        if (stagingBuffers.Count > 0)
        {
            try { workQueue.CompleteGpuWork(); }
            catch (Exception ex) { error = error == null ? ex : new AggregateException(error, ex); }
            ReleaseStagingImmediately();
        }
        device = IntPtr.Zero;
        if (error != null)
            throw error;
    }

    private SDL3GpuUploadBatch EnsureUploads() => uploads ??= new SDL3GpuUploadBatch(Device);

    private void EnsureBuffer(SDL3GpuBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        EnsureDevice();
        if (buffer.Device != device)
            throw new ArgumentException("SDL_GPU buffer belongs to another device.", nameof(buffer));
    }

    private void EnsureDevice() => ObjectDisposedException.ThrowIf(device == IntPtr.Zero, this);

    private void ReleaseStagingImmediately()
    {
        var owned = stagingBuffers.ToArray();
        stagingBuffers.Clear();
        ReleaseStaging(device, owned);
    }

    private static void ReleaseStaging(IntPtr device, IntPtr[] transfers)
    {
        foreach (var transfer in transfers)
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
    }

    private static InvalidOperationException Failure(string operation) =>
        new($"{operation}: {SDL3.SDL_GetError()}");
}
