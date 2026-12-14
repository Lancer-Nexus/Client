using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Backends.SDL3Gpu;
using LibreLancer.Graphics.Vertices;
using LibreLancer;

namespace LibreLancer.Platforms;

/// <summary>
/// SDL_GPU device, swapchain, resource and draw probe. It exercises embedded
/// production Freelancer PBR variants with synthetic or real VMesh geometry;
/// an optional real MAT diffuse DDS can be uploaded and sampled, but the full
/// game-renderer integration remains a separate task.
/// </summary>
public static class SDL3GpuSmoke
{
    private const string ShaderBundleResource = "SDLGPUSmoke.bin";
    private const string CopyShaderBundleResource = "SDLGPUCopy.bin";

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct ShadowSmokeParameters
    {
        public Matrix4x4 ViewProjection;
        public Matrix4x4 FarViewProjection;
        public Vector4 Values;
        public Vector4 CameraAndSplit;
    }

    internal static float[] RequireCoverageTriangle(float[]? triangle)
    {
        if (triangle is not { Length: >= 6 })
            throw new ArgumentException("The SDL_GPU geometry coverage triangle must contain three 2D vertices.",
                nameof(triangle));
        return triangle;
    }

    public static int AuditProductionShaderBundles()
    {
        try
        {
            var assembly = Assembly.Load("LibreLancer");
            var shaderCatalog = assembly.GetType("LibreLancer.Shaders.AllShaders", throwOnError: true)!;
            var bundles = shaderCatalog.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.FieldType == typeof(ShaderBundle))
                .OrderBy(field => field.Name, StringComparer.Ordinal)
                .ToArray();
            if (bundles.Length == 0)
                throw new InvalidDataException("The built-in shader catalog contains no shader bundles.");

            var totalVariants = 0;
            var totalEmptyVariants = 0;
            var totalMappedVariants = 0;
            var totalUniformBlockMetadataVariants = 0;
            var totalLegacyVariants = 0;
            foreach (var field in bundles)
            {
                var resourceName = field.Name + ".bin";
                using var stream = assembly.GetManifestResourceStream(resourceName)
                                   ?? throw new FileNotFoundException($"Missing embedded production shader bundle {resourceName}.");
                var bundle = BytecodesBundle.FromStream(stream);
                var variants = 0;
                var emptyVariants = 0;
                var mappedVariants = 0;
                var uniformBlockMetadataVariants = 0;
                var legacyVariants = 0;
                for (var index = 0; index < bundle.ShaderCount; index++)
                {
                    var shader = bundle.GetShader(index);
                    if (shader.Length == 5 && shader.SequenceEqual("NULL\0"u8))
                    {
                        emptyVariants++;
                        continue;
                    }

                    var version = ShaderBytecodes.GetVersion(shader);
                    var program = SDL3GpuShaderProgramReader.Parse(shader);
                    try
                    {
                        _ = SDL3GpuUniformBindingMap.Create(program.Vertex,
                            SDL3GpuUniformBindingMap.VertexUniformSet);
                        _ = SDL3GpuUniformBindingMap.Create(program.Fragment,
                            SDL3GpuUniformBindingMap.FragmentUniformSet);
                    }
                    catch (Exception exception)
                    {
                        throw new InvalidDataException(
                            $"SDL_GPU shader {field.Name} feature mask 0x{bundle.GetFeatures(index):X8} has an unsupported uniform map.",
                            exception);
                    }
                    variants++;
                    if (version >= 2)
                        mappedVariants++;
                    else
                        legacyVariants++;
                    if (version >= 3)
                        uniformBlockMetadataVariants++;
                }

                totalVariants += variants;
                totalEmptyVariants += emptyVariants;
                totalMappedVariants += mappedVariants;
                totalUniformBlockMetadataVariants += uniformBlockMetadataVariants;
                totalLegacyVariants += legacyVariants;
                Console.WriteLine($"{field.Name}: {variants} parsed, {mappedVariants} with SDL_GPU maps, " +
                                  $"{uniformBlockMetadataVariants} with uniform-block metadata, " +
                                  $"{legacyVariants} legacy, {emptyVariants} empty feature entries.");
            }

            Console.WriteLine($"SDL_GPU production shader audit passed: {bundles.Length} bundles, " +
                              $"{totalVariants} parsed variants, {totalMappedVariants} mapped, " +
                              $"{totalUniformBlockMetadataVariants} with uniform-block metadata, " +
                              $"{totalLegacyVariants} legacy, {totalEmptyVariants} empty entries.");
            return totalVariants == 0 ? 1 : 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SDL_GPU production shader audit failed: {exception}");
            return 1;
        }
    }

    public static unsafe int CompileProductionShaderBundles()
    {
        if (!SDL3.Supported)
        {
            Console.Error.WriteLine("SDL_GPU shader compile audit requires SDL3.");
            return 2;
        }

        if (!SDL3.SDL_Init(SDL3.SDL_InitFlags.SDL_INIT_VIDEO))
        {
            Console.Error.WriteLine($"SDL video initialization failed: {SDL3.SDL_GetError()}");
            return 1;
        }

        IntPtr window = IntPtr.Zero;
        SDL3GpuDeviceOwner? gpu = null;
        try
        {
            window = SDL3.SDL_CreateWindow("Lancer Nexus SDL_GPU shader audit", 64, 64,
                SDL3.SDL_WindowFlags.SDL_WINDOW_HIDDEN);
            if (window == IntPtr.Zero)
                throw Failure("Audit window creation failed");

            var shaderFormats = SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV |
                                SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_DXIL |
                                SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_MSL;
            gpu = SDL3GpuDeviceOwner.Create(shaderFormats);
            var device = gpu.Handle;
            if ((SDL3.SDL_GetGPUShaderFormats(device) & SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV) == 0)
                throw new NotSupportedException("The selected SDL_GPU driver does not support production SPIR-V shaders.");
            Console.WriteLine($"SDL_GPU shader audit driver: {gpu.Driver}");
            var assembly = Assembly.Load("LibreLancer");
            var shaderCatalog = assembly.GetType("LibreLancer.Shaders.AllShaders", throwOnError: true)!;
            var bundles = shaderCatalog.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.FieldType == typeof(ShaderBundle))
                .OrderBy(field => field.Name, StringComparer.Ordinal)
                .ToArray();
            if (bundles.Length == 0)
                throw new InvalidDataException("The built-in shader catalog contains no shader bundles.");

            var totalVariants = 0;
            var totalStages = 0;
            foreach (var field in bundles)
            {
                var resourceName = field.Name + ".bin";
                using var stream = assembly.GetManifestResourceStream(resourceName)
                                   ?? throw new FileNotFoundException($"Missing embedded production shader bundle {resourceName}.");
                var bundle = BytecodesBundle.FromStream(stream);
                var compiledStages = 0;
                for (var index = 0; index < bundle.ShaderCount; index++)
                {
                    var shaderBytes = bundle.GetShader(index);
                    if (shaderBytes.Length == 5 && shaderBytes.SequenceEqual("NULL\0"u8))
                        continue;

                    var features = bundle.GetFeatures(index);
                    IntPtr vertexShader = IntPtr.Zero;
                    IntPtr fragmentShader = IntPtr.Zero;
                    try
                    {
                        var program = SDL3GpuShaderProgramReader.Parse(shaderBytes);
                        vertexShader = CreateSpirvShader(device, program.Vertex,
                            SDL3.SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX);
                        fragmentShader = CreateSpirvShader(device, program.Fragment,
                            SDL3.SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT);
                        compiledStages += 2;
                        totalStages += 2;
                        totalVariants++;
                    }
                    catch (Exception exception)
                    {
                        throw new InvalidOperationException(
                            $"SDL_GPU rejected production shader {field.Name}, feature mask 0x{features:X8}.", exception);
                    }
                    finally
                    {
                        if (fragmentShader != IntPtr.Zero)
                            SDL3.SDL_ReleaseGPUShader(device, fragmentShader);
                        if (vertexShader != IntPtr.Zero)
                            SDL3.SDL_ReleaseGPUShader(device, vertexShader);
                    }
                }

                Console.WriteLine($"{field.Name}: {compiledStages} production shader stages compiled.");
            }

            Console.WriteLine($"SDL_GPU production shader compile audit passed: {bundles.Length} bundles, " +
                              $"{totalVariants} variants, {totalStages} shader stages.");
            return totalStages == 0 ? 1 : 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SDL_GPU production shader compile audit failed: {exception}");
            return 1;
        }
        finally
        {
            gpu?.Dispose();
            if (window != IntPtr.Zero)
                SDL3.SDL_DestroyWindow(window);
            SDL3.SDL_Quit();
        }
    }

    public static unsafe int AuditProductionGraphicsPipelines(
        Func<string, VertexDeclaration?>? productionLayoutResolver = null)
    {
        if (!SDL3.Supported)
        {
            Console.Error.WriteLine("SDL_GPU production pipeline audit requires SDL3.");
            return 2;
        }

        if (!SDL3.SDL_Init(SDL3.SDL_InitFlags.SDL_INIT_VIDEO))
        {
            Console.Error.WriteLine($"SDL video initialization failed: {SDL3.SDL_GetError()}");
            return 1;
        }

        IntPtr window = IntPtr.Zero;
        SDL3GpuDeviceOwner? gpu = null;
        try
        {
            window = SDL3.SDL_CreateWindow("Lancer Nexus SDL_GPU pipeline audit", 64, 64,
                SDL3.SDL_WindowFlags.SDL_WINDOW_HIDDEN);
            if (window == IntPtr.Zero)
                throw Failure("Audit window creation failed");

            var shaderFormats = SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV |
                                SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_DXIL |
                                SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_MSL;
            gpu = SDL3GpuDeviceOwner.Create(shaderFormats);
            var device = gpu.Handle;
            if ((SDL3.SDL_GetGPUShaderFormats(device) & SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV) == 0)
                throw new InvalidOperationException("The selected SDL_GPU driver does not support production SPIR-V shaders.");

            Console.WriteLine($"SDL_GPU production pipeline audit driver: {gpu.Driver}");
            var gameAssembly = Assembly.Load("LibreLancer");
            var shaderCatalog = gameAssembly.GetType("LibreLancer.Shaders.AllShaders", throwOnError: true)!;
            var gameBundles = shaderCatalog.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(field => field.FieldType == typeof(ShaderBundle))
                .OrderBy(field => field.Name, StringComparer.Ordinal)
                .Select(field => (Assembly: gameAssembly, Name: field.Name,
                    ResourceName: field.Name + ".bin", UseProductionLayout: true))
                .ToArray();
            var baseAssembly = Assembly.Load("LibreLancer.Base");
            var baseBundles = baseAssembly.GetManifestResourceNames()
                .Where(name => name.EndsWith(".bin", StringComparison.Ordinal))
                .OrderBy(name => name, StringComparer.Ordinal)
                .Select(name => (Assembly: baseAssembly,
                    Name: Path.GetFileNameWithoutExtension(name), ResourceName: name,
                    UseProductionLayout: false))
                .ToArray();
            if (gameBundles.Length == 0 || baseBundles.Length == 0)
                throw new InvalidDataException("The built-in game or base shader bundle set is empty.");
            var bundles = gameBundles.Concat(baseBundles).ToArray();

            var totalVariants = 0;
            var totalSeparateImages = 0;
            var totalSeparateSamplers = 0;
            foreach (var item in bundles)
            {
                using var stream = item.Assembly.GetManifestResourceStream(item.ResourceName)
                                   ?? throw new FileNotFoundException($"Missing embedded production shader bundle {item.ResourceName}.");
                var bundle = BytecodesBundle.FromStream(stream);
                var pipelinesCreated = 0;
                var separateImageCount = 0;
                var separateSamplerCount = 0;
                for (var index = 0; index < bundle.ShaderCount; index++)
                {
                    var shaderBytes = bundle.GetShader(index);
                    if (shaderBytes.Length == 5 && shaderBytes.SequenceEqual("NULL\0"u8))
                        continue;

                    var features = bundle.GetFeatures(index);
                    IntPtr vertexShader = IntPtr.Zero;
                    IntPtr fragmentShader = IntPtr.Zero;
                    IntPtr pipeline = IntPtr.Zero;
                    try
                    {
                        var program = SDL3GpuShaderProgramReader.Parse(shaderBytes);
                        var separateImages = program.Vertex.BindingRemaps.Concat(program.Fragment.BindingRemaps)
                            .Count(binding => binding.Kind == SDL3GpuResourceKind.SeparateImage);
                        var separateSamplers = program.Vertex.BindingRemaps.Concat(program.Fragment.BindingRemaps)
                            .Count(binding => binding.Kind == SDL3GpuResourceKind.SeparateSampler);
                        separateImageCount += separateImages;
                        separateSamplerCount += separateSamplers;
                        var reflectedAttributes = ReflectVertexAttributes(program.Vertex.Code,
                            out var reflectedStride);
                        var actualLayout = item.UseProductionLayout
                            ? GetProductionVertexInputLayout(item.Name, productionLayoutResolver)
                            : null;
                        var attributes = actualLayout?.Attributes ?? reflectedAttributes;
                        var vertexStride = actualLayout?.Stride ?? reflectedStride;
                        vertexShader = CreateSpirvShader(device, program.Vertex,
                            SDL3.SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX);
                        fragmentShader = CreateSpirvShader(device, program.Fragment,
                            SDL3.SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT);
                        pipeline = CreateProductionAuditPipeline(device, vertexShader, fragmentShader,
                            attributes, vertexStride);
                        pipelinesCreated++;
                        totalVariants++;
                    }
                    catch (Exception exception)
                    {
                        throw new InvalidOperationException(
                            $"SDL_GPU rejected production pipeline {item.Name}, feature mask 0x{features:X8}.", exception);
                    }
                    finally
                    {
                        if (pipeline != IntPtr.Zero)
                            SDL3.SDL_ReleaseGPUGraphicsPipeline(device, pipeline);
                        if (fragmentShader != IntPtr.Zero)
                            SDL3.SDL_ReleaseGPUShader(device, fragmentShader);
                        if (vertexShader != IntPtr.Zero)
                            SDL3.SDL_ReleaseGPUShader(device, vertexShader);
                    }
                }

                totalSeparateImages += separateImageCount;
                totalSeparateSamplers += separateSamplerCount;
                Console.WriteLine($"{item.Name}: {pipelinesCreated} production pipelines created; " +
                                  $"separate image descriptors={separateImageCount}, " +
                                  $"separate sampler descriptors={separateSamplerCount}.");
            }

            Console.WriteLine($"SDL_GPU production pipeline audit passed: {gameBundles.Length} game bundles, " +
                              $"{baseBundles.Length} base bundles, {totalVariants} pipelines created and released; " +
                              $"separate image descriptors={totalSeparateImages}, " +
                              $"separate sampler descriptors={totalSeparateSamplers}.");
            return totalVariants == 0 ? 1 : 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"SDL_GPU production pipeline audit failed: {exception}");
            return 1;
        }
        finally
        {
            try
            {
                gpu?.Dispose();
            }
            finally
            {
                try
                {
                    if (window != IntPtr.Zero)
                        SDL3.SDL_DestroyWindow(window);
                }
                finally
                {
                    SDL3.SDL_Quit();
                }
            }
        }
    }

    private static SDL3GpuVertexInputLayout? GetProductionVertexInputLayout(string shaderBundle,
        Func<string, VertexDeclaration?>? productionLayoutResolver)
    {
        var declaration = productionLayoutResolver?.Invoke(shaderBundle);
        return declaration is null ? null : SDL3GpuVertexInputLayout.From(declaration);
    }

    private static SDL3.SDL_GPUVertexAttribute[] ReflectVertexAttributes(ReadOnlySpan<byte> spirv, out uint stride)
    {
        if (spirv.Length < 20 || (spirv.Length & 3) != 0)
            throw new InvalidDataException("Production vertex shader has invalid SPIR-V size.");

        var locations = new Dictionary<uint, uint>();
        var pointers = new Dictionary<uint, (uint StorageClass, uint Pointee)>();
        var scalarTypes = new Dictionary<uint, (bool IsFloat, bool IsSigned, uint Width)>();
        var vectorTypes = new Dictionary<uint, (uint ComponentType, uint ComponentCount)>();
        var variables = new List<(uint ResultType, uint ResultId, uint StorageClass)>();
        var words = new uint[spirv.Length / sizeof(uint)];
        for (var i = 0; i < words.Length; i++)
            words[i] = BinaryPrimitives.ReadUInt32LittleEndian(spirv.Slice(i * sizeof(uint), sizeof(uint)));

        for (var offset = 5; offset < words.Length;)
        {
            var wordCount = checked((int)(words[offset] >> 16));
            var opcode = (ushort)words[offset];
            if (wordCount == 0 || wordCount > words.Length - offset)
                throw new InvalidDataException("Production vertex shader contains a malformed SPIR-V instruction.");

            switch (opcode)
            {
                case 21 when wordCount >= 4: // OpTypeInt
                    scalarTypes[words[offset + 1]] = (false, words[offset + 3] != 0, words[offset + 2]);
                    break;
                case 22 when wordCount >= 3: // OpTypeFloat
                    scalarTypes[words[offset + 1]] = (true, false, words[offset + 2]);
                    break;
                case 23 when wordCount >= 4: // OpTypeVector
                    vectorTypes[words[offset + 1]] = (words[offset + 2], words[offset + 3]);
                    break;
                case 32 when wordCount >= 4: // OpTypePointer
                    pointers[words[offset + 1]] = (words[offset + 2], words[offset + 3]);
                    break;
                case 59 when wordCount >= 4: // OpVariable
                    variables.Add((words[offset + 1], words[offset + 2], words[offset + 3]));
                    break;
                case 71 when wordCount >= 4 && (ushort)words[offset + 2] == 30: // OpDecorate Location
                    locations[words[offset + 1]] = words[offset + 3];
                    break;
            }
            offset += wordCount;
        }

        var reflected = new List<(uint Location, SDL3.SDL_GPUVertexElementFormat Format, uint Size)>();
        foreach (var variable in variables)
        {
            if (variable.StorageClass != 1 || !locations.TryGetValue(variable.ResultId, out var location))
                continue;
            if (!pointers.TryGetValue(variable.ResultType, out var pointer) || pointer.StorageClass != 1)
                throw new InvalidDataException($"Vertex input at location {location} has an unsupported pointer type.");

            var componentType = pointer.Pointee;
            uint componentCount = 1;
            if (vectorTypes.TryGetValue(componentType, out var vector))
            {
                componentType = vector.ComponentType;
                componentCount = vector.ComponentCount;
            }
            if (componentCount is < 1 or > 4 || !scalarTypes.TryGetValue(componentType, out var scalar) || scalar.Width != 32)
                throw new InvalidDataException($"Vertex input at location {location} has an unsupported scalar/vector type.");

            var format = (scalar.IsFloat, scalar.IsSigned, componentCount) switch
            {
                (true, _, 1) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT,
                (true, _, 2) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2,
                (true, _, 3) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3,
                (true, _, 4) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4,
                (false, true, 1) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_INT,
                (false, true, 2) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_INT2,
                (false, true, 3) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_INT3,
                (false, true, 4) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_INT4,
                (false, false, 1) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UINT,
                (false, false, 2) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UINT2,
                (false, false, 3) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UINT3,
                (false, false, 4) => SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UINT4,
                _ => throw new InvalidDataException($"Vertex input at location {location} has an unsupported format.")
            };
            reflected.Add((location, format, componentCount * sizeof(uint)));
        }

        reflected.Sort((a, b) => a.Location.CompareTo(b.Location));
        stride = 0;
        var result = new SDL3.SDL_GPUVertexAttribute[reflected.Count];
        for (var i = 0; i < reflected.Count; i++)
        {
            var attribute = reflected[i];
            result[i] = new SDL3.SDL_GPUVertexAttribute
            {
                location = attribute.Location,
                buffer_slot = 0,
                format = attribute.Format,
                offset = stride
            };
            stride = checked(stride + attribute.Size);
        }
        return result;
    }

    private static unsafe IntPtr CreateProductionAuditPipeline(IntPtr device, IntPtr vertexShader,
        IntPtr fragmentShader, SDL3.SDL_GPUVertexAttribute[] attributes, uint vertexStride)
    {
        var colorTarget = new SDL3.SDL_GPUColorTargetDescription
        {
            format = SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
            blend_state = new SDL3.SDL_GPUColorTargetBlendState
            {
                color_write_mask = SDL3.SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_R |
                                   SDL3.SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_G |
                                   SDL3.SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_B |
                                   SDL3.SDL_GPUColorComponentFlags.SDL_GPU_COLORCOMPONENT_A,
                enable_color_write_mask = true
            }
        };
        var buffer = new SDL3.SDL_GPUVertexBufferDescription
        {
            slot = 0,
            pitch = vertexStride,
            input_rate = SDL3.SDL_GPUVertexInputRate.SDL_GPU_VERTEXINPUTRATE_VERTEX
        };
        fixed (SDL3.SDL_GPUVertexAttribute* attributePointer = attributes)
        {
            var info = new SDL3.SDL_GPUGraphicsPipelineCreateInfo
            {
                vertex_shader = vertexShader,
                fragment_shader = fragmentShader,
                vertex_input_state = new SDL3.SDL_GPUVertexInputState
                {
                    vertex_buffer_descriptions = attributes.Length == 0 ? null : &buffer,
                    num_vertex_buffers = attributes.Length == 0 ? 0u : 1u,
                    vertex_attributes = attributePointer,
                    num_vertex_attributes = (uint)attributes.Length
                },
                primitive_type = SDL3.SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
                rasterizer_state = new SDL3.SDL_GPURasterizerState
                {
                    fill_mode = SDL3.SDL_GPUFillMode.SDL_GPU_FILLMODE_FILL,
                    cull_mode = SDL3.SDL_GPUCullMode.SDL_GPU_CULLMODE_NONE,
                    front_face = SDL3.SDL_GPUFrontFace.SDL_GPU_FRONTFACE_COUNTER_CLOCKWISE,
                    enable_depth_clip = true
                },
                multisample_state = new SDL3.SDL_GPUMultisampleState
                {
                    sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
                },
                target_info = new SDL3.SDL_GPUGraphicsPipelineTargetInfo
                {
                    color_target_descriptions = &colorTarget,
                    num_color_targets = 1
                }
            };
            var pipeline = SDL3.SDL_CreateGPUGraphicsPipeline(device, info);
            if (pipeline == IntPtr.Zero)
                throw Failure("Creating an SDL_GPU production graphics pipeline failed");
            return pipeline;
        }
    }

    public static unsafe int Run(Func<VertexDeclaration> freelancerFvfDeclarationProvider,
        float[]? realVmeshVertices = null, string? realVmeshDescription = null,
        float[]? realMaterialDiffuse = null, byte[]? realDiffuseDds = null,
        ushort[]? realVmeshIndices = null, int realVmeshBaseVertex = 3, uint realVmeshIndexCount = 0,
        float[]? realVmeshCoverageTriangle = null, byte[]? realNormalDds = null,
        byte[]? realRoughnessDds = null, byte[]? realMetallicDds = null,
        float realNormalStrength = 1.0f, float realRoughness = 0.55f, float realMetallic = 0.0f,
        byte[]? skinnedVertexBytes = null, uint skinnedVertexCount = 0, byte[]? boneMatrixBytes = null,
        byte[]? cpuSkinnedProbeVertexBytes = null, byte[]? identityBoneMatrixBytes = null,
        Matrix4x4? skinnedWorld = null, Matrix4x4? skinnedNormalMatrix = null,
        bool testPbrSpotlight = false, bool testPbrTransparency = false,
        bool testPbrAlphaShadow = false, bool realMaterialAlphaTest = false,
        bool hideWindowBeforeAcquire = false, bool testMultisample = false,
        int realSurfaceUvChannel = 0, Vector4? realMaterialAnimation = null)
    {
        ArgumentNullException.ThrowIfNull(freelancerFvfDeclarationProvider);
        if (realSurfaceUvChannel is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(realSurfaceUvChannel));
        var skinnedDfm = skinnedVertexBytes != null;
        var dfmCopyTargetControl = skinnedDfm &&
                                   Environment.GetEnvironmentVariable("LANCER_SDL_GPU_DFM_COPY_CONTROL") == "1";
        var fvfTargetControl = !skinnedDfm && realVmeshVertices == null &&
                               Environment.GetEnvironmentVariable("LANCER_SDL_GPU_FVF_TARGET_CONTROL") == "1";
        var fvfHdrTextureControl = Environment.GetEnvironmentVariable("LANCER_SDL_GPU_FVF_HDR_TEXTURE_CONTROL") == "1";
        var fvfPbrTextureControl = Environment.GetEnvironmentVariable("LANCER_SDL_GPU_FVF_PBR_TEXTURE_CONTROL") == "1";
        var copyFixtureTextureControl = !skinnedDfm &&
                                        Environment.GetEnvironmentVariable("LANCER_SDL_GPU_COPY_TEXTURE_CONTROL") == "1";
        var hdrClearSourceControl = !skinnedDfm && realVmeshVertices == null &&
                                    Environment.GetEnvironmentVariable("LANCER_SDL_GPU_HDR_CLEAR_SOURCE_CONTROL") == "1";
        if (realVmeshVertices != null || skinnedDfm)
            realVmeshCoverageTriangle = RequireCoverageTriangle(realVmeshCoverageTriangle);
        if ((testPbrSpotlight || testPbrAlphaShadow) && (realVmeshVertices != null || skinnedDfm))
            throw new ArgumentException("The synthetic PBR lighting probes cannot be combined with real mesh geometry.");
        var vertexDeclaration = freelancerFvfDeclarationProvider();
        if (skinnedDfm && (realVmeshVertices != null || realVmeshIndices != null || boneMatrixBytes == null ||
                           cpuSkinnedProbeVertexBytes == null || identityBoneMatrixBytes == null ||
                           vertexDeclaration.Stride != 76 || skinnedVertexCount < 3 ||
                           skinnedVertexCount != skinnedVertexBytes!.Length / vertexDeclaration.Stride ||
                           skinnedVertexBytes.Length % vertexDeclaration.Stride != 0 ||
                           skinnedVertexCount != cpuSkinnedProbeVertexBytes.Length / vertexDeclaration.Stride ||
                           cpuSkinnedProbeVertexBytes.Length % vertexDeclaration.Stride != 0))
            throw new ArgumentException("The SDL_GPU skinned DFM draw data is incomplete or malformed.");
        if (realVmeshVertices != null)
        {
            var vertexStrideFloats = freelancerFvfDeclarationProvider().Stride / sizeof(float);
            if (realVmeshVertices.Length < vertexStrideFloats * 6 || realVmeshVertices.Length % vertexStrideFloats != 0 ||
                realVmeshIndices == null || realVmeshIndexCount < 3 ||
                realVmeshIndexCount > realVmeshIndices.Length - 1 ||
                realVmeshCoverageTriangle is not { Length: >= 6 })
                throw new ArgumentException("The SDL_GPU real VMesh draw data is incomplete or malformed.");
            ushort maxIndex = 0;
            for (var i = 1; i <= realVmeshIndexCount; i++)
                maxIndex = Math.Max(maxIndex, realVmeshIndices[i]);
            if (realVmeshBaseVertex < 3 ||
                (long)realVmeshBaseVertex + maxIndex >= realVmeshVertices.Length / vertexStrideFloats)
                throw new ArgumentException("The SDL_GPU real VMesh index range escapes its vertex buffer.");
        }
        if (!SDL3.Supported)
        {
            Console.Error.WriteLine("SDL_GPU smoke requires SDL3.");
            return 2;
        }

        if (!SDL3.SDL_Init(SDL3.SDL_InitFlags.SDL_INIT_VIDEO))
        {
            Console.Error.WriteLine($"SDL video initialization failed: {SDL3.SDL_GetError()}");
            return 1;
        }

        IntPtr window = IntPtr.Zero;
        IntPtr device = IntPtr.Zero;
        SDL3GpuDeviceOwner? deviceOwner = null;
        SDL3GpuUploadBatch? uploadBatch = null;
        IntPtr commandBuffer = IntPtr.Zero;
        SDL3GpuFrame? gpuFrame = null;
        IntPtr renderPass = IntPtr.Zero;
        IntPtr copyPass = IntPtr.Zero;
        IntPtr readbackBuffer = IntPtr.Zero;
        IntPtr fence = IntPtr.Zero;
        IntPtr vertexShader = IntPtr.Zero;
        IntPtr fragmentShader = IntPtr.Zero;
        IntPtr copyVertexShader = IntPtr.Zero;
        IntPtr copyFragmentShader = IntPtr.Zero;
        IntPtr pbrVertexShader = IntPtr.Zero;
        IntPtr pbrFragmentShader = IntPtr.Zero;
        IntPtr legacyVertexShader = IntPtr.Zero;
        IntPtr legacyFragmentShader = IntPtr.Zero;
        IntPtr shadowPbrVertexShader = IntPtr.Zero;
        IntPtr shadowPbrFragmentShader = IntPtr.Zero;
        IntPtr alphaCasterVertexShader = IntPtr.Zero;
        IntPtr alphaCasterFragmentShader = IntPtr.Zero;
        IntPtr pipeline = IntPtr.Zero;
        IntPtr copyPipeline = IntPtr.Zero;
        IntPtr dfmCopyTargetPipeline = IntPtr.Zero;
        IntPtr pbrPipeline = IntPtr.Zero;
        IntPtr legacySpotlightPipeline = IntPtr.Zero;
        IntPtr pbrHdrPipeline = IntPtr.Zero;
        IntPtr fvfControlPipeline = IntPtr.Zero;
        IntPtr shadowPbrPipeline = IntPtr.Zero;
        IntPtr alphaCasterPipeline = IntPtr.Zero;
        SDL3GpuGraphicsPipelineCache? pipelineCache = null;
        SDL3GpuShader? pbrShaderOwner = null;
        SDL3GpuShader? legacyShaderOwner = null;
        SDL3GpuShader? dfmReadbackShaderOwner = null;
        SDL3GpuShader? shadowPbrShaderOwner = null;
        SDL3GpuShader? alphaCasterShaderOwner = null;

        SDL3GpuBuffer? vertexBufferOwner = null;
        SDL3GpuBuffer? copyVertexBufferOwner = null;
        SDL3GpuBuffer? indexBufferOwner = null;
        SDL3GpuBuffer? boneStorageBufferOwner = null;
        SDL3GpuBuffer? dfmReadbackVertexBufferOwner = null;
        SDL3GpuBuffer? dfmReadbackBoneBufferOwner = null;
        IntPtr vertexBuffer = IntPtr.Zero;
        IntPtr transferBuffer = IntPtr.Zero;
        IntPtr copyVertexBuffer = IntPtr.Zero;
        IntPtr copyTransferBuffer = IntPtr.Zero;
        IntPtr indexBuffer = IntPtr.Zero;
        IntPtr indexTransferBuffer = IntPtr.Zero;
        IntPtr boneStorageBuffer = IntPtr.Zero;
        IntPtr boneStorageUploadBuffer = IntPtr.Zero;
        IntPtr dfmReadbackVertexBuffer = IntPtr.Zero;
        IntPtr dfmReadbackVertexUploadBuffer = IntPtr.Zero;
        IntPtr dfmReadbackBoneBuffer = IntPtr.Zero;
        IntPtr dfmReadbackBoneUploadBuffer = IntPtr.Zero;
        IntPtr diffuseTexture = IntPtr.Zero;
        IntPtr textureUploadBuffer = IntPtr.Zero;
        IntPtr realDiffuseTexture = IntPtr.Zero;
        IntPtr realDiffuseUploadBuffer = IntPtr.Zero;
        IntPtr pbrDiffuseTexture = IntPtr.Zero;
        IntPtr pbrDiffuseUploadBuffer = IntPtr.Zero;
        IntPtr alphaCutoutTexture = IntPtr.Zero;
        IntPtr alphaCutoutUploadBuffer = IntPtr.Zero;
        IntPtr realNormalTexture = IntPtr.Zero;
        IntPtr realNormalUploadBuffer = IntPtr.Zero;
        IntPtr realRoughnessTexture = IntPtr.Zero;
        IntPtr realRoughnessUploadBuffer = IntPtr.Zero;
        IntPtr realMetallicTexture = IntPtr.Zero;
        IntPtr realMetallicUploadBuffer = IntPtr.Zero;
        IntPtr occludedTexture = IntPtr.Zero;
        IntPtr occludedTextureUploadBuffer = IntPtr.Zero;
        IntPtr depthTexture = IntPtr.Zero;
        IntPtr shadowDepthTexture = IntPtr.Zero;
        IntPtr hdrSceneTexture = IntPtr.Zero;
        IntPtr dfmReadbackTexture = IntPtr.Zero;
        IntPtr dfmReadbackPipeline = IntPtr.Zero;
        IntPtr normalSampler = IntPtr.Zero;
        SDL3GpuOwnedResource? normalSamplerOwner = null;
        SDL3GpuTexture? diffuseTextureOwner = null;
        SDL3GpuTexture? pbrDiffuseTextureOwner = null;
        SDL3GpuTexture? alphaCutoutTextureOwner = null;
        SDL3GpuTexture? occludedTextureOwner = null;
        SDL3GpuTexture? realDiffuseTextureOwner = null;
        SDL3GpuTexture? realNormalTextureOwner = null;
        SDL3GpuTexture? realRoughnessTextureOwner = null;
        SDL3GpuTexture? realMetallicTextureOwner = null;
        SDL3GpuTexture? dfmReadbackTextureOwner = null;
        SDL3GpuWindowBinding? swapchain = null;
        SDL3GpuWorkQueue? gpuWorkQueue = null;
        try
        {
            var freelancerFvfLayout = SDL3GpuVertexInputLayout.From(vertexDeclaration);
            if (!skinnedDfm && freelancerFvfLayout.Stride is not
                (8 * sizeof(float) or 12 * sizeof(float) or 14 * sizeof(float)))
                throw new InvalidOperationException($"The SDL_GPU PBR smoke does not support FVF stride {freelancerFvfLayout.Stride}.");
            Console.WriteLine($"Using production Freelancer FVF input declaration: " +
                              $"stride={freelancerFvfLayout.Stride}, attributes={freelancerFvfLayout.Attributes.Length}.");

            window = SDL3.SDL_CreateWindow("Lancer Nexus SDL_GPU smoke", 640, 360,
                SDL3.SDL_WindowFlags.SDL_WINDOW_RESIZABLE |
                SDL3.SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY);
            if (window == IntPtr.Zero)
                throw Failure("Window creation failed");

            var shaderFormats = SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV |
                                SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_DXIL |
                                SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_MSL;
            deviceOwner = SDL3GpuDeviceOwner.Create(shaderFormats);
            device = deviceOwner.Handle;
            gpuWorkQueue = new SDL3GpuWorkQueue(device);

            var driver = deviceOwner.Driver;
            var supportedFormats = SDL3.SDL_GetGPUShaderFormats(device);
            Console.WriteLine($"SDL_GPU driver: {driver}");
            Console.WriteLine($"SDL_GPU shader formats: {supportedFormats}");
            if ((supportedFormats & SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV) == 0)
                throw new InvalidOperationException("The selected SDL_GPU driver does not support the bundled SPIR-V probe shaders.");

            (vertexShader, fragmentShader) = CreateShaders(device);
            (copyVertexShader, copyFragmentShader) = CreateShaders(device, CopyShaderBundleResource);
            var surfaceFeatures = (realNormalDds != null ? 1u : 0u) |
                                  (realMetallicDds != null ? 1u << 1 : 0u) |
                                  (realRoughnessDds != null ? 1u << 2 : 0u);
            pbrShaderOwner = CreateProductionPbrShaders(device, (1u << 9) | surfaceFeatures,
                gpuWorkQueue!, skinnedDfm);
            if (testPbrSpotlight)
            {
                legacyShaderOwner = CreateProductionBasicShaders(device, 0, gpuWorkQueue!);
                legacyVertexShader = legacyShaderOwner.VertexHandle;
                legacyFragmentShader = legacyShaderOwner.FragmentHandle;
            }
            if (skinnedDfm)
                dfmReadbackShaderOwner = CreateProductionPbrShaders(device, 1u << 9, gpuWorkQueue!);
            pbrVertexShader = pbrShaderOwner.VertexHandle;
            pbrFragmentShader = pbrShaderOwner.FragmentHandle;
            shadowPbrShaderOwner = CreateProductionPbrShaders(device, (1u << 9) | (1u << 8),
                gpuWorkQueue!, skinnedDfm);
            shadowPbrVertexShader = shadowPbrShaderOwner.VertexHandle;
            shadowPbrFragmentShader = shadowPbrShaderOwner.FragmentHandle;
            var uploads = new SDL3GpuUploadBatch(device);
            uploadBatch = uploads;
            if (testPbrAlphaShadow)
            {
                alphaCasterShaderOwner = CreateProductionPbrShaders(device, (1u << 9) | (1u << 7), gpuWorkQueue!);
                alphaCasterVertexShader = alphaCasterShaderOwner.VertexHandle;
                alphaCasterFragmentShader = alphaCasterShaderOwner.FragmentHandle;
                (alphaCutoutTexture, alphaCutoutUploadBuffer) = CreatePbrDiffuseTexture(device, uploads, alphaCutout: true);
                alphaCutoutTextureOwner = new SDL3GpuTexture(device, alphaCutoutTexture, gpuWorkQueue!,
                    SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
                    SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER, 4, 4, 1, 1);
                alphaCutoutTexture = alphaCutoutTextureOwner.Handle;
                Console.WriteLine("Loaded the production PBR DEPTH_ONLY variant and uploaded a split opaque/transparent alpha fixture.");
            }

            swapchain = new SDL3GpuWindowBinding(device, window,
                SDL3.SDL_GPUSwapchainComposition.SDL_GPU_SWAPCHAINCOMPOSITION_SDR,
                SDL3.SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_VSYNC);

            (vertexBufferOwner, transferBuffer) = skinnedDfm
                ? CreateVertexBuffer(device, uploads, gpuWorkQueue!, skinnedVertexBytes!, checked((int)freelancerFvfLayout.Stride))
                : realVmeshVertices == null
                    ? CreateVertexBuffer(device, uploads, gpuWorkQueue!)
                    : CreateVertexBuffer(device, uploads, gpuWorkQueue!, realVmeshVertices, checked((int)(freelancerFvfLayout.Stride / sizeof(float))));
            vertexBuffer = vertexBufferOwner.Handle;
            (indexBufferOwner, indexTransferBuffer) = CreateIndexBuffer(device, uploads, gpuWorkQueue!, realVmeshIndices);
            indexBuffer = indexBufferOwner.Handle;
            if (realVmeshVertices != null || skinnedDfm)
            {
                (copyVertexBufferOwner, copyTransferBuffer) = CreateVertexBuffer(device, uploads, gpuWorkQueue!);
                copyVertexBuffer = copyVertexBufferOwner.Handle;
            }
            if (skinnedDfm)
            {
                (boneStorageBufferOwner, boneStorageUploadBuffer) = CreateStorageBuffer(device, uploads, gpuWorkQueue!, boneMatrixBytes!);
                boneStorageBuffer = boneStorageBufferOwner.Handle;
                (dfmReadbackVertexBufferOwner, dfmReadbackVertexUploadBuffer) = CreateVertexBuffer(
                    device, uploads, gpuWorkQueue!, cpuSkinnedProbeVertexBytes!, checked((int)freelancerFvfLayout.Stride));
                dfmReadbackVertexBuffer = dfmReadbackVertexBufferOwner.Handle;
                (dfmReadbackBoneBufferOwner, dfmReadbackBoneUploadBuffer) = CreateStorageBuffer(
                    device, uploads, gpuWorkQueue!, identityBoneMatrixBytes!);
                dfmReadbackBoneBuffer = dfmReadbackBoneBufferOwner.Handle;
                Console.WriteLine($"Created SDL_GPU skinned DFM draw from {realVmeshDescription}; " +
                                  $"vertices={skinnedVertexCount}, stride={freelancerFvfLayout.Stride}, " +
                                  $"boneBytes={boneMatrixBytes!.Length}; CPU-skinned reference vertices and identity bone buffer prepared for readback comparison.");
            }
            else Console.WriteLine(realVmeshVertices == null
                ? "Created SDL_GPU synthetic FVF3 vertex and 16-bit VMesh index buffers."
                : $"Created SDL_GPU complete indexed VMesh draw from {realVmeshDescription}; " +
                  $"vertices={realVmeshVertices.Length / (freelancerFvfLayout.Stride / sizeof(float)) - 3}, " +
                  $"stride={freelancerFvfLayout.Stride}, indices={realVmeshIndexCount}.");
            (diffuseTexture, textureUploadBuffer) = CreateNormalTexture(device, uploads);
            diffuseTextureOwner = new SDL3GpuTexture(device, diffuseTexture, gpuWorkQueue!,
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC5_RG_UNORM,
                SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER, 4, 4, 1, 1);
            diffuseTexture = diffuseTextureOwner.Handle;
            Console.WriteLine("Uploaded SDL_GPU BC5 normal texture.");
            (pbrDiffuseTexture, pbrDiffuseUploadBuffer) = CreatePbrDiffuseTexture(device, uploads);
            pbrDiffuseTextureOwner = new SDL3GpuTexture(device, pbrDiffuseTexture, gpuWorkQueue!,
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM,
                SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER, 4, 4, 1, 1);
            pbrDiffuseTexture = pbrDiffuseTextureOwner.Handle;
            Console.WriteLine("Uploaded SDL_GPU RGBA8 diffuse fixture for production PBR draws.");
            if (realDiffuseDds != null)
            {
                (realDiffuseTextureOwner, realDiffuseUploadBuffer) = CreateDdsTexture(device, uploads,
                    gpuWorkQueue!, realDiffuseDds);
                realDiffuseTexture = realDiffuseTextureOwner.Handle;
                Console.WriteLine("Uploaded compressed diffuse DDS texture and mip chain to SDL_GPU.");
            }
            if (realNormalDds != null)
            {
                (realNormalTextureOwner, realNormalUploadBuffer) = CreateDdsTexture(device, uploads,
                    gpuWorkQueue!, realNormalDds);
                realNormalTexture = realNormalTextureOwner.Handle;
                Console.WriteLine("Uploaded the NAP Surface BC5 normal map and mip chain to SDL_GPU.");
            }
            if (realRoughnessDds != null)
            {
                (realRoughnessTextureOwner, realRoughnessUploadBuffer) = CreateDdsTexture(device, uploads,
                    gpuWorkQueue!, realRoughnessDds);
                realRoughnessTexture = realRoughnessTextureOwner.Handle;
                Console.WriteLine("Uploaded the NAP Surface BC4 roughness map and mip chain to SDL_GPU.");
            }
            if (realMetallicDds != null)
            {
                (realMetallicTextureOwner, realMetallicUploadBuffer) = CreateDdsTexture(device, uploads,
                    gpuWorkQueue!, realMetallicDds);
                realMetallicTexture = realMetallicTextureOwner.Handle;
                Console.WriteLine("Uploaded the NAP Surface BC4 metallic map and mip chain to SDL_GPU.");
            }
            (occludedTexture, occludedTextureUploadBuffer) = CreateNormalTexture(device, uploads, 153, 153);
            occludedTextureOwner = new SDL3GpuTexture(device, occludedTexture, gpuWorkQueue!,
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC5_RG_UNORM,
                SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER, 4, 4, 1, 1);
            occludedTexture = occludedTextureOwner.Handle;
            Console.WriteLine("Uploaded alternate BC5 texture for the depth rejection check.");
            normalSampler = CreateDiffuseSampler(device);
            normalSamplerOwner = new SDL3GpuOwnedResource(device, normalSampler, gpuWorkQueue!,
                SDL3.SDL_ReleaseGPUSampler);
            Console.WriteLine("Created SDL_GPU normal-map sampler.");

            var uploadCount = uploads.UploadCount;
            uploads.Submit();
            uploads.Dispose();
            uploadBatch = null;
            Console.WriteLine($"Submitted one SDL_GPU copy batch containing {uploadCount} resource uploads.");

            if (hideWindowBeforeAcquire)
            {
                if (!SDL3.SDL_HideWindow(window))
                    throw Failure("Hiding the SDL_GPU smoke window failed");
                Thread.Sleep(100);
            }

            gpuFrame = SDL3GpuFrame.TryAcquire(device, swapchain!);
            if (gpuFrame == null)
            {
                Console.WriteLine("SDL_GPU swapchain is not drawable; skipping the frame (window may be minimized).");
                return 0;
            }
            commandBuffer = gpuFrame.CommandBuffer;
            var swapchainTexture = gpuFrame.SwapchainTexture;
            var width = gpuFrame.Width;
            var height = gpuFrame.Height;
            var swapchainFormat = swapchain.SwapchainFormat;
            var readbackFormat = SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM;
            var readbackIsSrgb = readbackFormat is SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM_SRGB or
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM_SRGB;
            var capturePath = Environment.GetEnvironmentVariable("LANCER_SDL_GPU_CAPTURE");
            depthTexture = CreateDepthTexture(device, width, height);
            Console.WriteLine($"Created SDL_GPU D32 depth target at {width}x{height}.");
            shadowDepthTexture = CreateDepthTexture(device, testPbrAlphaShadow ? 16u : 4u,
                testPbrAlphaShadow ? 32u : 8u, sampleable: true);
            Console.WriteLine(testPbrAlphaShadow
                ? "Created a sampleable 16x32 D32 near/far shadow atlas for the PBR alpha-caster test."
                : "Created a sampleable D32 shadow map for the PBR shadow variant.");
            var hdrFormat = SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16G16B16A16_FLOAT;
            hdrSceneTexture = CreateHdrSceneTexture(device, width, height, hdrFormat);
            Console.WriteLine($"Created sampleable RGBA16F scene target at {width}x{height}.");
            dfmReadbackTexture = CreateReadbackColorTexture(device, width, height, readbackFormat);
            dfmReadbackTextureOwner = new SDL3GpuTexture(device, dfmReadbackTexture, gpuWorkQueue!,
                readbackFormat,
                SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET |
                SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
                width, height, 1, 1);
            dfmReadbackTexture = dfmReadbackTextureOwner.Handle;
            Console.WriteLine($"Created readable SDL_GPU smoke color target in {readbackFormat} format at {width}x{height}.");
            pipelineCache = new SDL3GpuGraphicsPipelineCache(device, gpuWorkQueue!);
            pipeline = pipelineCache.GetOrCreate(vertexShader, fragmentShader, hdrFormat,
                SDL3GpuPipelineState.Diagnostic(depthTest: true, alphaBlend: false),
                depthFormat: SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT).Handle;
            copyPipeline = pipelineCache.GetOrCreate(copyVertexShader, copyFragmentShader, swapchainFormat,
                SDL3GpuPipelineState.Diagnostic(depthTest: false, alphaBlend: false),
                freelancerFvfLayout).Handle;
            dfmCopyTargetPipeline = pipelineCache.GetOrCreate(copyVertexShader, copyFragmentShader,
                readbackFormat,
                SDL3GpuPipelineState.Diagnostic(depthTest: false, alphaBlend: false),
                freelancerFvfLayout).Handle;
            if (pipelineCache.GetOrCreate(copyVertexShader, copyFragmentShader, swapchainFormat,
                    SDL3GpuPipelineState.Diagnostic(depthTest: false, alphaBlend: false),
                    freelancerFvfLayout).Handle != copyPipeline)
                throw new InvalidOperationException("SDL_GPU pipeline cache did not return the existing pipeline for an identical descriptor.");
            pbrPipeline = pipelineCache.GetOrCreate(pbrVertexShader, pbrFragmentShader, readbackFormat,
                SDL3GpuPipelineState.Diagnostic(depthTest: false, alphaBlend: testPbrTransparency),
                freelancerFvfLayout).Handle;
            if (testPbrSpotlight)
                legacySpotlightPipeline = pipelineCache.GetOrCreate(legacyVertexShader, legacyFragmentShader,
                    readbackFormat, SDL3GpuPipelineState.Diagnostic(depthTest: false, alphaBlend: false),
                    freelancerFvfLayout).Handle;
            if (fvfTargetControl)
                fvfControlPipeline = pipelineCache.GetOrCreate(vertexShader, fragmentShader, readbackFormat,
                    SDL3GpuPipelineState.Diagnostic(depthTest: false, alphaBlend: false),
                    freelancerFvfLayout).Handle;
            if (skinnedDfm)
                dfmReadbackPipeline = pipelineCache.GetOrCreate(dfmReadbackShaderOwner!.VertexHandle,
                    dfmReadbackShaderOwner.FragmentHandle,
                    readbackFormat,
                    SDL3GpuPipelineState.Diagnostic(depthTest: false, alphaBlend: false),
                    freelancerFvfLayout).Handle;
            if (!testPbrSpotlight && !testPbrTransparency && !testPbrAlphaShadow && realVmeshVertices == null && !skinnedDfm)
            {
                pbrHdrPipeline = pipelineCache.GetOrCreate(pbrVertexShader, pbrFragmentShader, hdrFormat,
                    SDL3GpuPipelineState.Diagnostic(depthTest: false, alphaBlend: false),
                    freelancerFvfLayout).Handle;
            }
            shadowPbrPipeline = pipelineCache.GetOrCreate(shadowPbrVertexShader, shadowPbrFragmentShader,
                readbackFormat, SDL3GpuPipelineState.Diagnostic(depthTest: false, alphaBlend: false),
                freelancerFvfLayout).Handle;
            if (testPbrAlphaShadow)
            {
                alphaCasterPipeline = pipelineCache.GetOrCreate(alphaCasterVertexShader, alphaCasterFragmentShader,
                    readbackFormat, SDL3GpuPipelineState.Diagnostic(depthTest: true, alphaBlend: false),
                    freelancerFvfLayout, depthFormat: SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT).Handle;
            }
            if (testMultisample)
            {
                using var targetBuffers = new SDL3GpuBufferHost(device, gpuWorkQueue!);
                using var multisampleTarget = new SDL3GpuMultisampleTarget(device, gpuWorkQueue!,
                    targetBuffers, 64, 64, 4);
                var multisamplePipeline = pipelineCache.GetOrCreate(vertexShader, fragmentShader,
                    multisampleTarget.GpuColorFormat,
                    SDL3GpuPipelineState.Diagnostic(depthTest: true, alphaBlend: false),
                    freelancerFvfLayout, depthFormat: multisampleTarget.GpuDepthFormat,
                    sampleCount: SDL3GpuMultisampleTarget.ToSampleCount(multisampleTarget.SampleCount));
                using (var offscreenFrame = SDL3GpuFrame.CreateOffscreen(device, 64, 64, gpuWorkQueue!))
                {
                    using (var multisamplePass = multisampleTarget.BeginPass(device, offscreenFrame.CommandBuffer,
                               new SDL3.SDL_FColor { r = 0.25f, g = 0.25f, b = 0.25f, a = 0.25f }))
                    {
                        multisamplePass.BindPipeline(multisamplePipeline.Handle);
                        Span<SDL3.SDL_GPUBufferBinding> multisampleVertexBinding =
                            stackalloc SDL3.SDL_GPUBufferBinding[1];
                        multisampleVertexBinding[0] = new SDL3.SDL_GPUBufferBinding
                        {
                            buffer = vertexBuffer,
                            offset = 3u * 8u * sizeof(float)
                        };
                        SDL3.SDL_BindGPUVertexBuffers(multisamplePass.Handle, 0,
                            multisampleVertexBinding, 1);
                        Span<SDL3.SDL_GPUTextureSamplerBinding> multisampleTextureBinding =
                            stackalloc SDL3.SDL_GPUTextureSamplerBinding[1];
                        multisampleTextureBinding[0] = new SDL3.SDL_GPUTextureSamplerBinding
                        {
                            texture = diffuseTexture,
                            sampler = normalSampler
                        };
                        SDL3.SDL_BindGPUFragmentSamplers(multisamplePass.Handle, 0,
                            multisampleTextureBinding, 1);
                        multisamplePass.Draw(3);
                    }
                    offscreenFrame.Submit();
                }

                var resolvedPixels = multisampleTarget.ResolveTexture.GetDataAsync().GetAwaiter().GetResult();
                if (resolvedPixels.Length != 64 * 64 * 4)
                    throw new InvalidOperationException($"SDL_GPU 4x resolve returned {resolvedPixels.Length} bytes instead of 16384.");
                for (var channel = 0; channel < 4; channel++)
                    if (Math.Abs(resolvedPixels[channel] - 64) > 2)
                        throw new InvalidOperationException($"SDL_GPU 4x resolve readback channel {channel} was {resolvedPixels[channel]}, expected approximately 64.");
                var msaaCenterPixel = (32 * 64 + 32) * 4;
                if (resolvedPixels[msaaCenterPixel + 3] < 250 ||
                    Math.Abs(resolvedPixels[msaaCenterPixel] - 64) < 4 &&
                    Math.Abs(resolvedPixels[msaaCenterPixel + 1] - 64) < 4 &&
                    Math.Abs(resolvedPixels[msaaCenterPixel + 2] - 64) < 4)
                    throw new InvalidOperationException("SDL_GPU 4x resolve did not preserve the MSAA triangle draw at the target center.");

                using var swapchainBuffers = new SDL3GpuBufferHost(device, gpuWorkQueue!);
                using var frameSession = SDL3GpuFrameSession.TryBegin(device, swapchain!, gpuWorkQueue!,
                    swapchainBuffers, new SDL3.SDL_FColor { r = 0, g = 0, b = 0, a = 1 })
                    ?? throw new InvalidOperationException("SDL_GPU 4x resolve smoke could not acquire a drawable swapchain frame.");
                frameSession.BlitToScreen(multisampleTarget, new Point(0, 0));
                frameSession.Submit();
                Console.WriteLine($"SDL_GPU {multisampleTarget.SampleCount}x MSAA pipeline rendered a triangle; resolved clear and center-pixel readback matched, then the resolved texture was blitted to the swapchain.");
                return 0;
            }
            if (SDL3.SDL_GPUTextureFormatTexelBlockSize(swapchainFormat) != 4)
                throw new InvalidOperationException($"SDL_GPU smoke readback expects a 4-byte SDR format, got {swapchainFormat}.");
            readbackBuffer = SDL3.SDL_CreateGPUTransferBuffer(device, new SDL3.SDL_GPUTransferBufferCreateInfo
            {
                usage = SDL3.SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD,
                size = capturePath == null ? 56u : checked(56u + width * height * 4u)
            });
            if (readbackBuffer == IntPtr.Zero)
                throw Failure("Creating the SDL_GPU pixel readback buffer failed");

            Span<SDL3.SDL_GPUColorTargetInfo> colorTargets = stackalloc SDL3.SDL_GPUColorTargetInfo[1];
            colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
            {
                texture = hdrSceneTexture,
                clear_color = hdrClearSourceControl
                    ? new SDL3.SDL_FColor { r = 1.6f, g = 1.2f, b = 1.774f, a = 1.0f }
                    : new SDL3.SDL_FColor { r = 0.08f, g = 0.32f, b = 0.62f, a = 1.0f },
                load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
            };
            var depthTarget = new SDL3.SDL_GPUDepthStencilTargetInfo
            {
                texture = depthTexture,
                clear_depth = 1.0f,
                load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
                stencil_load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                stencil_store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE
            };
            renderPass = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, 1,
                (IntPtr)(&depthTarget));
            if (renderPass == IntPtr.Zero)
                throw Failure("Beginning the SDL_GPU draw pass failed");
            SDL3.SDL_BindGPUGraphicsPipeline(renderPass, pipeline);
            Span<SDL3.SDL_GPUBufferBinding> vertexBindings = stackalloc SDL3.SDL_GPUBufferBinding[1];
            vertexBindings[0] = new SDL3.SDL_GPUBufferBinding
                { buffer = skinnedDfm ? copyVertexBuffer : vertexBuffer, offset = 0 };
            SDL3.SDL_BindGPUVertexBuffers(renderPass, 0, vertexBindings, 1);
            var indexBinding = new SDL3.SDL_GPUBufferBinding { buffer = indexBuffer, offset = 0 };
            SDL3.SDL_BindGPUIndexBuffer(renderPass, indexBinding,
                SDL3.SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_16BIT);
            Span<SDL3.SDL_GPUTextureSamplerBinding> textureBindings = stackalloc SDL3.SDL_GPUTextureSamplerBinding[1];
            textureBindings[0] = new SDL3.SDL_GPUTextureSamplerBinding
            {
                texture = diffuseTexture,
                sampler = normalSampler
            };
            SDL3.SDL_BindGPUFragmentSamplers(renderPass, 0, textureBindings, 1);
            if (!skinnedDfm && !hdrClearSourceControl)
            {
                SDL3.SDL_DrawGPUIndexedPrimitives(renderPass,
                    realVmeshVertices == null ? 3u : realVmeshIndexCount, 1, 1,
                    realVmeshVertices == null ? 3 : realVmeshBaseVertex, 0);
                // Equal depth must fail LESS after the first draw wrote depth. The alternate
                // BC5 texture would change the center pixel if depth testing or writes failed.
                textureBindings[0] = new SDL3.SDL_GPUTextureSamplerBinding
                {
                    texture = occludedTexture,
                    sampler = normalSampler
                };
                SDL3.SDL_BindGPUFragmentSamplers(renderPass, 0, textureBindings, 1);
                SDL3.SDL_DrawGPUIndexedPrimitives(renderPass,
                    realVmeshVertices == null ? 3u : realVmeshIndexCount, 1, 1,
                    realVmeshVertices == null ? 3 : realVmeshBaseVertex, 0);
            }
            SDL3.SDL_EndGPURenderPass(renderPass);
            renderPass = IntPtr.Zero;
            if (hdrClearSourceControl)
                Console.WriteLine("HDR clear-source control skipped geometry while retaining the RGBA16F clear, copy pass, and readback path.");

            colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
            {
                texture = dfmReadbackTexture,
                clear_color = new SDL3.SDL_FColor { r = 0.0f, g = 0.0f, b = 0.0f, a = 1.0f },
                load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
            };
            renderPass = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, 1, IntPtr.Zero);
            if (renderPass == IntPtr.Zero)
                throw Failure("Beginning the SDL_GPU postprocess pass failed");
            SDL3.SDL_BindGPUGraphicsPipeline(renderPass, dfmCopyTargetPipeline);
            // The first three vertices are deliberately degenerate so a missing
            // base-vertex offset cannot accidentally draw a partial copy triangle.
            vertexBindings[0].buffer = copyVertexBuffer != IntPtr.Zero ? copyVertexBuffer : vertexBuffer;
            vertexBindings[0].offset = (uint)(3 * 8 * sizeof(float));
            SDL3.SDL_BindGPUVertexBuffers(renderPass, 0, vertexBindings, 1);
            textureBindings[0] = new SDL3.SDL_GPUTextureSamplerBinding
            {
                texture = copyFixtureTextureControl ? pbrDiffuseTexture : hdrSceneTexture,
                sampler = normalSampler
            };
            SDL3.SDL_BindGPUFragmentSamplers(renderPass, 0, textureBindings, 1);
            SDL3.SDL_DrawGPUPrimitives(renderPass, 3, 1, 0, 0);
            SDL3.SDL_EndGPURenderPass(renderPass);
            renderPass = IntPtr.Zero;
            if (copyFixtureTextureControl)
                Console.WriteLine("Copy-shader texture-source control uses the uploaded opaque RGBA fixture instead of the HDR scene target.");

            copyPass = SDL3.SDL_BeginGPUCopyPass(commandBuffer);
            if (copyPass == IntPtr.Zero)
                throw Failure("Beginning the SDL_GPU pre-PBR target probe failed");
            var prePbrProbe = new SDL3.SDL_GPUTextureRegion
            {
                texture = dfmReadbackTexture, mip_level = 0, layer = 0,
                x = 0, y = 0, z = 0, w = 1, h = 1, d = 1
            };
            SDL3.SDL_DownloadFromGPUTexture(copyPass, prePbrProbe,
                new SDL3.SDL_GPUTextureTransferInfo
                {
                    transfer_buffer = readbackBuffer, offset = 32, pixels_per_row = 0, rows_per_layer = 0
                });
            var prePbrCenterProbe = prePbrProbe;
            prePbrCenterProbe.x = width / 2;
            prePbrCenterProbe.y = height / 2;
            SDL3.SDL_DownloadFromGPUTexture(copyPass, prePbrCenterProbe,
                new SDL3.SDL_GPUTextureTransferInfo
                {
                    transfer_buffer = readbackBuffer, offset = 36, pixels_per_row = 0, rows_per_layer = 0
                });
            var sceneProbe = prePbrProbe;
            sceneProbe.texture = hdrSceneTexture;
            sceneProbe.x = width / 2;
            sceneProbe.y = height / 2;
            SDL3.SDL_DownloadFromGPUTexture(copyPass, sceneProbe,
                new SDL3.SDL_GPUTextureTransferInfo
                {
                    transfer_buffer = readbackBuffer, offset = 40, pixels_per_row = 0, rows_per_layer = 0
                });
            var fixtureProbe = prePbrProbe;
            fixtureProbe.texture = pbrDiffuseTexture;
            // Keep this RGBA8 probe after the complete 8-byte RGBA16F sample at
            // offset 40; overlapping these ranges corrupts the reported HDR B/A.
            SDL3.SDL_DownloadFromGPUTexture(copyPass, fixtureProbe,
                new SDL3.SDL_GPUTextureTransferInfo
                {
                    transfer_buffer = readbackBuffer, offset = 48, pixels_per_row = 0, rows_per_layer = 0
                });
            SDL3.SDL_EndGPUCopyPass(copyPass);
            copyPass = IntPtr.Zero;

            ExecuteProductionPbrDraw(commandBuffer, pbrPipeline, vertexBuffer, diffuseTexture, normalSampler,
                colorTargets, width, height, pbrShaderOwner!, materialDiffuse: realMaterialDiffuse,
                materialTexture: realDiffuseTexture != IntPtr.Zero ? realDiffuseTexture : pbrDiffuseTexture,
                normalTexture: realNormalTexture, roughnessTexture: realRoughnessTexture,
                metallicTexture: realMetallicTexture, normalStrength: realNormalStrength,
                roughness: realRoughness, metallic: realMetallic,
                alphaTest: realMaterialAlphaTest,
                realIndexBuffer: realVmeshVertices == null ? IntPtr.Zero : indexBuffer,
                realIndexCount: realVmeshIndexCount, realBaseVertex: realVmeshBaseVertex,
                boneStorageBuffer: boneStorageBuffer,
                realVertexCount: skinnedDfm ? skinnedVertexCount : 0,
                worldMatrix: skinnedDfm ? skinnedWorld : null,
                normalMatrix: skinnedDfm ? skinnedNormalMatrix : null,
                viewportX: skinnedDfm ? 0.0f : -1.0f,
                viewportY: skinnedDfm ? 0.0f : -1.0f,
                viewportSize: skinnedDfm ? 1.0f : 0.25f,
                outputIsSrgb: readbackIsSrgb,
                materialAnimationOverride: realMaterialAnimation,
                surfaceUvChannel: realSurfaceUvChannel);
            if (testPbrAlphaShadow)
            {
                ClearShadowDepth(commandBuffer, shadowDepthTexture, 1.0f);
                ExecuteProductionPbrDraw(commandBuffer, alphaCasterPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, 16, 16, alphaCasterShaderOwner!, materialTexture: alphaCutoutTexture, alphaTest: true,
                    depthStencilTexture: shadowDepthTexture, viewportX: 0.0f, viewportY: 0.0f,
                    viewportSize: 1.0f);
                Console.WriteLine("Rendered the alpha-tested production DEPTH_ONLY caster into the sampleable shadow map.");
                // The caster spans the whole map: left texels are opaque at depth 0.5,
                // right texels remain clear. Keep receiver geometry in the same world
                // position so its projected shadow coordinates line up with the caster.
                ExecuteProductionPbrDraw(commandBuffer, shadowPbrPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, width, height, shadowPbrShaderOwner!, shadowed: true,
                    shadowDepthTexture: shadowDepthTexture, shadowTexelSize: 1.0f / 16.0f,
                    viewportX: 0.39f, worldMatrix: Matrix4x4.CreateTranslation(0.25f, 0.0f, 0.1f), outputIsSrgb: readbackIsSrgb);
                ExecuteProductionPbrDraw(commandBuffer, shadowPbrPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, width, height, shadowPbrShaderOwner!, shadowed: true,
                    shadowDepthTexture: shadowDepthTexture, shadowTexelSize: 1.0f / 16.0f,
                    viewportX: 0.70f, worldMatrix: Matrix4x4.CreateTranslation(-0.25f, 0.0f, 0.1f), outputIsSrgb: readbackIsSrgb);
            }
            else
            {
                ClearShadowDepth(commandBuffer, shadowDepthTexture, 0.6f);
                ExecuteProductionPbrDraw(commandBuffer, shadowPbrPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, width, height, shadowPbrShaderOwner!, shadowed: true,
                    shadowDepthTexture: shadowDepthTexture, viewportX: 0.39f, materialDiffuse: realMaterialDiffuse,
                    materialTexture: realDiffuseTexture != IntPtr.Zero ? realDiffuseTexture : pbrDiffuseTexture,
                    alphaTest: realMaterialAlphaTest,
                    realIndexBuffer: realVmeshVertices == null ? IntPtr.Zero : indexBuffer,
                    realIndexCount: realVmeshIndexCount, realBaseVertex: realVmeshBaseVertex,
                    boneStorageBuffer: boneStorageBuffer,
                    realVertexCount: skinnedDfm ? skinnedVertexCount : 0,
                    worldMatrix: skinnedDfm ? skinnedWorld : null,
                    normalMatrix: skinnedDfm ? skinnedNormalMatrix : null,
                    outputIsSrgb: readbackIsSrgb);
                ClearShadowDepth(commandBuffer, shadowDepthTexture, 0.4f);
                ExecuteProductionPbrDraw(commandBuffer, shadowPbrPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, width, height, shadowPbrShaderOwner!, shadowed: true,
                    shadowDepthTexture: shadowDepthTexture, viewportX: 0.70f, materialDiffuse: realMaterialDiffuse,
                    materialTexture: realDiffuseTexture != IntPtr.Zero ? realDiffuseTexture : pbrDiffuseTexture,
                    alphaTest: realMaterialAlphaTest,
                    realIndexBuffer: realVmeshVertices == null ? IntPtr.Zero : indexBuffer,
                    realIndexCount: realVmeshIndexCount, realBaseVertex: realVmeshBaseVertex,
                    boneStorageBuffer: boneStorageBuffer,
                    realVertexCount: skinnedDfm ? skinnedVertexCount : 0,
                    worldMatrix: skinnedDfm ? skinnedWorld : null,
                    normalMatrix: skinnedDfm ? skinnedNormalMatrix : null,
                    outputIsSrgb: readbackIsSrgb);
            }

            if (testPbrSpotlight)
            {
                ExecuteProductionPbrDraw(commandBuffer, pbrPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, width, height, pbrShaderOwner!,
                    materialTexture: realDiffuseTexture != IntPtr.Zero ? realDiffuseTexture : pbrDiffuseTexture,
                    spotlight: true, spotlightDirection: new Vector3(0.0f, 0.0f, -1.0f),
                    viewportX: 0.04f, viewportY: 0.35f, outputIsSrgb: readbackIsSrgb);
                ExecuteProductionPbrDraw(commandBuffer, pbrPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, width, height, pbrShaderOwner!,
                    materialTexture: realDiffuseTexture != IntPtr.Zero ? realDiffuseTexture : pbrDiffuseTexture,
                    spotlight: true, spotlightDirection: new Vector3(0.0f, 0.0f, 1.0f),
                    viewportX: 0.70f, viewportY: 0.35f, outputIsSrgb: readbackIsSrgb);
                ExecuteProductionLegacySpotlightDraw(commandBuffer, legacySpotlightPipeline,
                    vertexBuffer, pbrDiffuseTexture, normalSampler, colorTargets, width, height,
                    legacyShaderOwner!, new Vector3(0.0f, 0.0f, -1.0f), 0.04f, 0.65f);
                ExecuteProductionLegacySpotlightDraw(commandBuffer, legacySpotlightPipeline,
                    vertexBuffer, pbrDiffuseTexture, normalSampler, colorTargets, width, height,
                    legacyShaderOwner!, new Vector3(0.0f, 0.0f, 1.0f), 0.70f, 0.65f);
            }

            if (testPbrTransparency)
            {
                colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
                {
                    texture = dfmReadbackTexture,
                    clear_color = new SDL3.SDL_FColor { r = 0.0f, g = 0.0f, b = 0.0f, a = 1.0f },
                    load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                    store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
                };
                renderPass = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, 1, IntPtr.Zero);
                if (renderPass == IntPtr.Zero)
                    throw Failure("Beginning the SDL_GPU PBR transparency clear pass failed");
                SDL3.SDL_EndGPURenderPass(renderPass);
                renderPass = IntPtr.Zero;

                ExecuteProductionPbrDraw(commandBuffer, pbrPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, width, height, pbrShaderOwner!,
                    materialTexture: pbrDiffuseTexture, spotlight: true,
                    spotlightDirection: new Vector3(0.0f, 0.0f, -1.0f),
                    viewportX: 0.04f, viewportY: 0.25f, opacity: 1.0f,
                    outputIsSrgb: readbackIsSrgb);
                ExecuteProductionPbrDraw(commandBuffer, pbrPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, width, height, pbrShaderOwner!,
                    materialTexture: pbrDiffuseTexture, spotlight: true,
                    spotlightDirection: new Vector3(0.0f, 0.0f, -1.0f),
                    viewportX: 0.70f, viewportY: 0.25f, opacity: 0.5f,
                    outputIsSrgb: readbackIsSrgb);
            }

            if (pbrHdrPipeline != IntPtr.Zero)
            {
                colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
                {
                    texture = hdrSceneTexture,
                    clear_color = new SDL3.SDL_FColor { r = 0.0f, g = 0.0f, b = 0.0f, a = 1.0f },
                    load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                    store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
                };
                renderPass = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, 1, IntPtr.Zero);
                if (renderPass == IntPtr.Zero)
                    throw Failure("Beginning the production PBR HDR clear pass failed");
                SDL3.SDL_EndGPURenderPass(renderPass);
                renderPass = IntPtr.Zero;

                ExecuteProductionPbrDraw(commandBuffer, pbrHdrPipeline, vertexBuffer, diffuseTexture,
                    normalSampler, colorTargets, width, height, pbrShaderOwner!,
                    materialDiffuse: realMaterialDiffuse,
                    materialTexture: realDiffuseTexture != IntPtr.Zero ? realDiffuseTexture : pbrDiffuseTexture,
                    normalTexture: realNormalTexture, roughnessTexture: realRoughnessTexture,
                    metallicTexture: realMetallicTexture, normalStrength: realNormalStrength,
                    roughness: realRoughness, metallic: realMetallic,
                    outputIsSrgb: true);
            }

            if (skinnedDfm)
            {
                colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
                {
                    texture = dfmReadbackTexture,
                    clear_color = new SDL3.SDL_FColor { r = 0.0f, g = 0.0f, b = 0.0f, a = 1.0f },
                    load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                    store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
                };
                renderPass = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, 1, IntPtr.Zero);
                if (renderPass == IntPtr.Zero)
                    throw Failure("Beginning the readable SDL_GPU DFM target clear pass failed");
                SDL3.SDL_EndGPURenderPass(renderPass);
                renderPass = IntPtr.Zero;

                copyPass = SDL3.SDL_BeginGPUCopyPass(commandBuffer);
                if (copyPass == IntPtr.Zero)
                    throw Failure("Beginning the SDL_GPU readable-target clear probe failed");
                var clearProbe = new SDL3.SDL_GPUTextureRegion
                {
                    texture = dfmReadbackTexture, mip_level = 0, layer = 0,
                    x = width / 2, y = height / 2, z = 0, w = 1, h = 1, d = 1
                };
                var clearProbeDestination = new SDL3.SDL_GPUTextureTransferInfo
                {
                    transfer_buffer = readbackBuffer, offset = 48, pixels_per_row = 0, rows_per_layer = 0
                };
                SDL3.SDL_DownloadFromGPUTexture(copyPass, clearProbe, clearProbeDestination);
                SDL3.SDL_EndGPUCopyPass(copyPass);
                copyPass = IntPtr.Zero;

                ExecuteProductionPbrDraw(commandBuffer, dfmReadbackPipeline, dfmReadbackVertexBuffer, diffuseTexture, normalSampler,
                    colorTargets, width, height, dfmReadbackShaderOwner!, materialDiffuse: realMaterialDiffuse,
                    materialTexture: pbrDiffuseTexture,
                    alphaTest: realMaterialAlphaTest,
                    realVertexCount: skinnedVertexCount,
                    worldMatrix: Matrix4x4.Identity, normalMatrix: Matrix4x4.Identity,
                    viewportX: 0.0f, viewportY: 0.0f, viewportSize: 1.0f,
                    outputIsSrgb: false);

                // Keep the CPU-shaped probe above as a shader/readback control, then
                // clear it so the production material draw is independently visible.
                // Captures and coverage samples must come from the NAP DFM geometry.
                colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
                {
                    texture = dfmReadbackTexture,
                    clear_color = new SDL3.SDL_FColor { r = 0.0f, g = 0.0f, b = 0.0f, a = 1.0f },
                    load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                    store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
                };
                renderPass = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, 1, IntPtr.Zero);
                if (renderPass == IntPtr.Zero)
                    throw Failure("Beginning the real SDL_GPU DFM material target clear pass failed");
                SDL3.SDL_EndGPURenderPass(renderPass);
                renderPass = IntPtr.Zero;

                ExecuteProductionPbrDraw(commandBuffer, pbrPipeline, vertexBuffer, diffuseTexture, normalSampler,
                    colorTargets, width, height, pbrShaderOwner!, materialDiffuse: realMaterialDiffuse,
                    materialTexture: realDiffuseTexture != IntPtr.Zero ? realDiffuseTexture : pbrDiffuseTexture,
                    normalTexture: realNormalTexture, roughnessTexture: realRoughnessTexture,
                    metallicTexture: realMetallicTexture, normalStrength: realNormalStrength,
                    roughness: realRoughness, metallic: realMetallic,
                    alphaTest: realMaterialAlphaTest,
                    boneStorageBuffer: boneStorageBuffer, realVertexCount: skinnedVertexCount,
                    worldMatrix: skinnedWorld, normalMatrix: skinnedNormalMatrix,
                    viewportX: 0.0f, viewportY: 0.0f, viewportSize: 1.0f,
                    outputIsSrgb: false, materialAnimationOverride: realMaterialAnimation,
                    surfaceUvChannel: realSurfaceUvChannel);
                Console.WriteLine($"Rendered the real skinned DFM material with production PBR, bone data, UV{realSurfaceUvChannel} surface maps, and MaterialAnim={(realMaterialAnimation.HasValue ? "injected" : "identity")}; subsequent coverage and capture read back this draw.");

                if (dfmCopyTargetControl)
                {
                    colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
                    {
                        texture = dfmReadbackTexture,
                        clear_color = new SDL3.SDL_FColor { r = 0.0f, g = 0.0f, b = 0.0f, a = 1.0f },
                        load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                        store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
                    };
                    renderPass = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, 1, IntPtr.Zero);
                    if (renderPass == IntPtr.Zero)
                        throw Failure("Beginning the SDL_GPU DFM copy-control pass failed");
                    SDL3.SDL_BindGPUGraphicsPipeline(renderPass, dfmCopyTargetPipeline);
                    vertexBindings[0].buffer = copyVertexBuffer;
                    vertexBindings[0].offset = (uint)(3 * 8 * sizeof(float));
                    SDL3.SDL_BindGPUVertexBuffers(renderPass, 0, vertexBindings, 1);
                    textureBindings[0] = new SDL3.SDL_GPUTextureSamplerBinding
                    {
                        texture = hdrSceneTexture,
                        sampler = normalSampler
                    };
                    SDL3.SDL_BindGPUFragmentSamplers(renderPass, 0, textureBindings, 1);
                    SDL3.SDL_DrawGPUPrimitives(renderPass, 3, 1, 0, 0);
                    SDL3.SDL_EndGPURenderPass(renderPass);
                    renderPass = IntPtr.Zero;
                    Console.WriteLine("Rendered the established SDL_GPU copy shader into the readable DFM target as an independent target/pass/readback control.");
                }
            }

            if (fvfTargetControl)
            {
                colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
                {
                    texture = dfmReadbackTexture,
                    load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
                    store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
                };
                renderPass = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, 1, IntPtr.Zero);
                if (renderPass == IntPtr.Zero)
                    throw Failure("Beginning the SDL_GPU direct FVF target-control pass failed");
                SDL3.SDL_BindGPUGraphicsPipeline(renderPass, fvfControlPipeline);
                SDL3.SDL_SetGPUViewport(renderPass, new SDL3.SDL_GPUViewport
                {
                    x = 0, y = 0, w = width, h = height, min_depth = 0, max_depth = 1
                });
                vertexBindings[0].buffer = vertexBuffer;
                vertexBindings[0].offset = (uint)(3 * 8 * sizeof(float));
                SDL3.SDL_BindGPUVertexBuffers(renderPass, 0, vertexBindings, 1);
                var fvfControlTexture = fvfHdrTextureControl ? hdrSceneTexture :
                    fvfPbrTextureControl ? pbrDiffuseTexture : diffuseTexture;
                var fvfControlTextureName = fvfHdrTextureControl ? "HDR RGBA16F" :
                    fvfPbrTextureControl ? "RGBA8 fixture" : "BC5 normal";
                textureBindings[0] = new SDL3.SDL_GPUTextureSamplerBinding
                {
                    texture = fvfControlTexture,
                    sampler = normalSampler
                };
                SDL3.SDL_BindGPUFragmentSamplers(renderPass, 0, textureBindings, 1);
                SDL3.SDL_DrawGPUPrimitives(renderPass, 3, 1, 0, 0);
                SDL3.SDL_EndGPURenderPass(renderPass);
                renderPass = IntPtr.Zero;
                Console.WriteLine($"Direct FVF texture-source control bound {fvfControlTextureName}.");
                Console.WriteLine(fvfHdrTextureControl
                    ? "Rendered the direct FVF3 shader from the HDR scene texture into the readable target."
                    : "Rendered a direct FVF3 diagnostic shader draw into the readable target.");
            }

            colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
            {
                texture = swapchainTexture,
                clear_color = new SDL3.SDL_FColor { r = 0.0f, g = 0.0f, b = 0.0f, a = 1.0f },
                load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
            };
            renderPass = SDL3.SDL_BeginGPURenderPass(commandBuffer, colorTargets, 1, IntPtr.Zero);
            if (renderPass == IntPtr.Zero)
                throw Failure("Beginning the SDL_GPU smoke presentation-copy pass failed");
            SDL3.SDL_BindGPUGraphicsPipeline(renderPass, copyPipeline);
            vertexBindings[0].buffer = copyVertexBuffer != IntPtr.Zero ? copyVertexBuffer : vertexBuffer;
            vertexBindings[0].offset = (uint)(3 * 8 * sizeof(float));
            SDL3.SDL_BindGPUVertexBuffers(renderPass, 0, vertexBindings, 1);
            textureBindings[0] = new SDL3.SDL_GPUTextureSamplerBinding
            {
                texture = dfmReadbackTexture,
                sampler = normalSampler
            };
            SDL3.SDL_BindGPUFragmentSamplers(renderPass, 0, textureBindings, 1);
            SDL3.SDL_DrawGPUPrimitives(renderPass, 3, 1, 0, 0);
            SDL3.SDL_EndGPURenderPass(renderPass);
            renderPass = IntPtr.Zero;

            copyPass = SDL3.SDL_BeginGPUCopyPass(commandBuffer);
            if (copyPass == IntPtr.Zero)
                throw Failure("Beginning the SDL_GPU pixel readback pass failed");
            var centerPixel = new SDL3.SDL_GPUTextureRegion
            {
                texture = dfmReadbackTexture,
                mip_level = 0,
                layer = 0,
                x = width / 2,
                y = height / 2,
                z = 0,
                w = 1,
                h = 1,
                d = 1
            };
            var pixelDestination = new SDL3.SDL_GPUTextureTransferInfo
            {
                transfer_buffer = readbackBuffer,
                offset = 0,
                pixels_per_row = 0,
                rows_per_layer = 0
            };
            SDL3.SDL_DownloadFromGPUTexture(copyPass, centerPixel, pixelDestination);
            if (capturePath != null)
            {
                var fullFrame = new SDL3.SDL_GPUTextureRegion
                {
                    texture = dfmReadbackTexture,
                    mip_level = 0,
                    layer = 0,
                    x = 0,
                    y = 0,
                    z = 0,
                    w = width,
                    h = height,
                    d = 1
                };
                var fullFrameDestination = new SDL3.SDL_GPUTextureTransferInfo
                {
                    transfer_buffer = readbackBuffer,
                    offset = 56,
                    pixels_per_row = width,
                    rows_per_layer = height
                };
                SDL3.SDL_DownloadFromGPUTexture(copyPass, fullFrame, fullFrameDestination);
            }
            var pbrPixel = centerPixel;
            var pbrSampleX = 0.165f;
            var pbrSampleY = 0.165f;
            var viewportLocalX = 0.125f;
            var viewportLocalY = 0.125f;
            if (realVmeshCoverageTriangle is { Length: >= 6 })
            {
                var ndcX = (realVmeshCoverageTriangle[0] + realVmeshCoverageTriangle[2] +
                            realVmeshCoverageTriangle[4]) / 3f;
                var ndcY = (realVmeshCoverageTriangle[1] + realVmeshCoverageTriangle[3] +
                            realVmeshCoverageTriangle[5]) / 3f;
                var normalizedX = ndcX * 0.5f + 0.5f;
                var normalizedY = 1.0f - (ndcY * 0.5f + 0.5f);
                viewportLocalX = normalizedX * 0.25f;
                viewportLocalY = normalizedY * 0.25f;
                pbrSampleX = skinnedDfm ? normalizedX : 0.04f + viewportLocalX;
                pbrSampleY = skinnedDfm ? normalizedY : 0.04f + viewportLocalY;
            }
            pbrPixel.x = (uint)(width * (testPbrTransparency ? 0.165f : pbrSampleX));
            pbrPixel.y = (uint)(height * (testPbrTransparency ? 0.375f : pbrSampleY));
            pixelDestination.offset = 4;
            SDL3.SDL_DownloadFromGPUTexture(copyPass, pbrPixel, pixelDestination);
            if (pbrHdrPipeline != IntPtr.Zero)
            {
                var hdrPbrPixel = pbrPixel;
                hdrPbrPixel.texture = hdrSceneTexture;
                pixelDestination.offset = 28;
                SDL3.SDL_DownloadFromGPUTexture(copyPass, hdrPbrPixel, pixelDestination);
            }
            var visibleShadowPixel = pbrPixel;
            visibleShadowPixel.x = testPbrAlphaShadow
                ? (uint)(width * (0.39f + (0.5f + 0.25f * 0.5f) * 0.25f))
                : (uint)(width * (0.39f + viewportLocalX));
            visibleShadowPixel.y = (uint)(height * (0.04f + viewportLocalY));
            pixelDestination.offset = 8;
            SDL3.SDL_DownloadFromGPUTexture(copyPass, visibleShadowPixel, pixelDestination);
            var shadowPixel = pbrPixel;
            shadowPixel.x = testPbrAlphaShadow
                ? (uint)(width * (0.70f + (0.5f - 0.25f * 0.5f) * 0.25f))
                : (uint)(width * (0.70f + viewportLocalX));
            shadowPixel.y = (uint)(height * (0.04f + viewportLocalY));
            pixelDestination.offset = 12;
            SDL3.SDL_DownloadFromGPUTexture(copyPass, shadowPixel, pixelDestination);
            if (testPbrSpotlight)
            {
                var spotlightPixel = centerPixel;
                spotlightPixel.x = (uint)(width * 0.165f);
                spotlightPixel.y = (uint)(height * 0.475f);
                pixelDestination.offset = 16;
                SDL3.SDL_DownloadFromGPUTexture(copyPass, spotlightPixel, pixelDestination);
                spotlightPixel.x = (uint)(width * 0.825f);
                pixelDestination.offset = 20;
                SDL3.SDL_DownloadFromGPUTexture(copyPass, spotlightPixel, pixelDestination);
                spotlightPixel.x = (uint)(width * 0.165f);
                spotlightPixel.y = (uint)(height * 0.775f);
                pixelDestination.offset = 32;
                SDL3.SDL_DownloadFromGPUTexture(copyPass, spotlightPixel, pixelDestination);
                spotlightPixel.x = (uint)(width * 0.825f);
                pixelDestination.offset = 36;
                SDL3.SDL_DownloadFromGPUTexture(copyPass, spotlightPixel, pixelDestination);
            }
            if (testPbrTransparency)
            {
                var translucentPixel = centerPixel;
                translucentPixel.x = (uint)(width * 0.825f);
                translucentPixel.y = (uint)(height * 0.375f);
                pixelDestination.offset = 20;
                SDL3.SDL_DownloadFromGPUTexture(copyPass, translucentPixel, pixelDestination);
            }
            if (testPbrAlphaShadow)
            {
                var opaqueDepthPixel = new SDL3.SDL_GPUTextureRegion
                {
                    texture = shadowDepthTexture, mip_level = 0, layer = 0,
                    x = 6, y = 8, z = 0, w = 1, h = 1, d = 1
                };
                var transparentDepthPixel = opaqueDepthPixel;
                transparentDepthPixel.x = 10;
                pixelDestination.offset = 24;
                SDL3.SDL_DownloadFromGPUTexture(copyPass, opaqueDepthPixel, pixelDestination);
                pixelDestination.offset = 28;
                SDL3.SDL_DownloadFromGPUTexture(copyPass, transparentDepthPixel, pixelDestination);
            }
            if (fvfTargetControl)
            {
                var controlPixel = centerPixel;
                controlPixel.x = width / 2;
                controlPixel.y = height / 2;
                pixelDestination.offset = 52;
                SDL3.SDL_DownloadFromGPUTexture(copyPass, controlPixel, pixelDestination);
            }
            if (realVmeshVertices != null || skinnedDfm)
            {
                // Sample three interior barycentric points as well as the center:
                // a real triangle's normal/UV response can legitimately match the
                // clear color at one pixel, so one readback is not a coverage proof.
                ReadOnlySpan<Vector3> weights =
                [
                    new Vector3(0.60f, 0.20f, 0.20f),
                    new Vector3(0.20f, 0.60f, 0.20f),
                    new Vector3(0.20f, 0.20f, 0.60f)
                ];
                for (var i = 0; i < weights.Length; i++)
                {
                    var w = weights[i];
                    var triangle = realVmeshCoverageTriangle!;
                    var ndcX = triangle[0] * w.X + triangle[2] * w.Y + triangle[4] * w.Z;
                    var ndcY = triangle[1] * w.X + triangle[3] * w.Y + triangle[5] * w.Z;
                    var normalizedY = 1.0f - (ndcY * 0.5f + 0.5f);
                    var probeViewportOriginX = skinnedDfm ? 0.0f : 0.04f;
                    var probeViewportOriginY = skinnedDfm ? 0.0f : 0.04f;
                    var probeViewportSize = skinnedDfm ? 1.0f : 0.25f;
                    var sample = centerPixel;
                    sample.x = (uint)Math.Clamp((probeViewportOriginX + (ndcX * 0.5f + 0.5f) * probeViewportSize) * width,
                        0, width - 1);
                    sample.y = (uint)Math.Clamp((probeViewportOriginY + normalizedY * probeViewportSize) * height,
                        0, height - 1);
                    pixelDestination.offset = (uint)(16 + i * 4);
                    SDL3.SDL_DownloadFromGPUTexture(copyPass, sample, pixelDestination);
                }
            }
            SDL3.SDL_EndGPUCopyPass(copyPass);
            copyPass = IntPtr.Zero;

            fence = gpuFrame.SubmitAndAcquireFence();
            commandBuffer = IntPtr.Zero;
            Span<IntPtr> fences = stackalloc IntPtr[1];
            fences[0] = fence;
            if (!SDL3.SDL_WaitForGPUFences(device, true, fences, 1))
                throw Failure("Waiting for SDL_GPU pixel readback failed");
            var mappedPixel = SDL3.SDL_MapGPUTransferBuffer(device, readbackBuffer, false);
            if (mappedPixel == IntPtr.Zero)
                throw Failure("Mapping the SDL_GPU pixel readback buffer failed");
            if (skinnedDfm && (Marshal.ReadByte(mappedPixel, 48) > 2 || Marshal.ReadByte(mappedPixel, 49) > 2 ||
                               Marshal.ReadByte(mappedPixel, 50) > 2 || Marshal.ReadByte(mappedPixel, 51) < 240))
                throw new InvalidOperationException(
                    $"SDL_GPU readable DFM target clear probe was invalid: " +
                    $"({Marshal.ReadByte(mappedPixel, 48)}, {Marshal.ReadByte(mappedPixel, 49)}, " +
                    $"{Marshal.ReadByte(mappedPixel, 50)}, {Marshal.ReadByte(mappedPixel, 51)}); expected opaque black.");
            var prePbrR = Marshal.ReadByte(mappedPixel, 32);
            var prePbrG = Marshal.ReadByte(mappedPixel, 33);
            var prePbrB = Marshal.ReadByte(mappedPixel, 34);
            var prePbrA = Marshal.ReadByte(mappedPixel, 35);
            var prePbrCenterR = Marshal.ReadByte(mappedPixel, 36);
            var prePbrCenterG = Marshal.ReadByte(mappedPixel, 37);
            var prePbrCenterB = Marshal.ReadByte(mappedPixel, 38);
            var prePbrCenterA = Marshal.ReadByte(mappedPixel, 39);
            var sceneProbeHalf = new ReadOnlySpan<Half>((void*)IntPtr.Add(mappedPixel, 40), 4);
            var fixtureR = Marshal.ReadByte(mappedPixel, 48);
            var fixtureG = Marshal.ReadByte(mappedPixel, 49);
            var fixtureB = Marshal.ReadByte(mappedPixel, 50);
            var fixtureA = Marshal.ReadByte(mappedPixel, 51);
            Console.WriteLine($"SDL_GPU pre-PBR probes: readable corner=({prePbrR},{prePbrG},{prePbrB},{prePbrA}), " +
                              $"center=({prePbrCenterR},{prePbrCenterG},{prePbrCenterB},{prePbrCenterA}), " +
                              $"HDR scene=({(float)sceneProbeHalf[0]:F3},{(float)sceneProbeHalf[1]:F3}," +
                              $"{(float)sceneProbeHalf[2]:F3},{(float)sceneProbeHalf[3]:F3}), " +
                              $"uploaded RGBA fixture=({fixtureR},{fixtureG},{fixtureB},{fixtureA}).");
            if (fvfTargetControl)
                Console.WriteLine($"SDL_GPU direct FVF target probe: ({Marshal.ReadByte(mappedPixel, 52)}," +
                                  $"{Marshal.ReadByte(mappedPixel, 53)},{Marshal.ReadByte(mappedPixel, 54)},{Marshal.ReadByte(mappedPixel, 55)}).");
            var channel0 = Marshal.ReadByte(mappedPixel);
            var green = Marshal.ReadByte(mappedPixel, 1);
            var channel2 = Marshal.ReadByte(mappedPixel, 2);
            var alpha = Marshal.ReadByte(mappedPixel, 3);
            var isBgra = readbackFormat is SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM or
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM_SRGB;
            var isSrgb = readbackFormat is SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM_SRGB or
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM_SRGB;
            var expectedRed = copyFixtureTextureControl
                ? ToOutputByte(AcesFitted(204f / 255f), isSrgb)
                : ToOutputByte(AcesFitted(1.6f), isSrgb);
            var expectedGreen = copyFixtureTextureControl
                ? ToOutputByte(AcesFitted(153f / 255f), isSrgb)
                : ToOutputByte(AcesFitted(1.2f), isSrgb);
            var expectedBlue = copyFixtureTextureControl
                ? (byte)0
                : ToOutputByte(AcesFitted(2.0f * (0.5f + 0.5f * MathF.Sqrt(0.6f))), isSrgb);
            var red = isBgra ? channel2 : channel0;
            var blue = isBgra ? channel0 : channel2;
            if (capturePath != null)
            {
                var frame = new byte[checked((int)(width * height * 4))];
                Marshal.Copy(IntPtr.Add(mappedPixel, 56), frame, 0, frame.Length);
                WritePpmCapture(capturePath, frame, width, height, isBgra);
            }
            if (!testPbrTransparency && realVmeshVertices == null && !skinnedDfm)
            {
                if (alpha < 240 || Math.Abs(red - expectedRed) > 24 ||
                    Math.Abs(green - expectedGreen) > 24 || Math.Abs(blue - expectedBlue) > 24)
                    throw new InvalidOperationException(
                        $"SDL_GPU sampled texture center pixel mismatch for {swapchainFormat}: " +
                        $"({red}, {green}, {blue}, {alpha}); expected approximately " +
                        $"({expectedRed}, {expectedGreen}, {expectedBlue}, 255).");
            }
            else if (!skinnedDfm && alpha < 240)
                throw new InvalidOperationException(
                    $"SDL_GPU real VMesh center pixel was not opaque for {swapchainFormat}: " +
                    $"({red}, {green}, {blue}, {alpha}).");

            var pbrChannel0 = Marshal.ReadByte(mappedPixel, 4);
            var pbrGreen = Marshal.ReadByte(mappedPixel, 5);
            var pbrChannel2 = Marshal.ReadByte(mappedPixel, 6);
            var pbrAlpha = Marshal.ReadByte(mappedPixel, 7);
            var pbrRed = isBgra ? pbrChannel2 : pbrChannel0;
            var pbrBlue = isBgra ? pbrChannel0 : pbrChannel2;
            // PBR output is display-encoded by the shader for UNORM targets and
            // by the hardware for sRGB targets, so both should match sRGB bytes.
            var expectedPbrRed = ToOutputByte(0.58f, true);
            var expectedPbrGreen = ToOutputByte(0.306f, true);
            var alphaMaskSampleDiscarded = realMaterialAlphaTest && realVmeshVertices != null && pbrAlpha < 16;
            var productionPbrPixelMismatch = realMaterialAlphaTest
                ? !alphaMaskSampleDiscarded
                : pbrAlpha < 240 ||
                  (skinnedDfm && !dfmCopyTargetControl && pbrRed + pbrGreen + pbrBlue < 24) ||
                  (!testPbrSpotlight && !testPbrTransparency && !skinnedDfm && realVmeshVertices == null &&
                   (Math.Abs(pbrRed - expectedPbrRed) > 32 ||
                    Math.Abs(pbrGreen - expectedPbrGreen) > 32 || pbrBlue > 24)) ||
                  (realVmeshVertices != null && pbrRed + pbrGreen + pbrBlue < 24);
            if (productionPbrPixelMismatch)
                throw new InvalidOperationException(
                    $"SDL_GPU production PBR pixel check failed for {swapchainFormat}: " +
                    $"({pbrRed}, {pbrGreen}, {pbrBlue}, {pbrAlpha})" +
                    (realMaterialAlphaTest
                        ? "; the selected alpha-mask sample was not discarded by the production PBR shader."
                        : !skinnedDfm && realVmeshVertices == null
                        ? $"; expected approximately ({expectedPbrRed}, {expectedPbrGreen}, 0, 255)."
                        : "; expected an opaque production material draw."));
            if (alphaMaskSampleDiscarded)
                Console.WriteLine($"Production PBR alpha-mask readback passed: sampled transparent texel discarded ({pbrRed},{pbrGreen},{pbrBlue},{pbrAlpha}); opaque geometry coverage is checked separately.");
            if (pbrHdrPipeline != IntPtr.Zero)
            {
                var hdrPixel = new ReadOnlySpan<Half>((void*)IntPtr.Add(mappedPixel, 28), 4);
                var expectedHdrRed = SrgbToLinear(pbrRed / 255f);
                var expectedHdrGreen = SrgbToLinear(pbrGreen / 255f);
                var expectedHdrBlue = SrgbToLinear(pbrBlue / 255f);
                var hdrRed = (float)hdrPixel[0];
                var hdrGreen = (float)hdrPixel[1];
                var hdrBlue = (float)hdrPixel[2];
                var hdrAlpha = (float)hdrPixel[3];
                if (MathF.Abs(hdrRed - expectedHdrRed) > 0.02f ||
                    MathF.Abs(hdrGreen - expectedHdrGreen) > 0.02f ||
                    MathF.Abs(hdrBlue - expectedHdrBlue) > 0.02f || MathF.Abs(hdrAlpha - 1f) > 0.01f)
                    throw new InvalidOperationException(
                        $"SDL_GPU production PBR HDR/LDR color-space mismatch for {swapchainFormat}: " +
                        $"LDR=({pbrRed}, {pbrGreen}, {pbrBlue}, {pbrAlpha}), " +
                        $"HDR=({hdrRed:F4}, {hdrGreen:F4}, {hdrBlue:F4}, {hdrAlpha:F4}); " +
                        "the linear HDR output must match decoding the LDR sRGB output.");
                Console.WriteLine(
                    $"PBR HDR/LDR color-space readback passed: LDR sRGB=({pbrRed}, {pbrGreen}, {pbrBlue}), " +
                    $"HDR linear=({hdrRed:F4}, {hdrGreen:F4}, {hdrBlue:F4}).");
            }
            var visibleShadowChannel0 = Marshal.ReadByte(mappedPixel, 8);
            var visibleShadowGreen = Marshal.ReadByte(mappedPixel, 9);
            var visibleShadowChannel2 = Marshal.ReadByte(mappedPixel, 10);
            var visibleShadowAlpha = Marshal.ReadByte(mappedPixel, 11);
            var visibleShadowRed = isBgra ? visibleShadowChannel2 : visibleShadowChannel0;
            var visibleShadowBlue = isBgra ? visibleShadowChannel0 : visibleShadowChannel2;
            var shadowChannel0 = Marshal.ReadByte(mappedPixel, 12);
            var shadowGreen = Marshal.ReadByte(mappedPixel, 13);
            var shadowChannel2 = Marshal.ReadByte(mappedPixel, 14);
            var shadowAlpha = Marshal.ReadByte(mappedPixel, 15);
            var shadowRed = isBgra ? shadowChannel2 : shadowChannel0;
            var shadowBlue = isBgra ? shadowChannel0 : shadowChannel2;
            if (testPbrAlphaShadow || !testPbrTransparency)
                Console.WriteLine($"Production PBR shadow readback: visible=({visibleShadowRed},{visibleShadowGreen},{visibleShadowBlue},{visibleShadowAlpha}), " +
                                  $"occluded=({shadowRed},{shadowGreen},{shadowBlue},{shadowAlpha}), alphaCaster={testPbrAlphaShadow}.");
            if (testPbrAlphaShadow)
            {
                var opaqueDepth = Marshal.PtrToStructure<float>(IntPtr.Add(mappedPixel, 24));
                var transparentDepth = Marshal.PtrToStructure<float>(IntPtr.Add(mappedPixel, 28));
                Console.WriteLine($"Production PBR alpha-shadow probes: transparent=({visibleShadowRed},{visibleShadowGreen},{visibleShadowBlue}; depth={transparentDepth:F3}), " +
                                  $"opaque=({shadowRed},{shadowGreen},{shadowBlue}; depth={opaqueDepth:F3}).");
            }
            if (!testPbrTransparency && realVmeshVertices == null && !skinnedDfm && (visibleShadowAlpha < 240 ||
                visibleShadowRed + visibleShadowGreen + visibleShadowBlue < 50))
                throw new InvalidOperationException(
                    $"SDL_GPU production PBR shadow visibility pixel was not lit for {swapchainFormat}: " +
                    $"({visibleShadowRed}, {visibleShadowGreen}, {visibleShadowBlue}, {visibleShadowAlpha}); " +
                    "expected a lit pixel when the depth map is clear.");
            var alphaShadowNotDarker = testPbrAlphaShadow &&
                shadowRed + shadowGreen + shadowBlue >=
                (visibleShadowRed + visibleShadowGreen + visibleShadowBlue) * 2 / 3;
            if (!testPbrTransparency && realVmeshVertices == null && !skinnedDfm &&
                (shadowAlpha < 240 || (testPbrAlphaShadow
                    ? alphaShadowNotDarker
                    : shadowRed > 40 || shadowGreen > 40 || shadowBlue > 40)))
                throw new InvalidOperationException(
                    $"SDL_GPU production PBR shadow pixel was not occluded for {swapchainFormat}: " +
                    $"({shadowRed}, {shadowGreen}, {shadowBlue}, {shadowAlpha}); " +
                    (testPbrAlphaShadow
                        ? "expected the opaque alpha-caster receiver to be darker than the transparent receiver."
                        : "expected a near-black pixel."));
            if (testPbrSpotlight)
            {
                var inCone0 = Marshal.ReadByte(mappedPixel, 16);
                var inConeGreen = Marshal.ReadByte(mappedPixel, 17);
                var inCone2 = Marshal.ReadByte(mappedPixel, 18);
                var inConeAlpha = Marshal.ReadByte(mappedPixel, 19);
                var outOfCone0 = Marshal.ReadByte(mappedPixel, 20);
                var outOfConeGreen = Marshal.ReadByte(mappedPixel, 21);
                var outOfCone2 = Marshal.ReadByte(mappedPixel, 22);
                var outOfConeAlpha = Marshal.ReadByte(mappedPixel, 23);
                var inConeRed = isBgra ? inCone2 : inCone0;
                var inConeBlue = isBgra ? inCone0 : inCone2;
                var outOfConeRed = isBgra ? outOfCone2 : outOfCone0;
                var outOfConeBlue = isBgra ? outOfCone0 : outOfCone2;
                var inConeLuma = inConeRed + inConeGreen + inConeBlue;
                var outOfConeLuma = outOfConeRed + outOfConeGreen + outOfConeBlue;
                if (inConeAlpha < 240 || outOfConeAlpha < 240 || inConeLuma < outOfConeLuma + 24)
                    throw new InvalidOperationException(
                        $"SDL_GPU PBR spotlight response failed for {swapchainFormat}: " +
                        $"in-cone ({inConeRed}, {inConeGreen}, {inConeBlue}, {inConeAlpha}), " +
                        $"out-of-cone ({outOfConeRed}, {outOfConeGreen}, {outOfConeBlue}, {outOfConeAlpha}); " +
                        "the front-facing aligned spotlight must illuminate the surface more strongly.");
                Console.WriteLine($"PBR spotlight readback passed: in-cone luma={inConeLuma}, " +
                                  $"out-of-cone luma={outOfConeLuma}.");
                var legacyIn = ReadPixelLuma(mappedPixel, 32, isBgra, out var legacyInAlpha);
                var legacyOut = ReadPixelLuma(mappedPixel, 36, isBgra, out var legacyOutAlpha);
                if (legacyInAlpha < 240 || legacyOutAlpha < 240 || legacyIn < legacyOut + 24)
                    throw new InvalidOperationException(
                        $"SDL_GPU legacy spotlight response failed for {swapchainFormat}: " +
                        $"in-cone luma={legacyIn}, out-of-cone luma={legacyOut}, " +
                        $"alpha=({legacyInAlpha}, {legacyOutAlpha}); " +
                        "the production Basic_FVF spotlight must illuminate its front-facing sample.");
                Console.WriteLine($"Legacy Basic_FVF spotlight readback passed: in-cone luma={legacyIn}, " +
                                  $"out-of-cone luma={legacyOut}.");
            }
            if (testPbrTransparency)
            {
                var opaqueRed = isBgra ? Marshal.ReadByte(mappedPixel, 6) : Marshal.ReadByte(mappedPixel, 4);
                var opaqueGreen = Marshal.ReadByte(mappedPixel, 5);
                var opaqueBlue = isBgra ? Marshal.ReadByte(mappedPixel, 4) : Marshal.ReadByte(mappedPixel, 6);
                var opaqueAlpha = Marshal.ReadByte(mappedPixel, 7);
                var translucentRed = isBgra ? Marshal.ReadByte(mappedPixel, 22) : Marshal.ReadByte(mappedPixel, 20);
                var translucentGreen = Marshal.ReadByte(mappedPixel, 21);
                var translucentBlue = isBgra ? Marshal.ReadByte(mappedPixel, 20) : Marshal.ReadByte(mappedPixel, 22);
                var translucentAlpha = Marshal.ReadByte(mappedPixel, 23);
                var opaqueLuma = opaqueRed + opaqueGreen + opaqueBlue;
                var translucentLuma = translucentRed + translucentGreen + translucentBlue;
                if (opaqueAlpha < 240 || translucentAlpha < 240 || opaqueLuma < 60 ||
                    translucentLuma < opaqueLuma * 0.35f || translucentLuma > opaqueLuma * 0.95f)
                    throw new InvalidOperationException(
                        $"SDL_GPU PBR alpha blend failed for {swapchainFormat}: " +
                        $"opaque=({opaqueRed}, {opaqueGreen}, {opaqueBlue}, {opaqueAlpha}), " +
                        $"50%-opacity=({translucentRed}, {translucentGreen}, {translucentBlue}, {translucentAlpha}); " +
                        "the translucent PBR draw must blend between the opaque surface and black clear.");
                Console.WriteLine($"PBR transparency readback passed: opaque luma={opaqueLuma}, " +
                                  $"50%-opacity luma={translucentLuma}.");
            }
            if (realVmeshVertices != null || skinnedDfm)
            {
                var clearRed = skinnedDfm ? 0 : ToOutputByte(AcesFitted(0.08f), isSrgb);
                var clearGreen = skinnedDfm ? 0 : ToOutputByte(AcesFitted(0.32f), isSrgb);
                var clearBlue = skinnedDfm ? 0 : ToOutputByte(AcesFitted(0.62f), isSrgb);
                var coveredSamples = 0;
                var sampleDescriptions = new string[3];
                var sampleDescriptionCount = 0;
                for (var offset = 0; offset < 28; offset += 4)
                {
                    if (offset is 4 or 8 or 12)
                        continue;
                    var sample0 = Marshal.ReadByte(mappedPixel, offset);
                    var sampleG = Marshal.ReadByte(mappedPixel, offset + 1);
                    var sample2 = Marshal.ReadByte(mappedPixel, offset + 2);
                    var sampleR = isBgra ? sample2 : sample0;
                    var sampleB = isBgra ? sample0 : sample2;
                    var distance = Math.Abs(sampleR - clearRed) + Math.Abs(sampleG - clearGreen) +
                                   Math.Abs(sampleB - clearBlue);
                    if (offset >= 16 && sampleDescriptionCount < sampleDescriptions.Length)
                        sampleDescriptions[sampleDescriptionCount++] =
                            $"({sampleR},{sampleG},{sampleB},{Marshal.ReadByte(mappedPixel, offset + 3)})";
                    if (Marshal.ReadByte(mappedPixel, offset + 3) >= 240 && distance >= 40)
                        coveredSamples++;
                }
                if (coveredSamples == 0)
                    throw new InvalidOperationException(
                        $"SDL_GPU real {(skinnedDfm ? "DFM" : "VMesh")} triangle did not change any interior sample from the scene clear " +
                        $"({clearRed}, {clearGreen}, {clearBlue}, 255).");
                Console.WriteLine($"Real {(skinnedDfm ? "DFM" : "VMesh")} coverage readback: {coveredSamples}/4 probes (screen center plus three triangle points) differ from clear.");
                if (skinnedDfm)
                    Console.WriteLine($"DFM production PBR triangle samples: {string.Join(' ', sampleDescriptions.ToArray())}.");
            }
            SDL3.SDL_UnmapGPUTransferBuffer(device, readbackBuffer);

            var drawDescription = skinnedDfm
                ? "real skinned DFM"
                : realVmeshVertices == null ? "synthetic" : "real complete VMesh draw";
            var surfaceDescription = skinnedDfm || realVmeshVertices != null
                ? realNormalDds != null ? "with NAP Surface maps" : "without supplemental Surface maps"
                : "with the synthetic BC5 normal map";
            Console.WriteLine($"Presented SDL_GPU {drawDescription} {surfaceDescription} through an RGBA16F target " +
                              $"and depth-tested pass at {width}x{height}; center sample ({red}, {green}, {blue}, {alpha}), " +
                              $"production PBR sample ({pbrRed}, {pbrGreen}, {pbrBlue}, {pbrAlpha}), " +
                              $"visible-shadow sample ({visibleShadowRed}, {visibleShadowGreen}, {visibleShadowBlue}, " +
                              $"{visibleShadowAlpha}) and shadowed PBR sample ({shadowRed}, {shadowGreen}, {shadowBlue}, " +
                              $"{shadowAlpha}) recorded; 16-bit indices, first-index offset and vertex offset were used.");
            Thread.Sleep(750);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
        finally
        {
            if (renderPass != IntPtr.Zero)
                SDL3.SDL_EndGPURenderPass(renderPass);
            if (copyPass != IntPtr.Zero)
                SDL3.SDL_EndGPUCopyPass(copyPass);
            try { gpuFrame?.Dispose(); }
            catch (Exception cleanupError) { Console.Error.WriteLine(cleanupError.Message); }
            try { uploadBatch?.Dispose(); }
            catch (Exception cleanupError) { Console.Error.WriteLine(cleanupError.Message); }
            if (device != IntPtr.Zero)
            {
                try
                {
                    RetireBuffer(ref vertexBufferOwner, ref vertexBuffer);
                    RetireBuffer(ref copyVertexBufferOwner, ref copyVertexBuffer);
                    RetireBuffer(ref indexBufferOwner, ref indexBuffer);
                    RetireBuffer(ref boneStorageBufferOwner, ref boneStorageBuffer);
                    RetireBuffer(ref dfmReadbackVertexBufferOwner, ref dfmReadbackVertexBuffer);
                    RetireBuffer(ref dfmReadbackBoneBufferOwner, ref dfmReadbackBoneBuffer);
                    if (alphaCutoutTextureOwner != null)
                    {
                        alphaCutoutTextureOwner.Dispose();
                        alphaCutoutTexture = IntPtr.Zero;
                    }
                    if (diffuseTextureOwner != null)
                    {
                        diffuseTextureOwner.Dispose();
                        diffuseTexture = IntPtr.Zero;
                    }
                    if (pbrDiffuseTextureOwner != null)
                    {
                        pbrDiffuseTextureOwner.Dispose();
                        pbrDiffuseTexture = IntPtr.Zero;
                    }
                    if (occludedTextureOwner != null)
                    {
                        occludedTextureOwner.Dispose();
                        occludedTexture = IntPtr.Zero;
                    }
                    RetireTexture(ref realDiffuseTextureOwner, ref realDiffuseTexture);
                    RetireTexture(ref realNormalTextureOwner, ref realNormalTexture);
                    RetireTexture(ref realRoughnessTextureOwner, ref realRoughnessTexture);
                    RetireTexture(ref realMetallicTextureOwner, ref realMetallicTexture);
                    RetireTexture(ref dfmReadbackTextureOwner, ref dfmReadbackTexture);
                    if (normalSamplerOwner != null)
                    {
                        normalSamplerOwner.Dispose();
                        normalSampler = IntPtr.Zero;
                    }
                    pipelineCache?.Dispose();
                    pipelineCache = null;
                    pipeline = IntPtr.Zero;
                    copyPipeline = IntPtr.Zero;
                    pbrPipeline = IntPtr.Zero;
                    legacySpotlightPipeline = IntPtr.Zero;
                    pbrHdrPipeline = IntPtr.Zero;
                    shadowPbrPipeline = IntPtr.Zero;
                    alphaCasterPipeline = IntPtr.Zero;
                    pbrShaderOwner?.Dispose();
                    pbrShaderOwner = null;
                    legacyShaderOwner?.Dispose();
                    legacyShaderOwner = null;
                    legacyVertexShader = legacyFragmentShader = IntPtr.Zero;
                    dfmReadbackShaderOwner?.Dispose();
                    dfmReadbackShaderOwner = null;
                    pbrVertexShader = pbrFragmentShader = IntPtr.Zero;
                    shadowPbrShaderOwner?.Dispose();
                    shadowPbrShaderOwner = null;
                    shadowPbrVertexShader = shadowPbrFragmentShader = IntPtr.Zero;
                    alphaCasterShaderOwner?.Dispose();
                    alphaCasterShaderOwner = null;
                    alphaCasterVertexShader = alphaCasterFragmentShader = IntPtr.Zero;
                    var retirementObserved = false;
                    gpuWorkQueue?.AfterGpuWork(() => retirementObserved = true);
                    gpuWorkQueue?.CompleteGpuWork();
                    if (gpuWorkQueue != null && !retirementObserved)
                        throw new InvalidOperationException("SDL_GPU retirement callback did not run after queue completion.");
                    if (gpuWorkQueue != null)
                        Console.WriteLine("SDL_GPU deferred resource-retirement fence completed before resource release.");
                }
                catch (Exception cleanupError)
                {
                    Console.Error.WriteLine(cleanupError.Message);
                    if (!SDL3.SDL_WaitForGPUIdle(device))
                        Console.Error.WriteLine($"SDL_GPU idle wait failed during fallback cleanup: {SDL3.SDL_GetError()}");
                }
                try { gpuWorkQueue?.Dispose(); }
                catch (Exception cleanupError) { Console.Error.WriteLine(cleanupError.Message); }
                if (fence != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUFence(device, fence);
                if (readbackBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, readbackBuffer);
                if (normalSampler != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUSampler(device, normalSampler);
                if (diffuseTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, diffuseTexture);
                if (textureUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, textureUploadBuffer);
                if (realDiffuseTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, realDiffuseTexture);
                if (realDiffuseUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, realDiffuseUploadBuffer);
                if (pbrDiffuseTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, pbrDiffuseTexture);
                if (pbrDiffuseUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, pbrDiffuseUploadBuffer);
                if (alphaCutoutTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, alphaCutoutTexture);
                if (alphaCutoutUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, alphaCutoutUploadBuffer);
                if (realNormalTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, realNormalTexture);
                if (realNormalUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, realNormalUploadBuffer);
                if (realRoughnessTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, realRoughnessTexture);
                if (realRoughnessUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, realRoughnessUploadBuffer);
                if (realMetallicTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, realMetallicTexture);
                if (realMetallicUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, realMetallicUploadBuffer);
                if (occludedTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, occludedTexture);
                if (occludedTextureUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, occludedTextureUploadBuffer);
                if (depthTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, depthTexture);
                if (shadowDepthTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, shadowDepthTexture);
                if (pipeline != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUGraphicsPipeline(device, pipeline);
                if (copyPipeline != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUGraphicsPipeline(device, copyPipeline);
                if (pbrPipeline != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUGraphicsPipeline(device, pbrPipeline);
                if (pbrHdrPipeline != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUGraphicsPipeline(device, pbrHdrPipeline);
                if (shadowPbrPipeline != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUGraphicsPipeline(device, shadowPbrPipeline);
                if (alphaCasterPipeline != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUGraphicsPipeline(device, alphaCasterPipeline);
                if (pbrVertexShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, pbrVertexShader);
                if (pbrFragmentShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, pbrFragmentShader);
                if (shadowPbrVertexShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, shadowPbrVertexShader);
                if (shadowPbrFragmentShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, shadowPbrFragmentShader);
                if (alphaCasterVertexShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, alphaCasterVertexShader);
                if (alphaCasterFragmentShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, alphaCasterFragmentShader);
                if (hdrSceneTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, hdrSceneTexture);
                if (dfmReadbackTexture != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTexture(device, dfmReadbackTexture);
                if (vertexBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUBuffer(device, vertexBuffer);
                if (transferBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, transferBuffer);
                if (copyVertexBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUBuffer(device, copyVertexBuffer);
                if (copyTransferBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, copyTransferBuffer);
                if (indexBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUBuffer(device, indexBuffer);
                if (indexTransferBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, indexTransferBuffer);
                if (boneStorageBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUBuffer(device, boneStorageBuffer);
                if (boneStorageUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, boneStorageUploadBuffer);
                if (dfmReadbackVertexBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUBuffer(device, dfmReadbackVertexBuffer);
                if (dfmReadbackVertexUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, dfmReadbackVertexUploadBuffer);
                if (dfmReadbackBoneBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUBuffer(device, dfmReadbackBoneBuffer);
                if (dfmReadbackBoneUploadBuffer != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUTransferBuffer(device, dfmReadbackBoneUploadBuffer);
                if (vertexShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, vertexShader);
                if (fragmentShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, fragmentShader);
                if (copyVertexShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, copyVertexShader);
                if (copyFragmentShader != IntPtr.Zero)
                    SDL3.SDL_ReleaseGPUShader(device, copyFragmentShader);
                swapchain?.Dispose();
                try { deviceOwner?.Dispose(); }
                catch (Exception cleanupError) { Console.Error.WriteLine(cleanupError.Message); }
            }
            if (window != IntPtr.Zero)
                SDL3.SDL_DestroyWindow(window);
            SDL3.SDL_Quit();
        }
    }

    private static SDL3GpuShader CreateProductionPbrShaders(IntPtr device, uint features,
        SDL3GpuWorkQueue workQueue, bool skinned = false)
    {
        var gameAssembly = Assembly.Load("LibreLancer");
        var bundleName = skinned ? "PBR_Skinned.bin" : "PBR.bin";
        using var stream = gameAssembly.GetManifestResourceStream(bundleName)
                           ?? throw new FileNotFoundException($"Missing embedded production PBR shader bundle {bundleName}.");
        var bundle = BytecodesBundle.FromStream(stream);
        var index = Enumerable.Range(0, bundle.ShaderCount)
            .FirstOrDefault(i => bundle.GetFeatures(i) == features, -1);
        if (index < 0)
            throw new InvalidDataException($"The production PBR bundle has no feature variant {features}.");

        var program = SDL3GpuShaderProgramReader.Parse(bundle.GetShader(index));
        var vertex = program.Vertex;
        var fragment = program.Fragment;
        var expectedSamplers = (features & (1u << 7)) != 0
            ? 1
            : 3 + BitOperations.PopCount(features & 7) + ((features & (1u << 8)) != 0 ? 1 : 0);
        if (vertex.UniformBuffers > 4 || fragment.UniformBuffers > 4 || fragment.Samplers != expectedSamplers)
            throw new InvalidDataException($"Production PBR shader resources exceed the SDL_GPU probe contract " +
                $"for features 0x{features:X8}: vertex UBOs={vertex.UniformBuffers}, " +
                $"fragment UBOs={fragment.UniformBuffers}, fragment samplers={fragment.Samplers}, " +
                $"expected {expectedSamplers}.");

        var shader = new SDL3GpuShader(device, program, workQueue);
        try
        {
            Console.WriteLine($"Loaded production PBR variant {features}: vertex UBOs={vertex.UniformBuffers}, vertex storage buffers={vertex.StorageBuffers}, " +
                              $"fragment UBOs={fragment.UniformBuffers}, fragment samplers={fragment.Samplers}; " +
                              $"vertex uniform blocks={string.Join(',', vertex.UniformBlockBindings.Select(x => $"{x.OriginalBinding}->{shader.VertexUniformBindings.GetSlot(x.OriginalBinding)}/{x.SizeBytes}B"))}; " +
                              $"vertex binding map={string.Join(',', vertex.BindingRemaps.Select(x => $"{x.DescriptorSet}:{x.OriginalBinding}->{x.SdlBinding}/slot{x.ResourceSlot}/{x.Kind}"))}; " +
                              $"fragment uniform blocks={string.Join(',', fragment.UniformBlockBindings.Select(x => $"{x.OriginalBinding}->{shader.FragmentUniformBindings.GetSlot(x.OriginalBinding)}/{x.SizeBytes}B"))}; " +
                              $"fragment binding map={string.Join(',', fragment.BindingRemaps.Select(x => $"{x.DescriptorSet}:{x.OriginalBinding}->{x.SdlBinding}"))}.");
            var samplerBindings = fragment.BindingRemaps.Where(x => x.DescriptorSet == 2 &&
                x.Kind is SDL3GpuResourceKind.SampledImage or SDL3GpuResourceKind.SeparateSampler).ToArray();
            if (samplerBindings.Length != fragment.Samplers)
                throw new InvalidDataException("Production PBR fragment sampler binding map has an unexpected size.");
            var boneSlots = skinned
                ? vertex.BindingRemaps.Where(x => x.DescriptorSet == 0 && x.OriginalBinding == 9 &&
                                                   x.Kind == SDL3GpuResourceKind.StorageBuffer).ToArray()
                : [];
            if (skinned && (vertex.StorageBuffers != 1 || boneSlots.Length != 1))
                throw new InvalidDataException("Production PBR_Skinned bone storage binding does not match the SDL_GPU slot contract.");
            return shader;
        }
        catch
        {
            shader.Dispose();
            throw;
        }
    }

    private static SDL3GpuShader CreateProductionBasicShaders(IntPtr device, uint features,
        SDL3GpuWorkQueue workQueue)
    {
        var gameAssembly = Assembly.Load("LibreLancer");
        using var stream = gameAssembly.GetManifestResourceStream("Basic_FVF.bin")
                           ?? throw new FileNotFoundException("Missing embedded Basic_FVF production shader bundle.");
        var bundle = BytecodesBundle.FromStream(stream);
        var index = Enumerable.Range(0, bundle.ShaderCount)
            .FirstOrDefault(i => bundle.GetFeatures(i) == features, -1);
        if (index < 0)
            throw new InvalidDataException($"The production Basic_FVF bundle has no feature variant {features}.");
        var program = SDL3GpuShaderProgramReader.Parse(bundle.GetShader(index));
        if (program.Fragment.Samplers != 1)
            throw new InvalidDataException($"The production Basic_FVF diagnostic expected one diffuse sampler, found {program.Fragment.Samplers}.");
        Console.WriteLine($"Loaded production Basic_FVF variant {features}: " +
                          $"vertex UBOs={program.Vertex.UniformBuffers}, " +
                          $"fragment UBOs={program.Fragment.UniformBuffers}, " +
                          $"fragment samplers={program.Fragment.Samplers}.");
        return new SDL3GpuShader(device, program, workQueue);
    }

    private static unsafe void ExecuteProductionLegacySpotlightDraw(IntPtr commandBuffer,
        IntPtr pipeline, IntPtr vertexBuffer, IntPtr texture, IntPtr sampler,
        Span<SDL3.SDL_GPUColorTargetInfo> colorTargets, uint width, uint height,
        SDL3GpuShader shader, Vector3 direction, float viewportX, float viewportY)
    {
        Span<byte> transforms = stackalloc byte[128];
        transforms.Clear();
        var identity = Matrix4x4.Identity;
        MemoryMarshal.Write(transforms, in identity);
        MemoryMarshal.Write(transforms[64..], in identity);
        Span<byte> camera = stackalloc byte[208];
        camera.Clear();
        MemoryMarshal.Write(camera, in identity);
        MemoryMarshal.Write(camera[64..], in identity);
        MemoryMarshal.Write(camera[128..], in identity);
        WriteFloat(camera, 200, 2.0f);
        Span<byte> lighting = stackalloc byte[912];
        lighting.Clear();
        WriteFloat(lighting, 8, 1.0f); // UseLighting
        WriteFloat(lighting, 28, 1.0f); // LightCount
        WriteFloat(lighting, 48, 0.0f); // spotlight position
        WriteFloat(lighting, 52, 0.0f);
        WriteFloat(lighting, 56, 1.0f);
        WriteFloat(lighting, 60, 3.0f); // LightKind.Spotlight
        WriteFloat(lighting, 64, 1.0f); // diffuse color
        WriteFloat(lighting, 68, 1.0f);
        WriteFloat(lighting, 72, 1.0f);
        WriteFloat(lighting, 76, 10.0f); // range
        WriteFloat(lighting, 104, 1.0f); // quadratic attenuation constant term
        WriteFloat(lighting, 112, direction.X);
        WriteFloat(lighting, 116, direction.Y);
        WriteFloat(lighting, 120, direction.Z);
        WriteFloat(lighting, 128, 1.0f); // spotlight enabled
        WriteFloat(lighting, 132, 1.0f); // falloff
        WriteFloat(lighting, 136, MathF.Cos(65.0f * MathF.PI / 180.0f));
        WriteFloat(lighting, 140, MathF.Cos(75.0f * MathF.PI / 180.0f));
        Span<byte> material = stackalloc byte[64];
        material.Clear();
        WriteFloat(material, 0, 1.0f);
        WriteFloat(material, 4, 1.0f);
        WriteFloat(material, 8, 1.0f);
        WriteFloat(material, 12, 1.0f);
        WriteFloat(material, 40, 1.0f); // Oc
        WriteFloat(material, 48, 1.0f); // NormalStrength
        Span<byte> materialAnimation = stackalloc byte[16];
        materialAnimation.Clear();
        WriteFloat(materialAnimation, 8, 1.0f);
        WriteFloat(materialAnimation, 12, 1.0f);
        Span<byte> texCoordSelectors = stackalloc byte[16];
        texCoordSelectors.Clear();

        shader.SetUniformBlock(0, transforms);
        shader.SetUniformBlock(1, camera);
        shader.SetUniformBlock(2, lighting);
        shader.SetUniformBlock(3, material);
        shader.SetUniformBlock(4, materialAnimation);
        shader.SetUniformBlock(5, texCoordSelectors);
        shader.PushUniforms(commandBuffer);

        colorTargets[0].load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD;
        colorTargets[0].store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE;
        using var pass = SDL3GpuRenderPass.Begin(commandBuffer, colorTargets, 1);
        pass.BindPipeline(pipeline);
        pass.SetViewport(new SDL3.SDL_GPUViewport
        {
            x = width * viewportX,
            y = height * viewportY,
            w = width * 0.25f,
            h = height * 0.25f,
            min_depth = 0.0f,
            max_depth = 1.0f
        });
        Span<SDL3.SDL_GPUBufferBinding> vertices = stackalloc SDL3.SDL_GPUBufferBinding[1];
        vertices[0] = new SDL3.SDL_GPUBufferBinding { buffer = vertexBuffer, offset = 0 };
        pass.BindVertexBuffers(0, vertices);
        Span<SDL3GpuSamplerResource> samplers = stackalloc SDL3GpuSamplerResource[1];
        samplers[0] = new SDL3GpuSamplerResource(0, texture, sampler);
        shader.BindFragmentSamplers(pass, samplers);
        pass.Draw(3, 1, 3, 0);
    }

    private static unsafe void ExecuteProductionPbrDraw(IntPtr commandBuffer, IntPtr pipeline,
        IntPtr vertexBuffer, IntPtr texture, IntPtr sampler, Span<SDL3.SDL_GPUColorTargetInfo> colorTargets,
        uint width, uint height, SDL3GpuShader shader,
        bool shadowed = false, IntPtr shadowDepthTexture = default,
        float viewportX = -1.0f, float[]? materialDiffuse = null, IntPtr materialTexture = default,
        IntPtr normalTexture = default, IntPtr roughnessTexture = default, IntPtr metallicTexture = default,
        float normalStrength = 1.0f, float roughness = 0.55f, float metallic = 0.0f,
        bool spotlight = false, Vector3? spotlightDirection = null,
        bool alphaTest = false, IntPtr depthStencilTexture = default, float shadowTexelSize = 0.25f,
        float opacity = 1.0f,
        IntPtr realIndexBuffer = default, uint realIndexCount = 0, int realBaseVertex = 3,
        IntPtr boneStorageBuffer = default, uint realVertexCount = 0,
        Matrix4x4? worldMatrix = null, Matrix4x4? normalMatrix = null, float viewportY = -1.0f,
        float viewportSize = 0.25f, bool outputIsSrgb = false,
        Vector4? materialAnimationOverride = null, int surfaceUvChannel = 0)
    {
        Span<byte> transforms = stackalloc byte[128];
        transforms.Clear();
        var identity = Matrix4x4.Identity;
        var world = worldMatrix ?? identity;
        var normal = normalMatrix ?? identity;
        MemoryMarshal.Write(transforms, in world);
        MemoryMarshal.Write(transforms[64..], in normal);

        Span<byte> camera = stackalloc byte[208];
        camera.Clear();
        MemoryMarshal.Write(camera, in identity);
        MemoryMarshal.Write(camera[64..], in identity);
        MemoryMarshal.Write(camera[128..], in identity);
        WriteFloat(camera, 192, 0.0f);
        WriteFloat(camera, 196, 0.0f);
        WriteFloat(camera, 200, 2.0f);

        Span<byte> materialAnimation = stackalloc byte[16];
        var animation = materialAnimationOverride ?? new Vector4(0, 0, 1, 1);
        MemoryMarshal.Write(materialAnimation, in animation);

        Span<byte> lighting = stackalloc byte[912];
        lighting.Clear();
        WriteFloat(lighting, 8, 1.0f);
        if (spotlight)
        {
            WriteFloat(lighting, 16, 0.0f);
            WriteFloat(lighting, 20, 0.0f);
            WriteFloat(lighting, 24, 0.0f);
            WriteFloat(lighting, 28, 1.0f);
            WriteFloat(lighting, 48, 0.0f);
            WriteFloat(lighting, 52, 0.0f);
            WriteFloat(lighting, 56, 1.0f);
            WriteFloat(lighting, 60, 1.0f);
            WriteFloat(lighting, 64, 1.0f);
            WriteFloat(lighting, 68, 0.85f);
            WriteFloat(lighting, 72, 0.65f);
            WriteFloat(lighting, 76, 10.0f);
            WriteFloat(lighting, 96, 1.0f);
            WriteFloat(lighting, 112, spotlightDirection?.X ?? 0.0f);
            WriteFloat(lighting, 116, spotlightDirection?.Y ?? 0.0f);
            WriteFloat(lighting, 120, spotlightDirection?.Z ?? -1.0f);
            WriteFloat(lighting, 128, 1.0f);
            WriteFloat(lighting, 132, 1.0f);
            WriteFloat(lighting, 136, MathF.Cos(65.0f * MathF.PI / 180.0f));
            WriteFloat(lighting, 140, MathF.Cos(75.0f * MathF.PI / 180.0f));
        }
        else if (shadowed)
        {
            WriteFloat(lighting, 28, 1.0f);
            WriteFloat(lighting, 64, 1.0f);
            WriteFloat(lighting, 68, 1.0f);
            WriteFloat(lighting, 72, 1.0f);
            WriteFloat(lighting, 112, 0.0f);
            WriteFloat(lighting, 116, 0.0f);
            WriteFloat(lighting, 120, -1.0f);
            WriteFloat(lighting, 124, 1.0f);
        }
        else
        {
            WriteFloat(lighting, 16, 1.0f);
            WriteFloat(lighting, 20, 1.0f);
            WriteFloat(lighting, 24, 1.0f);
        }

        Span<byte> pbrParameters = stackalloc byte[176]; // PBRParameters follows reflected SPIR-V std430 offsets.
        pbrParameters.Clear();
        for (var i = 0; i < 4; i++)
            WriteFloat(pbrParameters, i * sizeof(float),
                materialDiffuse != null && i < materialDiffuse.Length ? materialDiffuse[i] : 1.0f);
        for (var i = 4; i < 8; i++)
            WriteFloat(pbrParameters, i * sizeof(float), 1.0f);
        WriteFloat(pbrParameters, 32, opacity);
        WriteFloat(pbrParameters, 36, roughness);
        // PBRPadding follows the std430 float3 alignment slot at byte 80.
        WriteFloat(pbrParameters, 80, alphaTest ? 1.0f : 0.0f);
        WriteFloat(pbrParameters, 40, metallic);
        WriteFloat(pbrParameters, 44, normalStrength);
        WriteFloat(pbrParameters, 52, 1.0f);
        WriteFloat(pbrParameters, 112, 1.0f);
        WriteFloat(pbrParameters, 116, 1.0f);
        WriteFloat(pbrParameters, 120, 1.0f);
        if (surfaceUvChannel == 1)
        {
            // TexCoordSelectors1: normal and metallic; TexCoordSelectors2: roughness.
            WriteFloat(pbrParameters, 136, 1.0f);
            WriteFloat(pbrParameters, 140, 1.0f);
            WriteFloat(pbrParameters, 144, 1.0f);
        }

        WriteFloat(lighting, 44, outputIsSrgb ? 1.0f : 0.0f);

        shader.SetUniformBlock(0, transforms);
        shader.SetUniformBlock(1, camera);
        shader.SetUniformBlock(4, materialAnimation);
        if (shader.FragmentUniformSlotCount == 1)
        {
            // The production DEPTH_ONLY variant declares only PBRParameters.
            shader.SetUniformBlock(3, pbrParameters);
        }
        else
        {
            shader.SetUniformBlock(2, lighting);
            shader.SetUniformBlock(3, pbrParameters);
        }
        if (shadowed && shader.FragmentUniformSlotCount > 2)
        {
            var shadowParameterValues = new ShadowSmokeParameters
            {
                ViewProjection = identity,
                FarViewProjection = identity,
                Values = new Vector4(0.005f, shadowTexelSize, 0.0f, 0.0f),
                CameraAndSplit = new Vector4(0.0f, 0.0f, 0.0f, 1000.0f)
            };
            Span<byte> shadowParameters = stackalloc byte[Marshal.SizeOf<ShadowSmokeParameters>()];
            MemoryMarshal.Write(shadowParameters, in shadowParameterValues);
            shader.SetUniformBlock(7, shadowParameters);
        }
        shader.PushUniforms(commandBuffer);

        colorTargets[0].load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD;
        colorTargets[0].store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE;
        SDL3.SDL_GPUDepthStencilTargetInfo depthTarget = default;
        IntPtr depthTargetPointer = IntPtr.Zero;
        if (depthStencilTexture != IntPtr.Zero)
        {
            depthTarget = new SDL3.SDL_GPUDepthStencilTargetInfo
            {
                texture = depthStencilTexture,
                load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
                store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
                stencil_load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                stencil_store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE
            };
            depthTargetPointer = (IntPtr)(&depthTarget);
        }
        using var passEncoder = SDL3GpuRenderPass.Begin(commandBuffer, colorTargets, 1, depthTargetPointer);
        var renderPass = passEncoder.Handle;
        try
        {
            passEncoder.BindPipeline(pipeline);
            var viewport = new SDL3.SDL_GPUViewport
            {
                x = width * (viewportX >= 0.0f ? viewportX : shadowed ? 0.70f : 0.04f),
                y = height * (viewportY >= 0.0f ? viewportY : 0.04f),
                w = width * viewportSize,
                h = height * viewportSize,
                min_depth = 0.0f,
                max_depth = 1.0f
            };
            passEncoder.SetViewport(viewport);
            Span<SDL3.SDL_GPUBufferBinding> vertices = stackalloc SDL3.SDL_GPUBufferBinding[1];
            vertices[0] = new SDL3.SDL_GPUBufferBinding { buffer = vertexBuffer, offset = 0 };
            passEncoder.BindVertexBuffers(0, vertices);
            if (boneStorageBuffer != IntPtr.Zero)
            {
                Span<SDL3GpuStorageResource> bones = stackalloc SDL3GpuStorageResource[1];
                bones[0] = new SDL3GpuStorageResource(9, boneStorageBuffer);
                shader.BindVertexStorageBuffers(passEncoder, bones);
            }
            if (realIndexBuffer != IntPtr.Zero)
            {
                var indexBinding = new SDL3.SDL_GPUBufferBinding { buffer = realIndexBuffer, offset = 0 };
                passEncoder.BindIndexBuffer(in indexBinding,
                    SDL3.SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_16BIT);
            }
            var samplerResources = new List<SDL3GpuSamplerResource>(shader.FragmentSamplerCount);
            BindPbrSampler(samplerResources, 0,
                materialTexture != IntPtr.Zero ? materialTexture : texture, sampler);
            if (shadowed)
            {
                if (shadowDepthTexture == IntPtr.Zero)
                    throw new InvalidOperationException("The production PBR shadow draw needs a depth texture.");
                BindPbrSampler(samplerResources, 6, shadowDepthTexture, sampler);
                BindPbrSampler(samplerResources, 8, texture, sampler);
            }
            else
            {
                if (shader.HasFragmentSamplerBinding(2))
                    BindPbrSampler(samplerResources, 2,
                        normalTexture != IntPtr.Zero ? normalTexture : texture, sampler);
                if (shader.HasFragmentSamplerBinding(3))
                    BindPbrSampler(samplerResources, 3,
                        metallicTexture != IntPtr.Zero ? metallicTexture : texture, sampler);
                if (shader.HasFragmentSamplerBinding(4))
                    BindPbrSampler(samplerResources, 4,
                        roughnessTexture != IntPtr.Zero ? roughnessTexture : texture, sampler);
                // The shader bundle keeps the Bt slot in this diagnostic variant;
                // its feature flag is clear, so a harmless fallback texture is used.
                if (shader.HasFragmentSamplerBinding(8))
                    BindPbrSampler(samplerResources, 8, texture, sampler);
            }
            if (shader.HasFragmentSamplerBinding(9))
                BindPbrSampler(samplerResources, 9, texture, sampler);
            shader.BindFragmentSamplers(passEncoder, samplerResources.ToArray());
            if (realIndexBuffer != IntPtr.Zero)
                passEncoder.DrawIndexed(realIndexCount, 1, 1, realBaseVertex, 0);
            else if (realVertexCount > 0)
                passEncoder.Draw(realVertexCount);
            else
                passEncoder.Draw(3, 1, 3, 0);
        }
        finally
        {
            passEncoder.Dispose();
        }
        Console.WriteLine("Executed the embedded Freelancer PBR shader in an SDL_GPU production-variant pass.");
    }

    private static void WriteFloat(Span<byte> destination, int offset, float value) =>
        BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(offset, sizeof(float)),
            BitConverter.SingleToInt32Bits(value));

    private static void WritePpmCapture(string path, byte[] rgba, uint width, uint height, bool bgra)
    {
        var rgb = new byte[checked((int)(width * height * 3))];
        for (int source = 0, target = 0; source < rgba.Length; source += 4, target += 3)
        {
            rgb[target] = rgba[source + (bgra ? 2 : 0)];
            rgb[target + 1] = rgba[source + 1];
            rgb[target + 2] = rgba[source + (bgra ? 0 : 2)];
        }
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        using var output = SDLIOStream.OpenWrite(path);
        var header = Encoding.ASCII.GetBytes($"P6\n{width} {height}\n255\n");
        output.Write(header);
        output.Write(rgb);
        Console.WriteLine($"Captured SDL_GPU framebuffer to {path}.");
    }

    private static void BindPbrSampler(List<SDL3GpuSamplerResource> resources,
        uint originalBinding, IntPtr boundTexture, IntPtr sampler)
    {
        resources.Add(new SDL3GpuSamplerResource(originalBinding, boundTexture, sampler));
    }

    private static int ReadPixelLuma(IntPtr pixels, int offset, bool bgra, out int alpha)
    {
        var c0 = Marshal.ReadByte(pixels, offset);
        var green = Marshal.ReadByte(pixels, offset + 1);
        var c2 = Marshal.ReadByte(pixels, offset + 2);
        alpha = Marshal.ReadByte(pixels, offset + 3);
        return (bgra ? c2 : c0) + green + (bgra ? c0 : c2);
    }

    private static (IntPtr Vertex, IntPtr Fragment) CreateShaders(IntPtr device,
        string shaderBundleResource = ShaderBundleResource)
    {
        using var stream = typeof(SDL3GpuSmoke).Assembly.GetManifestResourceStream(shaderBundleResource)
                           ?? throw new FileNotFoundException($"Missing embedded SDL_GPU smoke shader bundle: {shaderBundleResource}");
        var bundle = BytecodesBundle.FromStream(stream);
        var program = SDL3GpuShaderProgramReader.Parse(bundle.GetShader(0));
        var vertex = program.Vertex;
        var fragment = program.Fragment;
        Console.WriteLine($"SDL_GPU shader bindings: vertex samplers={vertex.Samplers}, fragment samplers={fragment.Samplers}, " +
                          $"compacted slots={vertex.BindingRemaps.Length + fragment.BindingRemaps.Length}; " +
                          $"fragment map={string.Join(',', fragment.BindingRemaps.Select(x => $"{x.DescriptorSet}:{x.OriginalBinding}->{x.SdlBinding}/slot{x.ResourceSlot}/{x.Kind}"))}");
        var vertexHandle = CreateSpirvShader(device, vertex, SDL3.SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX);
        try
        {
            var fragmentHandle = CreateSpirvShader(device, fragment, SDL3.SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT);
            return (vertexHandle, fragmentHandle);
        }
        catch
        {
            if (vertexHandle != IntPtr.Zero)
                SDL3.SDL_ReleaseGPUShader(device, vertexHandle);
            throw;
        }
    }

    private static unsafe IntPtr CreateSpirvShader(IntPtr device, SDL3GpuCompiledStage stage, SDL3.SDL_GPUShaderStage shaderStage)
    {
        var entrypoint = Encoding.UTF8.GetBytes(stage.Entrypoint + "\0");
        fixed (byte* codePtr = stage.Code)
        fixed (byte* entrypointPtr = entrypoint)
        {
            var info = new SDL3.SDL_GPUShaderCreateInfo
            {
                code_size = (UIntPtr)stage.Code.Length,
                code = codePtr,
                entrypoint = entrypointPtr,
                format = SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV,
                stage = shaderStage,
                num_samplers = stage.Samplers,
                num_storage_textures = stage.StorageTextures,
                num_storage_buffers = stage.StorageBuffers,
                num_uniform_buffers = stage.UniformBuffers
            };
            var shader = SDL3.SDL_CreateGPUShader(device, info);
            if (shader == IntPtr.Zero)
                throw Failure($"Creating the SDL_GPU {shaderStage} shader failed");
            return shader;
        }
    }

    private static unsafe (SDL3GpuBuffer Buffer, IntPtr TransferBuffer) CreateVertexBuffer(IntPtr device,
        SDL3GpuUploadBatch uploads, SDL3GpuWorkQueue workQueue)
    {
        // Interleaved Freelancer FVF3 layout: position, normal, and UV.
        ReadOnlySpan<float> vertices =
        [
            0.0f, 0.0f, 0.5f, 0.0f, 0.0f, 1.0f, 0.5f, 0.5f,
            0.0f, 0.0f, 0.5f, 0.0f, 0.0f, 1.0f, 0.5f, 0.5f,
            0.0f, 0.0f, 0.5f, 0.0f, 0.0f, 1.0f, 0.5f, 0.5f,
            -0.7f, -0.65f, 0.5f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f,
             0.7f, -0.65f, 0.5f, 0.0f, 0.0f, 1.0f, 1.0f, 0.0f,
             0.0f,  0.75f, 0.5f, 0.0f, 0.0f, 1.0f, 0.5f, 1.0f
        ];
        return CreateVertexBuffer(device, uploads, workQueue, vertices.ToArray());
    }

    private static (SDL3GpuBuffer Buffer, IntPtr TransferBuffer) CreateVertexBuffer(IntPtr device,
        SDL3GpuUploadBatch uploads, SDL3GpuWorkQueue workQueue,
        float[] vertices, int strideFloats = 8)
    {
        if (strideFloats <= 0 || vertices.Length < strideFloats * 6 || vertices.Length % strideFloats != 0)
            throw new ArgumentException("The SDL_GPU probe expects at least six complete interleaved vertices.", nameof(vertices));
        return SDL3GpuBuffer.CreateUploaded(device, uploads, workQueue,
            MemoryMarshal.AsBytes(vertices.AsSpan()), SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX,
            "vertex");
    }

    private static (SDL3GpuBuffer Buffer, IntPtr TransferBuffer) CreateVertexBuffer(IntPtr device,
        SDL3GpuUploadBatch uploads, SDL3GpuWorkQueue workQueue, byte[] vertices, int strideBytes)
    {
        if (strideBytes <= 0 || vertices.Length < strideBytes * 3 || vertices.Length % strideBytes != 0)
            throw new ArgumentException("The SDL_GPU byte vertex buffer must contain complete vertices.", nameof(vertices));
        return CreateUploadedBuffer(device, uploads, workQueue, vertices, SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX,
            "vertex");
    }

    private static (SDL3GpuBuffer Buffer, IntPtr TransferBuffer) CreateStorageBuffer(IntPtr device,
        SDL3GpuUploadBatch uploads, SDL3GpuWorkQueue workQueue, byte[] data)
    {
        if (data.Length == 0 || data.Length % 64 != 0)
            throw new ArgumentException("The SDL_GPU bone storage buffer must contain complete 64-byte matrices.", nameof(data));
        return CreateUploadedBuffer(device, uploads, workQueue, data, SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ,
            "bone storage");
    }

    private static (SDL3GpuBuffer Buffer, IntPtr TransferBuffer) CreateUploadedBuffer(IntPtr device,
        SDL3GpuUploadBatch uploads, SDL3GpuWorkQueue workQueue, byte[] bytes,
        SDL3.SDL_GPUBufferUsageFlags usage, string label)
    {
        return SDL3GpuBuffer.CreateUploaded(device, uploads, workQueue, bytes, usage, label);
    }


    private static (SDL3GpuBuffer Buffer, IntPtr TransferBuffer) CreateIndexBuffer(IntPtr device,
        SDL3GpuUploadBatch uploads, SDL3GpuWorkQueue workQueue, ushort[]? realIndices = null)
    {
        // The unused leading index exercises firstIndex. For real meshes, vertex_offset
        // also includes the three dummy vertices and the production mesh base vertex.
        var indices = realIndices ?? [0, 0, 1, 2];
        if (indices.Length < 4 || indices[0] != 0)
            throw new ArgumentException("The SDL_GPU index probe requires a leading zero sentinel and at least one triangle.",
                nameof(realIndices));
        return SDL3GpuBuffer.CreateUploaded(device, uploads, workQueue,
            MemoryMarshal.AsBytes(indices.AsSpan()), SDL3.SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX,
            "index");
    }


    private static unsafe (IntPtr Texture, IntPtr TransferBuffer) CreatePbrDiffuseTexture(IntPtr device,
        SDL3GpuUploadBatch uploads, bool alphaCutout = false)
    {
        const uint width = 4;
        const uint height = 4;
        const uint bytesPerPixel = 4;
        const byte red = 204;
        const byte green = 153;
        const byte blue = 0;
        const byte alpha = 255;
        var format = SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM;
        var usage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER;
        if (!SDL3.SDL_GPUTextureSupportsFormat(device, format,
                SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, usage))
            throw new InvalidOperationException("The selected SDL_GPU driver does not support sampleable RGBA8 textures.");

        var texture = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
        {
            type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = format,
            usage = usage,
            width = width,
            height = height,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
        });
        if (texture == IntPtr.Zero)
            throw Failure("Creating the SDL_GPU PBR diffuse fixture failed");

        const uint byteSize = width * height * bytesPerPixel;
        var transfer = SDL3.SDL_CreateGPUTransferBuffer(device, new SDL3.SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL3.SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = byteSize
        });
        if (transfer == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUTexture(device, texture);
            throw Failure("Creating the SDL_GPU PBR diffuse upload buffer failed");
        }
        var mapped = SDL3.SDL_MapGPUTransferBuffer(device, transfer, false);
        if (mapped == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUTexture(device, texture);
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw Failure("Mapping the SDL_GPU PBR diffuse upload buffer failed");
        }
        for (uint pixel = 0; pixel < width * height; pixel++)
        {
            var offset = checked((int)(pixel * bytesPerPixel));
            Marshal.WriteByte(mapped, offset, red);
            Marshal.WriteByte(mapped, offset + 1, green);
            Marshal.WriteByte(mapped, offset + 2, blue);
            var pixelX = pixel % width;
            Marshal.WriteByte(mapped, offset + 3, alphaCutout && pixelX >= width / 2 ? (byte)0 : alpha);
        }
        SDL3.SDL_UnmapGPUTransferBuffer(device, transfer);

        try
        {
            var source = new SDL3.SDL_GPUTextureTransferInfo
            {
                transfer_buffer = transfer,
                offset = 0,
                pixels_per_row = width,
                rows_per_layer = height
            };
            var destination = new SDL3.SDL_GPUTextureRegion
            {
                texture = texture,
                mip_level = 0,
                layer = 0,
                x = 0,
                y = 0,
                z = 0,
                w = width,
                h = height,
                d = 1
            };
            uploads.UploadTexture(source, destination);
        }
        catch
        {
            SDL3.SDL_ReleaseGPUTexture(device, texture);
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw;
        }
        return (texture, transfer);
    }

    private static unsafe (IntPtr Texture, IntPtr TransferBuffer) CreateNormalTexture(IntPtr device,
        SDL3GpuUploadBatch uploads, byte red = 204, byte green = 153)
    {
        // Two constant BC4 blocks form a deterministic BC5 RG normal block.
        if (!SDL3.SDL_GPUTextureSupportsFormat(device,
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC5_RG_UNORM,
                SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
                SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER))
            throw new InvalidOperationException("The selected SDL_GPU driver does not support sampleable BC5 normal textures.");
        ReadOnlySpan<byte> block = [red, red, 0, 0, 0, 0, 0, 0, green, green, 0, 0, 0, 0, 0, 0];
        var texture = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
        {
            type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC5_RG_UNORM,
            usage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            width = 4,
            height = 4,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
        });
        if (texture == IntPtr.Zero)
            throw Failure("Creating the SDL_GPU diffuse texture failed");

        var transfer = SDL3.SDL_CreateGPUTransferBuffer(device, new SDL3.SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL3.SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = (uint)block.Length
        });
        if (transfer == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUTexture(device, texture);
            throw Failure("Creating the SDL_GPU texture upload buffer failed");
        }
        var mapped = SDL3.SDL_MapGPUTransferBuffer(device, transfer, false);
        if (mapped == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUTexture(device, texture);
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw Failure("Mapping the SDL_GPU texture upload buffer failed");
        }
        for (var i = 0; i < block.Length; i++)
            Marshal.WriteByte(mapped, i, block[i]);
        SDL3.SDL_UnmapGPUTransferBuffer(device, transfer);

        try
        {
            var source = new SDL3.SDL_GPUTextureTransferInfo
            {
                transfer_buffer = transfer,
                offset = 0,
                pixels_per_row = 4,
                rows_per_layer = 4
            };
            var destination = new SDL3.SDL_GPUTextureRegion
            {
                texture = texture,
                mip_level = 0,
                layer = 0,
                x = 0,
                y = 0,
                z = 0,
                w = 4,
                h = 4,
                d = 1
            };
            uploads.UploadTexture(source, destination);
        }
        catch
        {
            SDL3.SDL_ReleaseGPUTexture(device, texture);
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw;
        }
        return (texture, transfer);
    }

    private static unsafe (SDL3GpuTexture Texture, IntPtr TransferBuffer) CreateDdsTexture(IntPtr device,
        SDL3GpuUploadBatch uploads, SDL3GpuWorkQueue workQueue, byte[] ddsData)
    {
        using var stream = new MemoryStream(ddsData, writable: false);
        var mips = LibreLancer.ImageLib.DDS.ImageFromStream(stream);
        if (mips is not { Length: > 0 })
            throw new InvalidDataException("SDL_GPU diffuse upload requires a 2D DDS mip chain.");
        var format = mips[0].Format switch
        {
            SurfaceFormat.Dxt1 => SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC1_RGBA_UNORM,
            SurfaceFormat.Dxt3 => SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC2_RGBA_UNORM,
            SurfaceFormat.Dxt5 => SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC3_RGBA_UNORM,
            SurfaceFormat.Rgtc1 => SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC4_R_UNORM,
            SurfaceFormat.Rgtc2 => SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC5_RG_UNORM,
            _ => throw new InvalidDataException($"SDL_GPU diffuse DDS format {mips[0].Format} is not supported by the compressed upload path.")
        };
        for (var i = 0; i < mips.Length; i++)
        {
            var expectedWidth = Math.Max(1, mips[0].Width >> i);
            var expectedHeight = Math.Max(1, mips[0].Height >> i);
            if (mips[i].Format != mips[0].Format || mips[i].Width != expectedWidth ||
                mips[i].Height != expectedHeight || mips[i].Data.Length == 0)
                throw new InvalidDataException($"DDS mip {i} has invalid dimensions or no data.");
        }
        if (!SDL3.SDL_GPUTextureSupportsFormat(device, format,
                SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
                SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER))
            throw new InvalidOperationException($"The selected SDL_GPU driver does not support sampleable {mips[0].Format} diffuse textures.");

        var totalBytes = mips.Sum(x => checked((long)x.Data.Length));
        if (totalBytes > uint.MaxValue)
            throw new InvalidDataException("DDS mip chain is too large for an SDL_GPU transfer buffer.");
        var texture = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
        {
            type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = format,
            usage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            width = (uint)mips[0].Width,
            height = (uint)mips[0].Height,
            layer_count_or_depth = 1,
            num_levels = (uint)mips.Length,
            sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
        });
        if (texture == IntPtr.Zero)
            throw Failure("Creating the real SDL_GPU diffuse texture failed");

        var transfer = SDL3.SDL_CreateGPUTransferBuffer(device, new SDL3.SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL3.SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
            size = (uint)totalBytes
        });
        if (transfer == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUTexture(device, texture);
            throw Failure("Creating the real SDL_GPU diffuse upload buffer failed");
        }

        var mapped = SDL3.SDL_MapGPUTransferBuffer(device, transfer, false);
        if (mapped == IntPtr.Zero)
        {
            SDL3.SDL_ReleaseGPUTexture(device, texture);
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw Failure("Mapping the real SDL_GPU diffuse upload buffer failed");
        }
        uint[] mipOffsets = new uint[mips.Length];
        uint offset = 0;
        for (var i = 0; i < mips.Length; i++)
        {
            mipOffsets[i] = offset;
            Marshal.Copy(mips[i].Data, 0, IntPtr.Add(mapped, checked((int)offset)), mips[i].Data.Length);
            offset = checked(offset + (uint)mips[i].Data.Length);
        }
        SDL3.SDL_UnmapGPUTransferBuffer(device, transfer);

        try
        {
            for (var i = 0; i < mips.Length; i++)
            {
                var mip = mips[i];
                var source = new SDL3.SDL_GPUTextureTransferInfo
                {
                    transfer_buffer = transfer,
                    offset = mipOffsets[i],
                    pixels_per_row = 0,
                    rows_per_layer = 0
                };
                var destination = new SDL3.SDL_GPUTextureRegion
                {
                    texture = texture,
                    mip_level = (uint)i,
                    layer = 0,
                    x = 0,
                    y = 0,
                    z = 0,
                    w = (uint)mip.Width,
                    h = (uint)mip.Height,
                    d = 1
                };
                uploads.UploadTexture(source, destination);
            }
        }
        catch
        {
            SDL3.SDL_ReleaseGPUTexture(device, texture);
            SDL3.SDL_ReleaseGPUTransferBuffer(device, transfer);
            throw;
        }
        return (new SDL3GpuTexture(device, texture, workQueue, format,
            SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER,
            (uint)mips[0].Width, (uint)mips[0].Height, 1, (uint)mips.Length), transfer);
    }

    private static unsafe void ClearShadowDepth(IntPtr commandBuffer, IntPtr depthTexture,
        float clearDepth)
    {
        Span<SDL3.SDL_GPUColorTargetInfo> noColorTargets = Span<SDL3.SDL_GPUColorTargetInfo>.Empty;
        var depthTarget = new SDL3.SDL_GPUDepthStencilTargetInfo
        {
            texture = depthTexture,
            clear_depth = clearDepth,
            load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
            store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
            stencil_load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            stencil_store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE
        };
        var pass = SDL3.SDL_BeginGPURenderPass(commandBuffer, noColorTargets, 0,
            (IntPtr)(&depthTarget));
        if (pass == IntPtr.Zero)
            throw Failure("Beginning the SDL_GPU shadow-map clear pass failed");
        SDL3.SDL_EndGPURenderPass(pass);
    }

    private static IntPtr CreateDepthTexture(IntPtr device, uint width, uint height,
        bool sampleable = false)
    {
        var format = SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT;
        var usage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET;
        if (sampleable)
            usage |= SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER;
        if (!SDL3.SDL_GPUTextureSupportsFormat(device, format,
                SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, usage))
            throw new InvalidOperationException("The selected SDL_GPU driver does not support a D32 depth target.");
        var texture = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
        {
            type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = format,
            usage = usage,
            width = width,
            height = height,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
        });
        if (texture == IntPtr.Zero)
            throw Failure("Creating the SDL_GPU depth texture failed");
        return texture;
    }

    private static IntPtr CreateHdrSceneTexture(IntPtr device, uint width, uint height,
        SDL3.SDL_GPUTextureFormat format)
    {
        var usage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET |
                    SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER;
        if (!SDL3.SDL_GPUTextureSupportsFormat(device, format,
                SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, usage))
            throw new InvalidOperationException($"The selected SDL_GPU driver does not support a sampleable {format} color target.");
        var texture = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
        {
            type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = format,
            usage = usage,
            width = width,
            height = height,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
        });
        if (texture == IntPtr.Zero)
            throw Failure($"Creating the SDL_GPU {format} scene texture failed");
        return texture;
    }

    private static IntPtr CreateReadbackColorTexture(IntPtr device, uint width, uint height,
        SDL3.SDL_GPUTextureFormat format)
    {
        var usage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET |
                    SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER;
        if (!SDL3.SDL_GPUTextureSupportsFormat(device, format,
                SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, usage))
            throw new InvalidOperationException($"The selected SDL_GPU driver does not support a readable {format} color target.");
        var texture = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
        {
            type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = format,
            usage = usage,
            width = width,
            height = height,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
        });
        if (texture == IntPtr.Zero)
            throw Failure($"Creating the readable SDL_GPU {format} color target failed");
        return texture;
    }

    private static IntPtr CreateDiffuseSampler(IntPtr device)
    {
        var sampler = SDL3.SDL_CreateGPUSampler(device, new SDL3.SDL_GPUSamplerCreateInfo
        {
            min_filter = SDL3.SDL_GPUFilter.SDL_GPU_FILTER_NEAREST,
            mag_filter = SDL3.SDL_GPUFilter.SDL_GPU_FILTER_NEAREST,
            mipmap_mode = SDL3.SDL_GPUSamplerMipmapMode.SDL_GPU_SAMPLERMIPMAPMODE_NEAREST,
            address_mode_u = SDL3.SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_v = SDL3.SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            address_mode_w = SDL3.SDL_GPUSamplerAddressMode.SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE,
            max_anisotropy = 1.0f,
            min_lod = 0.0f,
            max_lod = 0.0f
        });
        if (sampler == IntPtr.Zero)
            throw Failure("Creating the SDL_GPU normal-map sampler failed");
        return sampler;
    }

    private static void RetireBuffer(ref SDL3GpuBuffer? owner, ref IntPtr handle)
    {
        if (owner == null)
            return;
        owner.Dispose();
        owner = null;
        handle = IntPtr.Zero;
    }

    private static void RetireTexture(ref SDL3GpuTexture? owner, ref IntPtr handle)
    {
        if (owner == null)
            return;
        owner.Dispose();
        owner = null;
        handle = IntPtr.Zero;
    }

    private static InvalidOperationException Failure(string message)
    {
        var error = SDL3.SDL_GetError();
        return new InvalidOperationException(string.IsNullOrEmpty(error)
            ? message
            : $"{message}: {error}");
    }

    private static float AcesFitted(float color)
    {
        const float a = 2.51f;
        const float b = 0.03f;
        const float c = 2.43f;
        const float d = 0.59f;
        const float e = 0.14f;
        return Math.Clamp((color * (a * color + b)) / (color * (c * color + d) + e), 0f, 1f);
    }

    private static byte ToOutputByte(float linear, bool srgbTarget)
    {
        var display = srgbTarget
            ? linear <= 0.0031308f
                ? linear * 12.92f
                : 1.055f * MathF.Pow(linear, 1f / 2.4f) - 0.055f
            : linear;
        return (byte)Math.Clamp((int)MathF.Round(display * 255f), 0, 255);
    }

    private static float SrgbToLinear(float srgb)
    {
        srgb = Math.Clamp(srgb, 0f, 1f);
        return srgb <= 0.04045f
            ? srgb / 12.92f
            : MathF.Pow((srgb + 0.055f) / 1.055f, 2.4f);
    }
}
