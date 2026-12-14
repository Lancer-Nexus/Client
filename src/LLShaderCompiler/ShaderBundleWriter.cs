using System.Text;

namespace LLShaderCompiler;

public record GPUProgram(ReflectedShader Vertex, ReflectedShader Fragment);
public record BundledShader(
    uint Features,
    GPUProgram SPIRV,
    GPUProgram? DXIL,
    GPUProgram MSL,
    GLShader? GL);

public class ShaderBundle
{
    public BundledShader[] Shaders = null!;
}

public class ShaderBundleWriter
{
    private const uint BUNDLE_FORMAT_VERSION = 1;
    private const uint SHADER_FORMAT_VERSION = 6;

    public static void Write(Stream outStream, ShaderBundle bundle)
    {
        using var comp = new ZstdSharp.CompressionStream(outStream, 22);
        var writer = new BinaryWriter(comp);
        writer.Write("\b\0LLSHDR"u8);
        writer.Write(BUNDLE_FORMAT_VERSION);
        uint featuresMask = 0;

        var written = new ShaderBytes[bundle.Shaders.Length];
        for (int i = 0; i < bundle.Shaders.Length; i++)
        {
            var shader = bundle.Shaders[i];
            written[i] = new ShaderBytes(
                spirv: GetShaderBytes(shader.SPIRV, shader.GL, includeSdlGpuBindings: true),
                dxil: GetShaderBytes(shader.DXIL),
                msl: GetShaderBytes(shader.MSL),
                gl: shader.GL == null ? null : GetGLBytes(shader.GL));
        }

        int[] offsets = new int[bundle.Shaders.Length];

        int mainOffset = bundle.Shaders.Length * 12 + 20;

        for (int i = 0; i < bundle.Shaders.Length; i++)
        {
            featuresMask |= bundle.Shaders[i].Features;
            offsets[i] = mainOffset;
            mainOffset += written[i].LengthBytes;
        }

        writer.Write(featuresMask);
        writer.Write(bundle.Shaders.Length);
        for (int i = 0; i < bundle.Shaders.Length; i++)
        {
            writer.Write(bundle.Shaders[i].Features);
            writer.Write(offsets[i]);
            writer.Write(written[i].LengthBytes);
        }

        for (int i = 0; i < written.Length; i++)
        {
            written[i].Write(writer);
        }
    }

    static void WriteVarUInt32(BinaryWriter writer, uint u)
    {
        if (u <= 127)
        {
            writer.Write((byte)u);
        }
        else if (u <= 16511)
        {
            u -= 128;
            writer.Write((byte)((u & 0x7f) | 0x80));
            writer.Write((byte)((u >> 7) & 0x7f));
        }
        else if (u <= 2113662)
        {
            u -= 16512;
            writer.Write((byte)((u & 0x7f) | 0x80));
            writer.Write((byte)(((u >> 7) & 0x7f) | 0x80));
            writer.Write((byte)((u >> 14) & 0x7f));
        }
        else if (u <= 270549118)
        {
            u -= 2113663;
            writer.Write((byte)((u & 0x7f) | 0x80));
            writer.Write((byte)(((u >> 7) & 0x7f) | 0x80));
            writer.Write((byte)(((u >> 14) & 0x7f) | 0x80));
            writer.Write((byte)((u >> 21) & 0x7f));
        }
        else
        {
            writer.Write((byte)((u & 0x7f) | 0x80));
            writer.Write((byte)(((u >> 7) & 0x7f) | 0x80));
            writer.Write((byte)(((u >> 14) & 0x7f) | 0x80));
            writer.Write((byte)(((u >> 21) & 0x7f) | 0x80));
            writer.Write((byte)((u >> 28) & 0x7f));
        }
    }

    class ShaderBytes
    {
        public byte[] SPIRV;
        public byte[] DXIL;
        public byte[] MSL;
        public byte[]? GL;

        public int LengthBytes => 24 + SPIRV.Length + DXIL.Length + MSL.Length + (GL?.Length ?? 0);

        public ShaderBytes(byte[] spirv, byte[] dxil, byte[] msl, byte[]? gl)
        {
            SPIRV = spirv;
            DXIL = dxil;
            MSL = msl;
            GL = gl;
        }

        public void Write(BinaryWriter writer)
        {
            writer.Write("shdr"u8);
            writer.Write(SHADER_FORMAT_VERSION);
            writer.Write(SPIRV.Length);
            writer.Write(DXIL.Length);
            writer.Write(MSL.Length);
            writer.Write(GL?.Length ?? 0);
            writer.Write(SPIRV);
            writer.Write(DXIL);
            writer.Write(MSL);
            if (GL != null)
            {
                writer.Write(GL);
            }
        }
    }

    static void WriteUTF8(BinaryWriter writer, string str)
    {
        var bytes = Encoding.UTF8.GetBytes(str);
        WriteVarUInt32(writer, (uint)bytes.Length);
        writer.Write(bytes);
    }

