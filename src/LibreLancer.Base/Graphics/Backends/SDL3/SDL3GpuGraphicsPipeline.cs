using System;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Creates an immutable SDL_GPU graphics pipeline and retires it after submitted uses complete.</summary>
internal sealed class SDL3GpuGraphicsPipeline : IDisposable
{
    private static readonly bool forceNoCulling = string.Equals(
        Environment.GetEnvironmentVariable("LANCER_SDL_GPU_CULLING"), "none",
        StringComparison.OrdinalIgnoreCase);
    private readonly SDL3GpuOwnedResource resource;

    public IntPtr Handle => resource.Handle;

    private SDL3GpuGraphicsPipeline(SDL3GpuOwnedResource resource) => this.resource = resource;

    public static unsafe SDL3GpuGraphicsPipeline Create(IntPtr device, IntPtr vertexShader,
        IntPtr fragmentShader, SDL3GpuWorkQueue workQueue, SDL3.SDL_GPUTextureFormat colorFormat,
        bool depthTest, SDL3GpuVertexInputLayout? vertexLayout = null, bool alphaBlend = false)
    {
        var state = SDL3GpuPipelineState.Diagnostic(depthTest, alphaBlend);
        return Create(device, vertexShader, fragmentShader, workQueue, colorFormat, in state, vertexLayout,
            depthFormat: depthTest ? SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT : SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID);
    }

