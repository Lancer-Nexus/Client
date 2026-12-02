using System;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Records and closes one SDL_GPU render pass while caching its dynamic bindings.</summary>
internal sealed class SDL3GpuRenderPass : IDisposable
{
    private IntPtr pass;
    private IntPtr boundPipeline;
    private bool hasViewport;
    private SDL3.SDL_GPUViewport viewport;
    private bool hasScissor;
    // Diagnostic only: LANCER_SDL_GPU_TRACE_SCISSOR=1 logs each SDL_GPU scissor state change.
    private static readonly bool ScissorTrace =
        Environment.GetEnvironmentVariable("LANCER_SDL_GPU_TRACE_SCISSOR") == "1";
    private SDL3.SDL_Rect scissor;
    private bool hasStencilReference;
    private byte stencilReference;

    public IntPtr Handle => pass != IntPtr.Zero
        ? pass
        : throw new ObjectDisposedException(nameof(SDL3GpuRenderPass));

    private SDL3GpuRenderPass(IntPtr pass) => this.pass = pass;

    public static SDL3GpuRenderPass Begin(IntPtr commandBuffer,
        Span<SDL3.SDL_GPUColorTargetInfo> colorTargets, uint colorTargetCount,
        IntPtr depthStencilTargetInfo = default)
    {
        if (commandBuffer == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU command buffer handle is null.", nameof(commandBuffer));
        if (colorTargetCount > colorTargets.Length)
            throw new ArgumentOutOfRangeException(nameof(colorTargetCount));
        var handle = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, colorTargetCount,
            depthStencilTargetInfo);
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException($"Beginning the SDL_GPU render pass failed: {SDL3.SDL_GetError()}");
        return new SDL3GpuRenderPass(handle);
    }