    static byte[] GetShaderBytes(GPUProgram? sh, GLShader? gl = null, bool includeSdlGpuBindings = false)
    {
        if (sh == null)
        {
            return "NULL\0"u8.ToArray();
        }
        var ms = new MemoryStream();
        var writer = new BinaryWriter(ms);
        WriteStage(writer, sh.Vertex, gl?.Textures, includeSdlGpuBindings);
        WriteStage(writer, sh.Fragment, gl?.Textures, includeSdlGpuBindings);
        return ms.ToArray();
    }

    static void WriteStage(BinaryWriter writer, ReflectedShader shader,
        IReadOnlyList<GLTextureBinding>? glTextures, bool includeSdlGpuBindings)
    {
        WriteVarUInt32(writer, shader.NumSamplers);
        WriteVarUInt32(writer, shader.NumStorageTextures);
        WriteVarUInt32(writer, shader.NumStorageBuffers);
        WriteVarUInt32(writer, shader.NumUniformBuffers);
        IReadOnlyList<SpirvBindingRemap> remaps = includeSdlGpuBindings
            ? shader.SdlGpuBindingRemaps
            : Array.Empty<SpirvBindingRemap>();
        WriteVarUInt32(writer, (uint)remaps.Count);
        foreach (var remap in remaps)
        {
            WriteVarUInt32(writer, remap.DescriptorSet);
            WriteVarUInt32(writer, remap.OriginalBinding);
            WriteVarUInt32(writer, remap.SdlBinding);
            WriteVarUInt32(writer, (uint)remap.Kind);
            WriteVarUInt32(writer, remap.ResourceSlot);
            var samplerSlot = remap.SamplerSlot;
            if (remap.Kind == SpirvResourceKind.SampledImage)
            {
                if (glTextures == null || glTextures.Count == 0)
                {
                    // Bundles with no GL-stage metadata use already-combined
                    // sampled-image descriptors, where tN and sN share N.
                    samplerSlot = remap.OriginalBinding;
                }
                else
                {
                    var matches = glTextures.Where(x => x.Unit == remap.OriginalBinding)
                        .Select(x => x.Sampler).Distinct().ToArray();
                    samplerSlot = matches.Length == 1
                        ? checked((uint)matches[0])
                        : uint.MaxValue;
                }
            }
            WriteVarUInt32(writer, samplerSlot);
        }
        IReadOnlyList<SpirvUniformBlock> uniformBlocks = includeSdlGpuBindings
            ? shader.SdlGpuUniformBlocks
            : Array.Empty<SpirvUniformBlock>();
        WriteVarUInt32(writer, (uint)uniformBlocks.Count);
        foreach (var block in uniformBlocks)
        {
            WriteVarUInt32(writer, block.DescriptorSet);
            WriteVarUInt32(writer, block.Binding);
            WriteVarUInt32(writer, block.SizeBytes);
        }
        WriteUTF8(writer, shader.EntryPoint);
        var code = includeSdlGpuBindings ? shader.SdlGpuCode ?? shader.Code : shader.Code;
        WriteVarUInt32(writer, (uint)code.Length);
        writer.Write(code);
    }

    static byte[] GetGLBytes(GLShader gl)
    {
        var ms = new MemoryStream();
        var writer = new BinaryWriter(ms);
        writer.Write("\0GL\0"u8);
        WriteVarUInt32(writer, (uint)gl.Inputs.Count);
        foreach (var input in gl.Inputs)
        {
            WriteVarUInt32(writer, (uint)input.Location);
            WriteUTF8(writer, input.Identifier);
        }

        WriteVarUInt32(writer, (uint)gl.Textures.Count);
        foreach (var texture in gl.Textures)
        {
            WriteUTF8(writer, texture.Identifier);
            WriteVarUInt32(writer, (uint)texture.Unit);
            WriteVarUInt32(writer, (uint)texture.Sampler);
        }

        WriteVarUInt32(writer, (uint)gl.Buffers.Count);
        foreach (var buffer in gl.Buffers)
        {
            WriteVarUInt32(writer, (uint)buffer.Location);
            WriteVarUInt32(writer, (uint)buffer.MaxElements);
            WriteUTF8(writer, buffer.Identifier);
        }

        WriteVarUInt32(writer, (uint)gl.Uniforms.Count);
        foreach (var uniform in gl.Uniforms)
        {
            WriteVarUInt32(writer, (uint)uniform.Location);
            WriteVarUInt32(writer, (uint)uniform.SizeBytes);
            writer.Write(uniform.Integer ? (byte)1 : (byte)0);
            WriteUTF8(writer, uniform.Identifier);
        }

        WriteUTF8(writer, gl.VertexSource);
        WriteUTF8(writer, gl.FragmentSource);
        return ms.ToArray();
    }
}