    public static unsafe SDL3GpuGraphicsPipeline Create(IntPtr device, IntPtr vertexShader,
        IntPtr fragmentShader, SDL3GpuWorkQueue workQueue, SDL3.SDL_GPUTextureFormat colorFormat,
        in SDL3GpuPipelineState pipelineState, SDL3GpuVertexInputLayout? vertexLayout = null,
        PrimitiveTypes primitiveType = PrimitiveTypes.TriangleList,
        SDL3.SDL_GPUTextureFormat depthFormat = SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID,
        SDL3.SDL_GPUSampleCount sampleCount = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        if (vertexShader == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU vertex shader handle is null.", nameof(vertexShader));
        if (fragmentShader == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU fragment shader handle is null.", nameof(fragmentShader));
        ArgumentNullException.ThrowIfNull(workQueue);
        var hasColorTarget = colorFormat != SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID;
        var hasDepthTarget = depthFormat != SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID;
        if (!hasColorTarget && !hasDepthTarget)
            throw new ArgumentException("SDL_GPU pipelines require a color or depth/stencil target.");
        var usesDepth = pipelineState.DepthTest || pipelineState.DepthWrite;
        if ((usesDepth || pipelineState.StencilTest) && !hasDepthTarget)
            throw new ArgumentOutOfRangeException(nameof(depthFormat), "Depth/stencil-enabled pipelines require a compatible attachment format.");

        var layout = vertexLayout ?? DefaultProbeVertexLayout();
        if (layout.Stride == 0 || layout.Attributes == null)
            throw new ArgumentException("SDL_GPU pipelines require a valid vertex input layout.", nameof(vertexLayout));

        var vertexBuffer = new SDL3.SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = layout.Stride,
            input_rate = SDL3.SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX,
            instance_step_rate = 0
        };
        var colorTarget = new SDL3.SDL_GPUColorTargetDescription
        {
            format = colorFormat,
            blend_state = pipelineState.Blend
        };
        SDL3.SDL_GPUColorTargetDescription* colorTargetPointer = hasColorTarget ? &colorTarget : null;
        fixed (SDL3.SDL_GPUVertexAttribute* attributes = layout.Attributes)
        {
            var info = new SDL3.SDL_GPUGraphicsPipelineCreateInfo
            {
                vertex_shader = vertexShader,
                fragment_shader = fragmentShader,
                vertex_input_state = new SDL3.SDL_GPUVertexInputState
                {
                    vertex_buffer_descriptions = &vertexBuffer,
                    num_vertex_buffers = 1,
                    vertex_attributes = attributes,
                    num_vertex_attributes = (uint)layout.Attributes.Length
                },
                primitive_type = ToSdlPrimitiveType(primitiveType),
                rasterizer_state = new SDL3.SDL_GPURasterizerState
                {
                    fill_mode = pipelineState.FillMode,
                    cull_mode = forceNoCulling
                        ? SDL3.SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE
                        : pipelineState.CullMode,
                    front_face = SDL3.SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
                    enable_depth_clip = true,
                    depth_bias_constant_factor = pipelineState.DepthBiasConstant,
                    depth_bias_slope_factor = pipelineState.DepthBiasSlope,
                    enable_depth_bias = pipelineState.DepthBias
                },
                multisample_state = new SDL3.SDL_GPUMultisampleState
                {
                    sample_count = sampleCount
                },
                depth_stencil_state = pipelineState.DepthTest || pipelineState.DepthWrite || pipelineState.StencilTest ? new SDL3.SDL_GPUDepthStencilState
                {
                    compare_op = pipelineState.DepthCompare,
                    front_stencil_state = ToSdlStencilState(pipelineState.Stencil),
                    back_stencil_state = ToSdlStencilState(pipelineState.Stencil),
                    compare_mask = pipelineState.StencilCompareMask,
                    write_mask = pipelineState.StencilWriteMask,
                    enable_depth_test = pipelineState.DepthTest,
                    enable_depth_write = pipelineState.DepthWrite,
                    enable_stencil_test = pipelineState.StencilTest
                } : default,
                target_info = new SDL3.SDL_GPUGraphicsPipelineTargetInfo
                {
                    color_target_descriptions = colorTargetPointer,
                    num_color_targets = hasColorTarget ? 1u : 0u,
                    depth_stencil_format = depthFormat,
                    has_depth_stencil_target = hasDepthTarget
                }
            };
            var handle = SDL3.SDL_CreateGPUGraphicsPipeline(device, info);
            if (handle == IntPtr.Zero)
                throw new InvalidOperationException($"Creating the SDL_GPU graphics pipeline failed: {SDL3.SDL_GetError()}");
            try
            {
                return new SDL3GpuGraphicsPipeline(new SDL3GpuOwnedResource(device, handle,
                    workQueue, SDL3.SDL_ReleaseGPUGraphicsPipeline));
            }
            catch
            {
                SDL3.SDL_ReleaseGPUGraphicsPipeline(device, handle);
                throw;
            }
        }
    }

    private static SDL3.SDL_GPUStencilOpState ToSdlStencilState(StencilTest state) => new()
    {
        compare_op = state.Function switch
        {
            StencilFunction.Never => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_NEVER,
            StencilFunction.Less => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS,
            StencilFunction.LessEqual => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS_OR_EQUAL,
            StencilFunction.Greater => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_GREATER,
            StencilFunction.GreaterEqual => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_GREATER_OR_EQUAL,
            StencilFunction.Equal => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_EQUAL,
            StencilFunction.NotEqual => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_NOT_EQUAL,
            StencilFunction.Always => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_ALWAYS,
            var value => throw new ArgumentOutOfRangeException(nameof(state), value, "Unsupported stencil comparison")
        },
        fail_op = ToSdlStencilOperation(state.Fail),
        depth_fail_op = ToSdlStencilOperation(state.DepthFail),
        pass_op = ToSdlStencilOperation(state.Pass)
    };

    private static SDL3.SDL_GPUStencilOp ToSdlStencilOperation(StencilOperation operation) => operation switch
    {
        StencilOperation.Keep => SDL3.SDL_GPUStencilOp.SDL_GPU_STENCILOP_KEEP,
        StencilOperation.Zero => SDL3.SDL_GPUStencilOp.SDL_GPU_STENCILOP_ZERO,
        StencilOperation.Replace => SDL3.SDL_GPUStencilOp.SDL_GPU_STENCILOP_REPLACE,
        StencilOperation.Incr => SDL3.SDL_GPUStencilOp.SDL_GPU_STENCILOP_INCREMENT_AND_CLAMP,
        StencilOperation.IncrWrap => SDL3.SDL_GPUStencilOp.SDL_GPU_STENCILOP_INCREMENT_AND_WRAP,
        StencilOperation.Decr => SDL3.SDL_GPUStencilOp.SDL_GPU_STENCILOP_DECREMENT_AND_CLAMP,
        StencilOperation.DecrWrap => SDL3.SDL_GPUStencilOp.SDL_GPU_STENCILOP_DECREMENT_AND_WRAP,
        StencilOperation.Invert => SDL3.SDL_GPUStencilOp.SDL_GPU_STENCILOP_INVERT,
        var value => throw new ArgumentOutOfRangeException(nameof(operation), value, "Unsupported stencil operation")
    };

    private static SDL3.SDL_GPUPrimitiveType ToSdlPrimitiveType(PrimitiveTypes primitiveType) => primitiveType switch
    {
        PrimitiveTypes.TriangleList => SDL3.SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
        PrimitiveTypes.TriangleStrip => SDL3.SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLESTRIP,
        PrimitiveTypes.LineList => SDL3.SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_LINELIST,
        PrimitiveTypes.LineStrip => SDL3.SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_LINESTRIP,
        PrimitiveTypes.Points => SDL3.SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_POINTLIST,
        var value => throw new ArgumentOutOfRangeException(nameof(primitiveType), value, "Unsupported primitive type")
    };

    public void Dispose() => resource.Dispose();

    private static SDL3GpuVertexInputLayout DefaultProbeVertexLayout() => new(8 * sizeof(float),
    [
        new SDL3.SDL_GPUVertexAttribute
        {
            location = 0,
            buffer_slot = 0,
            format = SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
            offset = 0
        },
        new SDL3.SDL_GPUVertexAttribute
        {
            location = 1,
            buffer_slot = 0,
            format = SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
            offset = 3 * sizeof(float)
        },
        new SDL3.SDL_GPUVertexAttribute
        {
            location = 2,
            buffer_slot = 0,
            format = SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2,
            offset = 6 * sizeof(float)
        }
    ]);
}

/// <summary>Immutable raster state translated from the renderer's OpenGL-style state model.</summary>
internal readonly record struct SDL3GpuPipelineState(
    bool DepthTest,
    bool DepthWrite,
    bool StencilTest,
    StencilTest Stencil,
    byte StencilCompareMask,
    byte StencilWriteMask,
    SDL3.SDL_GPUCompareOp DepthCompare,
    SDL3.SDL_GPUCullMode CullMode,
    SDL3.SDL_GPUFillMode FillMode,
    bool DepthBias,
    float DepthBiasSlope,
    float DepthBiasConstant,
    SDL3.SDL_GPUColorTargetBlendState Blend)
{
    public static SDL3GpuPipelineState Diagnostic(bool depthTest, bool alphaBlend)
    {
        var state = new GraphicsState
        {
            DepthEnabled = depthTest,
            DepthWrite = depthTest,
            DepthFunction = (int)DepthFunction.Less,
            BlendMode = alphaBlend ? BlendMode.Normal : BlendMode.Opaque,
            BlendEnabled = alphaBlend,
            ColorWrite = true,
            CullEnabled = false
        };
        return FromGraphicsState(in state);
    }

    public static SDL3GpuPipelineState FromGraphicsState(in GraphicsState state)
    {
        BlendMode.Validate(state.BlendMode);
        if (state.StencilEnabled && (state.Stencil.Reference < byte.MinValue || state.Stencil.Reference > byte.MaxValue))
            throw new ArgumentOutOfRangeException(nameof(state), "SDL_GPU stencil references must fit the supported 8-bit stencil value.");
        var (source, destination) = BlendMode.Deconstruct(state.BlendMode);
        var blendEnabled = state.BlendEnabled && state.BlendMode != BlendMode.Opaque;
        var blend = new SDL3.SDL_GPUColorTargetBlendState
        {
            src_color_blendfactor = blendEnabled
                ? ToSdlBlendFactor(source)
                : SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
            dst_color_blendfactor = blendEnabled
                ? ToSdlBlendFactor(destination)
                : SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ZERO,
            color_blend_op = SDL3.SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
            // GLRenderContext uses ONE / ONE_MINUS_SRC_ALPHA for the alpha channel.
            src_alpha_blendfactor = SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
            dst_alpha_blendfactor = SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
            alpha_blend_op = SDL3.SDL_GPUBlendOp.SDL_GPU_BLENDOP_ADD,
            color_write_mask = state.ColorWrite
                ? SDL3.SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_R |
                  SDL3.SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_G |
                  SDL3.SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_B |
                  SDL3.SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_A
                : 0,
            enable_blend = blendEnabled,
            enable_color_write_mask = true
        };

        return new SDL3GpuPipelineState(
            state.DepthEnabled,
            state.DepthWrite,
            state.StencilEnabled,
            state.Stencil,
            unchecked((byte)state.Stencil.Mask),
            byte.MaxValue,
            (DepthFunction)state.DepthFunction switch
            {
                DepthFunction.Less => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS,
                DepthFunction.LessEqual => SDL3.SDL_GPUCompareOp.SDL_GPU_COMPAREOP_LESS_OR_EQUAL,
                var value => throw new ArgumentOutOfRangeException(nameof(state), value, "Unsupported depth function")
            },
            state.CullEnabled
                ? state.CullFaces switch
                {
                    CullFaces.Front => SDL3.SDL_GPUCullMode.SDL_GPU_CULLMODE_FRONT,
                    CullFaces.Back => SDL3.SDL_GPUCullMode.SDL_GPU_CULLMODE_BACK,
                    var value => throw new ArgumentOutOfRangeException(nameof(state), value, "Unsupported cull mode")
                }
                : SDL3.SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE,
            state.Wireframe ? SDL3.SDL_GPUFillMode.SDL_GPU_FILLMODE_LINE : SDL3.SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
            state.PolygonOffset != System.Numerics.Vector2.Zero,
            state.PolygonOffset.X,
            state.PolygonOffset.Y,
            blend);
    }

    private static SDL3.SDL_GPUBlendFactor ToSdlBlendFactor(BlendOp factor) => factor switch
    {
        BlendOp.Zero => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ZERO,
        BlendOp.One => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE,
        BlendOp.SrcColor => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_SRC_COLOR,
        BlendOp.InvSrcColor => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_COLOR,
        BlendOp.SrcAlpha => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_SRC_ALPHA,
        BlendOp.InvSrcAlpha => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
        BlendOp.DstAlpha => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_DST_ALPHA,
        BlendOp.InvDstAlpha => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_DST_ALPHA,
        BlendOp.DstColor => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_DST_COLOR,
        BlendOp.InvDstColor => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_ONE_MINUS_DST_COLOR,
        BlendOp.SrcAlphaSat => SDL3.SDL_GPUBlendFactor.SDL_GPU_BLENDFACTOR_SRC_ALPHA_SATURATE,
        _ => throw new ArgumentOutOfRangeException(nameof(factor), factor, "Unsupported blend factor")
    };
}