    public void BindPipeline(IntPtr pipeline)
    {
        if (pipeline == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU graphics pipeline handle is null.", nameof(pipeline));
        if (boundPipeline == pipeline)
            return;
        SDL3.SDL_BindGPUGraphicsPipeline(Handle, pipeline);
        boundPipeline = pipeline;
    }

    public void SetViewport(in SDL3.SDL_GPUViewport value)
    {
        if (!float.IsFinite(value.x) || !float.IsFinite(value.y) ||
            !float.IsFinite(value.w) || !float.IsFinite(value.h) ||
            !float.IsFinite(value.min_depth) || !float.IsFinite(value.max_depth) ||
            value.w <= 0 || value.h <= 0)
            throw new ArgumentOutOfRangeException(nameof(value), "SDL_GPU viewport values must be finite with positive dimensions.");
        if (hasViewport && SameViewport(viewport, value))
            return;
        SDL3.SDL_SetGPUViewport(Handle, value);
        viewport = value;
        hasViewport = true;
    }

    public void SetScissor(Rectangle rectangle)
    {
        if (rectangle.Width < 0 || rectangle.Height < 0)
            throw new ArgumentOutOfRangeException(nameof(rectangle), "SDL_GPU scissor dimensions cannot be negative.");
        var value = new SDL3.SDL_Rect
        {
            x = rectangle.X,
            y = rectangle.Y,
            w = rectangle.Width,
            h = rectangle.Height
        };
        if (hasScissor && SameRect(scissor, value))
            return;
        // SDL_GPU keeps the latest scissor rectangle active. Callers disable clipping by
        // supplying their full viewport rectangle, matching GLRenderContext's state model.
        if (ScissorTrace)
            Console.WriteLine($"SDLGPU_SCISSOR {value.x},{value.y},{value.w},{value.h}");
        SDL3.SDL_SetGPUScissor(Handle, value);
        scissor = value;
        hasScissor = true;
    }

    public void ApplyDynamicState(in GraphicsState state)
    {
        var current = state.Viewport;
        SetViewport(new SDL3.SDL_GPUViewport
        {
            x = current.X,
            y = current.Y,
            w = current.Width,
            h = current.Height,
            min_depth = state.DepthRange.X,
            max_depth = state.DepthRange.Y
        });
        SetScissor(state.ScissorEnabled ? state.ScissorRect : current);
        if (state.StencilEnabled)
        {
            if (state.Stencil.Reference < byte.MinValue || state.Stencil.Reference > byte.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(state), "SDL_GPU stencil references must fit the supported 8-bit stencil value.");
            SetStencilReference((byte)state.Stencil.Reference);
        }
    }

    private void SetStencilReference(byte value)
    {
        if (hasStencilReference && stencilReference == value)
            return;
        SDL3.SDL_SetGPUStencilReference(Handle, value);
        stencilReference = value;
        hasStencilReference = true;
    }

    public void BindVertexBuffers(uint firstSlot, Span<SDL3.SDL_GPUBufferBinding> bindings)
    {
        SDL3.SDL_BindGPUVertexBuffers(Handle, firstSlot, bindings, (uint)bindings.Length);
    }

    public void BindIndexBuffer(in SDL3.SDL_GPUBufferBinding binding,
        SDL3.SDL_GPUIndexElementSize elementSize) =>
        SDL3.SDL_BindGPUIndexBuffer(Handle, in binding, elementSize);

    public void BindVertexSamplers(uint firstSlot, Span<SDL3.SDL_GPUTextureSamplerBinding> bindings) =>
        SDL3.SDL_BindGPUVertexSamplers(Handle, firstSlot, bindings, (uint)bindings.Length);

    public void BindFragmentSamplers(uint firstSlot, Span<SDL3.SDL_GPUTextureSamplerBinding> bindings) =>
        SDL3.SDL_BindGPUFragmentSamplers(Handle, firstSlot, bindings, (uint)bindings.Length);

    public void BindVertexSampler(uint slot, in SDL3.SDL_GPUTextureSamplerBinding binding)
    {
        Span<SDL3.SDL_GPUTextureSamplerBinding> one = stackalloc SDL3.SDL_GPUTextureSamplerBinding[1];
        one[0] = binding;
        SDL3.SDL_BindGPUVertexSamplers(Handle, slot, one, 1);
    }

    public void BindFragmentSampler(uint slot, in SDL3.SDL_GPUTextureSamplerBinding binding)
    {
        Span<SDL3.SDL_GPUTextureSamplerBinding> one = stackalloc SDL3.SDL_GPUTextureSamplerBinding[1];
        one[0] = binding;
        SDL3.SDL_BindGPUFragmentSamplers(Handle, slot, one, 1);
    }

    public void BindVertexStorageBuffers(uint firstSlot, Span<IntPtr> buffers) =>
        SDL3.SDL_BindGPUVertexStorageBuffers(Handle, firstSlot, buffers, (uint)buffers.Length);

    public void BindFragmentStorageBuffers(uint firstSlot, Span<IntPtr> buffers) =>
        SDL3.SDL_BindGPUFragmentStorageBuffers(Handle, firstSlot, buffers, (uint)buffers.Length);

    public void BindVertexStorageBuffer(uint slot, IntPtr buffer)
    {
        Span<IntPtr> one = stackalloc IntPtr[1];
        one[0] = buffer;
        SDL3.SDL_BindGPUVertexStorageBuffers(Handle, slot, one, 1);
    }

    public void BindFragmentStorageBuffer(uint slot, IntPtr buffer)
    {
        Span<IntPtr> one = stackalloc IntPtr[1];
        one[0] = buffer;
        SDL3.SDL_BindGPUFragmentStorageBuffers(Handle, slot, one, 1);
    }

    public void BindVertexStorageTextures(uint firstSlot, Span<IntPtr> textures) =>
        SDL3.SDL_BindGPUVertexStorageTextures(Handle, firstSlot, textures, (uint)textures.Length);

    public void BindFragmentStorageTextures(uint firstSlot, Span<IntPtr> textures) =>
        SDL3.SDL_BindGPUFragmentStorageTextures(Handle, firstSlot, textures, (uint)textures.Length);

    public void BindVertexStorageTexture(uint slot, IntPtr texture)
    {
        Span<IntPtr> one = stackalloc IntPtr[1];
        one[0] = texture;
        SDL3.SDL_BindGPUVertexStorageTextures(Handle, slot, one, 1);
    }

    public void BindFragmentStorageTexture(uint slot, IntPtr texture)
    {
        Span<IntPtr> one = stackalloc IntPtr[1];
        one[0] = texture;
        SDL3.SDL_BindGPUFragmentStorageTextures(Handle, slot, one, 1);
    }

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0, uint firstInstance = 0) =>
        SDL3.SDL_DrawGPUPrimitives(Handle, vertexCount, instanceCount, firstVertex, firstInstance);

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int vertexOffset = 0, uint firstInstance = 0) =>
        SDL3.SDL_DrawGPUIndexedPrimitives(Handle, indexCount, instanceCount, firstIndex,
            vertexOffset, firstInstance);

    public void Dispose()
    {
        var handle = pass;
        if (handle == IntPtr.Zero)
            return;
        pass = IntPtr.Zero;
        SDL3.SDL_EndGPURenderPass(handle);
    }

    private static bool SameViewport(in SDL3.SDL_GPUViewport left, in SDL3.SDL_GPUViewport right) =>
        left.x == right.x && left.y == right.y && left.w == right.w && left.h == right.h &&
        left.min_depth == right.min_depth && left.max_depth == right.max_depth;

    private static bool SameRect(in SDL3.SDL_Rect left, in SDL3.SDL_Rect right) =>
        left.x == right.x && left.y == right.y && left.w == right.w && left.h == right.h;
}
