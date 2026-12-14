namespace LLShaderCompiler;

public readonly record struct SpirvUniformBlock(uint DescriptorSet, uint Binding, uint SizeBytes);

public enum SpirvResourceKind : byte
{
    Unknown,
    SampledImage,
    StorageImage,
    StorageBuffer,
    UniformBuffer,
    SeparateImage,
    SeparateSampler,
    Unsupported
}

public class ReflectedShader
{
    public uint NumSamplers;
    public uint NumStorageTextures;
    public uint NumStorageBuffers;
    public uint NumUniformBuffers;
    public string EntryPoint;
    public byte[] Code;
    public byte[]? SdlGpuCode;
    public SpirvBindingRemap[] SdlGpuBindingRemaps = [];
    public SpirvUniformBlock[] SdlGpuUniformBlocks = [];

    public ReflectedShader(string entryPoint, byte[] code)
    {
        EntryPoint = entryPoint;
        Code = code;
    }
    public ReflectedShader CloneWithCode(byte[] code)
    {
        var n = (ReflectedShader)MemberwiseClone();
        n.Code = code;
        return n;
    }
}
