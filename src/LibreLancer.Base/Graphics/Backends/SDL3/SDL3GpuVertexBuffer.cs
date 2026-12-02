using System;
using System.Runtime.InteropServices;
using LibreLancer;
using LibreLancer.Graphics.Backends;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Implements engine vertex-buffer updates, streaming, expansion and draw dispatch for SDL_GPU.</summary>
internal sealed class SDL3GpuVertexBuffer : IVertexBuffer
{
    private readonly ISDL3GpuBufferHost host;
    private readonly Type dataType;
    private readonly bool streaming;
    private readonly int stride;
    private SDL3GpuBuffer? buffer;
    private SDL3GpuElementBuffer? elements;
    private NativeBuffer? streamBuffer;

    public IVertexType VertexType { get; }
    public int VertexCount { get; private set; }
    public SDL3GpuBuffer Buffer => buffer ?? throw new ObjectDisposedException(nameof(SDL3GpuVertexBuffer));
    public SDL3GpuElementBuffer? Elements => elements;

    public SDL3GpuVertexBuffer(ISDL3GpuBufferHost host, Type type, int length, bool isStream = false)
        : this(host, CreateVertexType(type), type, length, isStream)
    {
    }

    public SDL3GpuVertexBuffer(ISDL3GpuBufferHost host, IVertexType type, int length, bool isStream = false)
        : this(host, type, type?.GetType() ?? throw new ArgumentNullException(nameof(type)), length, isStream)
    {
    }

    private SDL3GpuVertexBuffer(ISDL3GpuBufferHost host, IVertexType type, Type dataType,
        int length, bool isStream)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (host.Device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU buffer host has no device.", nameof(host));
        this.host = host;
        VertexType = type;
        this.dataType = dataType;
        this.streaming = isStream;
        var declaration = type.GetVertexDeclaration();
        if (declaration.Stride <= 0)
            throw new InvalidOperationException("SDL_GPU vertex declarations require a positive stride.");
        stride = declaration.Stride;
        VertexCount = length;
        var requestedSize = Math.Max(1u, checked((uint)(length * stride)));
        var created = host.CreateBuffer(requestedSize, SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX);
        if (created.Device != host.Device ||
            (created.Usage & SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX) == 0 ||
            created.SizeInBytes < requestedSize)
        {
            created.Dispose();
            throw new InvalidOperationException("SDL_GPU vertex buffer does not meet its host's device, usage and size requirements.");
        }
        buffer = created;
        if (streaming)
            streamBuffer = UnsafeHelpers.Allocate(checked(length * stride));
    }

    public void SetData<T>(ReadOnlySpan<T> data, int offset = 0) where T : unmanaged
    {
        if (typeof(T) != dataType && typeof(T) != typeof(byte))
            throw new ArgumentException("Vertex data must match the buffer's declared vertex type.", nameof(data));
        if (offset < 0)
            throw new ArgumentOutOfRangeException(nameof(offset));
        var bytes = MemoryMarshal.AsBytes(data);
        if (bytes.IsEmpty)
            return;
        var byteOffset = checked((uint)(offset * stride));
        if (byteOffset > Buffer.SizeInBytes || (uint)bytes.Length > Buffer.SizeInBytes - byteOffset)
            throw new ArgumentOutOfRangeException(nameof(data), "Vertex upload exceeds the SDL_GPU buffer capacity.");
        host.UploadBuffer(Buffer, byteOffset, bytes);
    }

    public void Expand(int newSize)
    {
        if (newSize < VertexCount)
            throw new InvalidOperationException("An SDL_GPU vertex buffer cannot be shrunk.");
        if (newSize == VertexCount)
            return;
        var source = Buffer;
        var expanded = host.ExpandBuffer(source, checked((uint)(newSize * stride)), source.SizeInBytes);
        if (ReferenceEquals(expanded, source))
            throw new InvalidOperationException("SDL_GPU vertex-buffer expansion must return a new buffer.");
        if (expanded.Device != source.Device ||
            (expanded.Usage & SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX) == 0 ||
            expanded.SizeInBytes < checked((uint)(newSize * stride)))
        {
            expanded.Dispose();
            throw new InvalidOperationException("Expanded SDL_GPU vertex buffer does not preserve its device, usage and capacity.");
        }
        buffer = expanded;
        VertexCount = newSize;
        source.Dispose();
    }

    public void Draw(PrimitiveTypes primitiveType, int baseVertex, int startIndex, int primitiveCount)
    {
        if (primitiveCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(primitiveCount));
        if (elements == null)
            throw new InvalidOperationException("Indexed SDL_GPU draw requires an element buffer.");
        RenderContext.Instance.Apply();
        host.Draw(this, primitiveType, baseVertex, startIndex, primitiveCount);
    }

    public void DrawImmediateElements(PrimitiveTypes primitiveType, int baseVertex,
        ReadOnlySpan<ushort> indices)
    {
        if (indices.IsEmpty)
            throw new ArgumentException("Immediate SDL_GPU index data cannot be empty.", nameof(indices));
        RenderContext.Instance.Apply();
        host.DrawImmediateElements(this, primitiveType, baseVertex, indices);
    }

    public IntPtr BeginStreaming()
    {
        ObjectDisposedException.ThrowIf(buffer == null, this);
        if (!streaming)
            throw new InvalidOperationException("Vertex buffer was not created for streaming.");
        return streamBuffer?.Handle ?? throw new ObjectDisposedException(nameof(SDL3GpuVertexBuffer));
    }

    public void EndStreaming(int count)
    {
        if (!streaming)
            throw new InvalidOperationException("Vertex buffer was not created for streaming.");
        if (count < 0 || count > VertexCount)
            throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0)
            return;
        unsafe
        {
            var bytes = new ReadOnlySpan<byte>((void*)BeginStreaming(), checked(count * stride));
            host.UploadBuffer(Buffer, 0, bytes);
        }
    }

    public void Draw(PrimitiveTypes primitiveType, int primitiveCount)
    {
        if (primitiveCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(primitiveCount));
        RenderContext.Instance.Apply();
        host.Draw(this, primitiveType, 0, primitiveCount);
    }

    public void Draw(PrimitiveTypes primitiveType, int start, int primitiveCount)
    {
        if (start < 0 || primitiveCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(start));
        RenderContext.Instance.Apply();
        host.Draw(this, primitiveType, start, primitiveCount);
    }

    public void SetElementBuffer(IElementBuffer elems)
    {
        var gpuElements = elems as SDL3GpuElementBuffer
                          ?? throw new ArgumentException("SDL_GPU vertex buffers require an SDL_GPU element buffer.", nameof(elems));
        if (!gpuElements.UsesDevice(Buffer.Device))
            throw new ArgumentException("SDL_GPU vertex and element buffers must use the same device.", nameof(elems));
        elements = gpuElements;
    }

    public void UnsetElementBuffer() => elements = null;

    public void Dispose()
    {
        streamBuffer?.Dispose();
        streamBuffer = null;
        var owned = buffer;
        buffer = null;
        owned?.Dispose();
        elements = null;
    }

    private static IVertexType CreateVertexType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        try
        {
            return Activator.CreateInstance(type) as IVertexType
                ?? throw new InvalidOperationException($"{type.FullName} is not a valid IVertexType.");
        }
        catch (Exception exception) when (exception is not InvalidOperationException)
        {
            throw new InvalidOperationException($"{type.FullName} is not a valid IVertexType.", exception);
        }
    }
}
