using System;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Backends;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Applies engine draw state through SDL_GPU pipelines immediately before a mesh draw.</summary>
internal sealed class SDL3GpuDrawState
{
    private readonly SDL3GpuRenderPass pass;
    private readonly SDL3GpuFrame frame;
    private readonly SDL3GpuGraphicsPipelineCache pipelines;
    private readonly SDL3.SDL_GPUTextureFormat colorFormat;
    private readonly SDL3.SDL_GPUTextureFormat depthFormat;
    private readonly ISDL3GpuRenderTarget? target;
    private readonly bool defaultHasDepth;
    private readonly bool defaultHasStencil;
    private GraphicsState state;
    private bool hasState;
    private string? lastTraceShader;

    /// <summary>Supplies reflected texture and storage bindings for the selected shader.</summary>
    public Action<SDL3GpuShader, SDL3GpuRenderPass>? BindResources { get; set; }
    public SDL3GpuTextureSlots? TextureSlots { get; set; }
    public GraphicsState CurrentState => hasState
        ? state
        : throw new InvalidOperationException("SDL_GPU draw state has not been applied yet.");

    public void RecordDraw(uint vertices)
    {
        if (!SDL3GpuFrame.TraceDrawsEnabled)
            return;
        if (state.Shader is SDL3GpuShader shader)
            frame.RecordDraw(target == null ? "screen" : $"offscreen:{target.Width}x{target.Height}",
                shader.DebugName, shader.VertexHandle, shader.FragmentHandle, vertices);
    }

    public SDL3GpuDrawState(SDL3GpuRenderPass pass, SDL3GpuFrame frame,
        SDL3GpuGraphicsPipelineCache pipelines, SDL3.SDL_GPUTextureFormat colorFormat,
        ISDL3GpuRenderTarget? target = null, SDL3GpuTextureSlots? textureSlots = null,
        SDL3.SDL_GPUTextureFormat defaultDepthFormat = SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID,
        bool defaultHasStencil = false)
    {
        this.pass = pass ?? throw new ArgumentNullException(nameof(pass));
        this.frame = frame ?? throw new ArgumentNullException(nameof(frame));
        this.pipelines = pipelines ?? throw new ArgumentNullException(nameof(pipelines));
        this.target = target;
        if (textureSlots != null && textureSlots.Device != pipelines.Device)
            throw new ArgumentException("SDL_GPU texture slots and draw pipeline cache must use the same device.", nameof(textureSlots));
        TextureSlots = textureSlots;
        depthFormat = target?.GpuDepthFormat ?? defaultDepthFormat;
        defaultHasDepth = target?.HasDepth ??
                          defaultDepthFormat != SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID;
        this.defaultHasStencil = target?.HasStencil ?? defaultHasStencil;
        if (colorFormat == SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID &&
            (target == null || !target.HasDepth))
            throw new ArgumentOutOfRangeException(nameof(colorFormat), "A draw state requires a color or depth target.");
        this.colorFormat = colorFormat;
    }

    public void ApplyState(in GraphicsState requested)
    {
        if (!ReferenceEquals(requested.RenderTarget, target))
            throw new NotSupportedException("SDL_GPU draw state does not match the requested render target.");
        state = requested;
        hasState = true;
        if (SDL3GpuFrame.TraceDrawsEnabled)
        {
            var debugShader = state.Shader is SDL3GpuShader gpuShader ? gpuShader.DebugName : "<none>";
            if (!String.Equals(lastTraceShader, debugShader, StringComparison.Ordinal))
            {
                frame.RecordShaderSelection(target == null ? "screen" : $"offscreen:{target.Width}x{target.Height}", debugShader);
                lastTraceShader = debugShader;
            }
        }
        pass.ApplyDynamicState(in state);
    }

    public SDL3GpuDrawState RebindPass(SDL3GpuRenderPass replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        var rebound = new SDL3GpuDrawState(replacement, frame, pipelines, colorFormat,
            target, TextureSlots, depthFormat, defaultHasStencil)
        {
            BindResources = BindResources
        };
        if (hasState)
            rebound.ApplyState(in state);
        return rebound;
    }

    public void PrepareDraw(IVertexType vertexType, PrimitiveTypes primitiveType)
    {
        ArgumentNullException.ThrowIfNull(vertexType);
        ValidateTargetState();
        var shader = state.Shader as SDL3GpuShader
                     ?? throw new InvalidOperationException("SDL_GPU draw state requires an SDL_GPU shader.");
        var pipelineState = SDL3GpuPipelineState.FromGraphicsState(in state);
        var vertexLayout = SDL3GpuVertexInputLayout.From(vertexType);
        var pipeline = pipelines.GetOrCreate(shader.VertexHandle, shader.FragmentHandle,
            colorFormat, in pipelineState, vertexLayout, primitiveType, depthFormat,
            SDL3GpuMultisampleTarget.ToSampleCount(target?.SampleCount ?? 1));
        PrepareDraw(shader, pipeline);
    }

    public void PrepareDrawNoVertexBuffer(PrimitiveTypes primitiveType)
    {
        ValidateTargetState();
        var shader = state.Shader as SDL3GpuShader
                     ?? throw new InvalidOperationException("SDL_GPU draw state requires an SDL_GPU shader.");
        var pipelineState = SDL3GpuPipelineState.FromGraphicsState(in state);
        var pipeline = pipelines.GetOrCreate(shader.VertexHandle, shader.FragmentHandle,
            colorFormat, in pipelineState, vertexLayout: null, primitiveType, depthFormat,
            SDL3GpuMultisampleTarget.ToSampleCount(target?.SampleCount ?? 1));
        PrepareDraw(shader, pipeline);
    }

    private void ValidateTargetState()
    {
        if (!hasState)
            throw new InvalidOperationException("SDL_GPU draw state must be applied before drawing.");
        if ((state.DepthEnabled || state.DepthWrite) && !(target?.HasDepth ?? defaultHasDepth))
            throw new NotSupportedException("SDL_GPU draw state enables depth without an attached depth target.");
        if ((state.DepthEnabled || state.DepthWrite) && depthFormat == SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID)
            throw new NotSupportedException("SDL_GPU draw state enables depth without a compatible depth format.");
        if (state.StencilEnabled && !(target?.HasStencil ?? defaultHasStencil))
            throw new NotSupportedException("SDL_GPU draw state enables stencil without an attached stencil target.");
    }

    private void PrepareDraw(SDL3GpuShader shader, SDL3GpuGraphicsPipeline pipeline)
    {
        pass.BindPipeline(pipeline.Handle);
        shader.PushUniforms(frame.CommandBuffer);

        if (HasReflectedSamplers(shader))
        {
            var slots = TextureSlots
                        ?? throw new InvalidOperationException("SDL_GPU shader samplers have no active engine texture-slot resolver.");
            slots.Bind(shader, pass);
        }

        if (HasReflectedNonSamplerResources(shader))
        {
            var bind = BindResources
                       ?? throw new InvalidOperationException("SDL_GPU shader resources have no active draw-state binder.");
            bind(shader, pass);
        }
    }

    private static bool HasReflectedSamplers(SDL3GpuShader shader) =>
        shader.VertexStage.Samplers > 0 || shader.FragmentStage.Samplers > 0;

    private static bool HasReflectedNonSamplerResources(SDL3GpuShader shader) =>
        shader.VertexStage.StorageBuffers > 0 || shader.VertexStage.StorageTextures > 0 ||
        shader.FragmentStage.StorageBuffers > 0 || shader.FragmentStage.StorageTextures > 0;
}
