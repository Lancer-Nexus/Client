using System;
using LibreLancer;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Backends.SDL3Gpu;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Platforms;
using LibreLancer.Utf.Dfm;
using LibreLancer.Utf.Vms;
using Xunit;

public class SDL3GpuVertexInputLayoutTests
{
    [Fact]
    public void MapsRetailFvfSlotsFormatsAndOffsets()
    {
        var vertexType = new FVFVertex(D3DFVF.XYZ | D3DFVF.NORMAL | D3DFVF.DIFFUSE | D3DFVF.TEX4);

        var layout = SDL3GpuVertexInputLayout.From(vertexType);

        Assert.Equal(60u, layout.Stride);
        Assert.Collection(layout.Attributes,
            attribute => AssertAttribute(attribute, VertexSlots.Position, SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3, 0),
            attribute => AssertAttribute(attribute, VertexSlots.Normal, SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT3, 12),
            attribute => AssertAttribute(attribute, VertexSlots.Color, SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4_NORM, 24),
            attribute => AssertAttribute(attribute, VertexSlots.Texture1, SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2, 28),
            attribute => AssertAttribute(attribute, VertexSlots.Texture2, SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2, 36),
            attribute => AssertAttribute(attribute, VertexSlots.Texture3, SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2, 44),
            attribute => AssertAttribute(attribute, VertexSlots.Texture4, SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2, 52));
    }

    [Fact]
    public void MapsDfmSkinningIdsAsUnsignedIntegerAttributes()
    {
        var layout = SDL3GpuVertexInputLayout.From(new DfmTangentVertex());

        Assert.Equal(76u, layout.Stride);
        var boneIds = Assert.Single(layout.Attributes, x => x.location == VertexSlots.BoneIds);
        Assert.Equal(SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_UBYTE4, boneIds.format);
        Assert.Equal(56u, boneIds.offset);
        var boneWeights = Assert.Single(layout.Attributes, x => x.location == VertexSlots.BoneWeights);
        Assert.Equal(SDL3.SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT4, boneWeights.format);
        Assert.Equal(40u, boneWeights.offset);
    }

    [Fact]
    public void RejectsVertexElementsThatExceedStride()
    {
        var vertexType = new TestVertexType(new VertexDeclaration(4,
            new VertexElement(VertexSlots.Position, 2, VertexElementType.Float, false, 0)));

        Assert.Throws<InvalidOperationException>(() => SDL3GpuVertexInputLayout.From(vertexType));
    }

    [Fact]
    public void RequiresCoverageTriangleForGeometryReadback()
    {
        Assert.Throws<ArgumentException>(() => SDL3GpuSmoke.RequireCoverageTriangle(null));
        Assert.Throws<ArgumentException>(() => SDL3GpuSmoke.RequireCoverageTriangle([0, 0, 1, 1, 2]));
        Assert.Equal(new float[] { 0, 0, 1, 0, 0, 1 },
            SDL3GpuSmoke.RequireCoverageTriangle([0, 0, 1, 0, 0, 1]));
    }

    [Fact]
    public void ShadowSmokeUniformsMatchTheProductionCascadeBlockLayout()
    {
        var type = typeof(SDL3GpuSmoke.ShadowSmokeParameters);
        Assert.Equal(160, System.Runtime.InteropServices.Marshal.SizeOf(type));
        Assert.Equal(0, System.Runtime.InteropServices.Marshal.OffsetOf(type, "ViewProjection").ToInt32());
        Assert.Equal(64, System.Runtime.InteropServices.Marshal.OffsetOf(type, "FarViewProjection").ToInt32());
        Assert.Equal(128, System.Runtime.InteropServices.Marshal.OffsetOf(type, "Values").ToInt32());
        Assert.Equal(144, System.Runtime.InteropServices.Marshal.OffsetOf(type, "CameraAndSplit").ToInt32());
    }

    private static void AssertAttribute(SDL3.SDL_GPUVertexAttribute attribute, int location,
        SDL3.SDL_GPUVertexElementFormat format, uint offset)
    {
        Assert.Equal((uint)location, attribute.location);
        Assert.Equal(0u, attribute.buffer_slot);
        Assert.Equal(format, attribute.format);
        Assert.Equal(offset, attribute.offset);
    }

    private sealed class TestVertexType(VertexDeclaration declaration) : IVertexType
    {
        public VertexDeclaration GetVertexDeclaration() => declaration;
    }
}
