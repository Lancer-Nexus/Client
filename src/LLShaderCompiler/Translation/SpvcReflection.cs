using LLShaderCompiler.SPIRVCross;

namespace LLShaderCompiler;

using static SpvcHelpers;

public static class SpvcReflection
{
    static void DescError(spvc_compiler compiler, ShaderStage stage, uint id, uint expected, uint actual)
    {
        throw new ShaderCompilerException(ShaderError.InvalidDescriptorSet, "",0,0,
            $"Expected {stage.ToString().ToLower()} descriptor set {expected} for '{Spvc.compiler_get_name(compiler, id)}', got {actual}.");
    }

    static unsafe void AddResourceKinds(spvc_compiler compiler, spvc_reflected_resource* resources,
        nuint count, ShaderStage stage, uint expectedSet, SpirvResourceKind kind,
        Dictionary<uint, SpirvResourceKind> kinds)
    {
        for (nuint i = 0; i < count; i++)
        {
            var resource = resources[i];
            var set = Spvc.compiler_get_decoration(compiler, resource.id, SpvDecoration.SpvDecorationDescriptorSet);
            if (set != expectedSet)
                DescError(compiler, stage, resource.id, expectedSet, set);
            var binding = Spvc.compiler_get_decoration(compiler, resource.id, SpvDecoration.SpvDecorationBinding);
            if (kinds.TryGetValue(resource.id, out var existing) && existing != kind)
                throw new ShaderCompilerException(ShaderError.InvalidDescriptorSet, "", 0, 0,
                    $"SPIR-V resource {resource.id} has conflicting reflected resource types.");
            kinds[resource.id] = kind;
        }
    }

    public static GPUProgram ReflectProgram(byte[] vertex, byte[] fragment, string file = "")
    {
        return new GPUProgram(ReflectShader(vertex, ShaderStage.Vertex, file),
            ReflectShader(fragment, ShaderStage.Fragment, file));
    }

