using System;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Routes mesh buffer draws to one active SDL_GPU render pass.</summary>
internal sealed class SDL3GpuPassDrawDispatcher : IDisposable
{
    private readonly SDL3GpuBufferHost host;
    private readonly SDL3GpuRenderPass pass;
    private readonly SDL3GpuFrame frame;
    private bool attached;
    private bool disposed;
    public SDL3GpuDrawState? DrawState { get; set; }

    public SDL3GpuPassDrawDispatcher(SDL3GpuBufferHost host, SDL3GpuRenderPass pass, SDL3GpuFrame frame)
    {
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        this.pass = pass ?? throw new ArgumentNullException(nameof(pass));
        this.frame = frame ?? throw new ArgumentNullException(nameof(frame));
    }

    public void Attach()
    {
        ObjectDisposedException.ThrowIf(attached || disposed, this);
        if (host.IndexedDraw != null || host.DrawVertices != null || host.DrawImmediate != null)
            throw new InvalidOperationException("An SDL_GPU draw dispatcher is already attached to this buffer host.");
        host.IndexedDraw = DrawIndexed;
        host.DrawVertices = DrawVertices;
        host.DrawImmediate = DrawImmediate;
        host.SetActiveFrame(frame);
        attached = true;
    }

    private void DrawIndexed(SDL3GpuVertexBuffer vertexBuffer, PrimitiveTypes primitiveType,
        int baseVertex, int startIndex, int primitiveCount)
    {
        var elements = vertexBuffer.Elements
                       ?? throw new InvalidOperationException("Indexed SDL_GPU draw requires an element buffer.");
        ValidateVertex(vertexBuffer);
        DrawState?.PrepareDraw(vertexBuffer.VertexType, primitiveType);
        Span<SDL3.SDL_GPUBufferBinding> vertex = stackalloc SDL3.SDL_GPUBufferBinding[1];
        vertex[0] = new SDL3.SDL_GPUBufferBinding { buffer = vertexBuffer.Buffer.Handle, offset = 0 };
        pass.BindVertexBuffers(0, vertex);
        pass.BindIndexBuffer(new SDL3.SDL_GPUBufferBinding { buffer = elements.Buffer.Handle, offset = 0 },
            SDL3.SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_16BIT);
        var vertices = checked((uint)GetArrayLength(primitiveType, primitiveCount));
        pass.DrawIndexed(vertices, 1, checked((uint)startIndex), baseVertex);
        DrawState?.RecordDraw(vertices);
    }

    private void DrawVertices(SDL3GpuVertexBuffer vertexBuffer, PrimitiveTypes primitiveType,
        int startVertex, int primitiveCount)
    {
        ValidateVertex(vertexBuffer);
        DrawState?.PrepareDraw(vertexBuffer.VertexType, primitiveType);
        Span<SDL3.SDL_GPUBufferBinding> vertex = stackalloc SDL3.SDL_GPUBufferBinding[1];
        vertex[0] = new SDL3.SDL_GPUBufferBinding { buffer = vertexBuffer.Buffer.Handle, offset = 0 };
        pass.BindVertexBuffers(0, vertex);
        var vertices = checked((uint)GetArrayLength(primitiveType, primitiveCount));
        pass.Draw(vertices, 1, checked((uint)startVertex));
        DrawState?.RecordDraw(vertices);
    }

    private void DrawImmediate(SDL3GpuVertexBuffer vertexBuffer, PrimitiveTypes primitiveType,
        int baseVertex, ReadOnlyMemory<ushort> indices)
    {
        ValidateVertex(vertexBuffer);
        DrawState?.PrepareDraw(vertexBuffer.VertexType, primitiveType);
        if (indices.IsEmpty)
            throw new ArgumentException("Immediate SDL_GPU index data cannot be empty.", nameof(indices));
        var indexBuffer = host.UploadImmediateIndices(indices.Span, frame);
        Span<SDL3.SDL_GPUBufferBinding> vertex = stackalloc SDL3.SDL_GPUBufferBinding[1];
        vertex[0] = new SDL3.SDL_GPUBufferBinding { buffer = vertexBuffer.Buffer.Handle, offset = 0 };
        pass.BindVertexBuffers(0, vertex);
        pass.BindIndexBuffer(new SDL3.SDL_GPUBufferBinding { buffer = indexBuffer, offset = 0 },
            SDL3.SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_16BIT);
        pass.DrawIndexed(checked((uint)indices.Length), 1, 0, baseVertex);
        DrawState?.RecordDraw(checked((uint)indices.Length));
    }

    public void DrawNoVertexBuffer(PrimitiveTypes primitiveType, int primitiveCount)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        (DrawState ?? throw new InvalidOperationException("SDL_GPU draw pass has no active renderer state."))
            .PrepareDrawNoVertexBuffer(primitiveType);
        var vertices = checked((uint)GetArrayLength(primitiveType, primitiveCount));
        pass.Draw(vertices, 1, 0);
        DrawState.RecordDraw(vertices);
    }

    private void ValidateVertex(SDL3GpuVertexBuffer vertexBuffer)
    {
        ArgumentNullException.ThrowIfNull(vertexBuffer);
        if (vertexBuffer.Buffer.Device != host.Device)
            throw new ArgumentException("SDL_GPU vertex buffer belongs to another device.", nameof(vertexBuffer));
    }

    private static int GetArrayLength(PrimitiveTypes type, int primitiveCount)
    {
        if (primitiveCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(primitiveCount));
        return type switch
        {
            PrimitiveTypes.LineList => checked(primitiveCount * 2),
            PrimitiveTypes.TriangleList => checked(primitiveCount * 3),
            PrimitiveTypes.TriangleStrip => checked(primitiveCount + 2),
            // Match the engine's existing IVertexBuffer/OpenGL contract, where the
            // LineStrip argument is already the number of submitted vertices.
            PrimitiveTypes.LineStrip => primitiveCount,
            PrimitiveTypes.Points => primitiveCount,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported SDL_GPU primitive type.")
        };
    }

    public void Dispose()
    {
        disposed = true;
        if (!attached)
            return;
        attached = false;
        host.IndexedDraw = null;
        host.DrawVertices = null;
        host.DrawImmediate = null;
        host.SetActiveFrame(null);
    }
}