    static unsafe ReflectedShader ReflectShader(byte[] spirv, ShaderStage stage, string file)
    {
        using var ctx = ContextHandle.Create();

        uint textureSet = stage == ShaderStage.Fragment ? 2U : 0U;
        uint uniformSet = stage == ShaderStage.Fragment ? 3U : 1U;
        var resourceKinds = new Dictionary<uint, SpirvResourceKind>();

        spvc_parsed_ir ir;
        spvc_compiler compiler;
        spvc_resources resources;
        fixed (byte* code = spirv)
        {
            RC(ctx, Spvc.context_parse_spirv(ctx, (uint*)code, (nuint)(spirv.Length / 4), &ir));
        }

        RC(ctx, Spvc.context_create_compiler(ctx, spvc_backend.None, ir, spvc_capture_mode.TakeOwnership, &compiler));
        RC(ctx, Spvc.compiler_create_shader_resources(compiler, &resources));

        spvc_reflected_resource* reflectedResources;

        nuint numTextureSamplers;
        nuint numSeparateSamplers = 0;
        RC(ctx, Spvc.resources_get_resource_list_for_type(resources, spvc_resource_type.SampledImage, &reflectedResources, &numTextureSamplers));
        AddResourceKinds(compiler, reflectedResources, numTextureSamplers, stage, textureSet,
            SpirvResourceKind.SampledImage, resourceKinds);

        for (nuint i = 0; i < numTextureSamplers; i++)
        {
            var set = Spvc.compiler_get_decoration(compiler, reflectedResources[i].id, SpvDecoration.SpvDecorationDescriptorSet);
            if (set != textureSet)
            {
               DescError(compiler, stage, reflectedResources[i].id, textureSet, set);
            }
        }
        if (numTextureSamplers == 0)
        {
            RC(ctx, Spvc.resources_get_resource_list_for_type(resources, spvc_resource_type.SeparateSamplers, &reflectedResources, &numSeparateSamplers));
            numTextureSamplers = numSeparateSamplers;
            AddResourceKinds(compiler, reflectedResources, numSeparateSamplers, stage, textureSet,
                SpirvResourceKind.SeparateSampler, resourceKinds);
        }


        nuint numStorageTextures;
        RC(ctx, Spvc.resources_get_resource_list_for_type(resources, spvc_resource_type.StorageImage, &reflectedResources, &numStorageTextures));
        AddResourceKinds(compiler, reflectedResources, numStorageTextures, stage, textureSet,
            SpirvResourceKind.StorageImage, resourceKinds);

        for (nuint i = 0; i < numStorageTextures; i++)
        {
            var set = Spvc.compiler_get_decoration(compiler, reflectedResources[i].id, SpvDecoration.SpvDecorationDescriptorSet);
            if (set != textureSet)
            {
                DescError(compiler, stage, reflectedResources[i].id, textureSet, set);
            }
        }

        nuint numSeparateImages;
        RC(ctx,
            Spvc.resources_get_resource_list_for_type(resources, spvc_resource_type.SeparateImage, &reflectedResources,
                &numSeparateImages));
        AddResourceKinds(compiler, reflectedResources, numSeparateImages, stage, textureSet,
            SpirvResourceKind.SeparateImage, resourceKinds);
        numStorageTextures += (numSeparateImages - numSeparateSamplers);

        nuint numStorageBuffers;
        RC(ctx, Spvc.resources_get_resource_list_for_type(resources, spvc_resource_type.StorageBuffer, &reflectedResources, &numStorageBuffers));
        AddResourceKinds(compiler, reflectedResources, numStorageBuffers, stage, textureSet,
            SpirvResourceKind.StorageBuffer, resourceKinds);

        for (nuint i = 0; i < numStorageBuffers; i++)
        {
            var set = Spvc.compiler_get_decoration(compiler, reflectedResources[i].id, SpvDecoration.SpvDecorationDescriptorSet);
            if (set != textureSet)
            {
                DescError(compiler, stage, reflectedResources[i].id, textureSet, set);
            }
        }

        nuint numUniformBuffers;
        RC(ctx, Spvc.resources_get_resource_list_for_type(resources, spvc_resource_type.UniformBuffer, &reflectedResources, &numUniformBuffers));
        AddResourceKinds(compiler, reflectedResources, numUniformBuffers, stage, uniformSet,
            SpirvResourceKind.UniformBuffer, resourceKinds);

        var uniformBlocks = new SpirvUniformBlock[checked((int)numUniformBuffers)];
        for (nuint i = 0; i < numUniformBuffers; i++)
        {
            var resource = reflectedResources[i];
            var set = Spvc.compiler_get_decoration(compiler, resource.id, SpvDecoration.SpvDecorationDescriptorSet);
            if (set != uniformSet)
            {
                DescError(compiler, stage, resource.id, uniformSet, set);
            }

            var binding = Spvc.compiler_get_decoration(compiler, resource.id, SpvDecoration.SpvDecorationBinding);
            nuint blockSize;
            RC(ctx, Spvc.compiler_get_declared_struct_size(compiler,
                Spvc.compiler_get_type_handle(compiler, resource.base_type_id), &blockSize));
            var alignedSize = checked((blockSize + 15) & ~(nuint)15);
            if (blockSize == 0 || alignedSize > uint.MaxValue)
                throw new ShaderCompilerException(ShaderError.InvalidDescriptorSet, file, 0, 0,
                    $"Uniform block '{Spvc.compiler_get_name(compiler, resource.id)}' has an invalid size.");
            uniformBlocks[checked((int)i)] = new SpirvUniformBlock(set, binding, (uint)alignedSize);
        }

        var compacted = SpirvBindingCompactor.Compact(spirv, file, stage, resourceKinds);
        return new ReflectedShader("main", spirv)
        {
            NumSamplers = checked((uint)numTextureSamplers),
            NumStorageTextures = checked((uint)numStorageTextures),
            NumStorageBuffers = checked((uint)numStorageBuffers),
            NumUniformBuffers = checked((uint)numUniformBuffers),
            SdlGpuCode = compacted.Code,
            SdlGpuBindingRemaps = compacted.Bindings,
            SdlGpuUniformBlocks = uniformBlocks
        };
    }
}
