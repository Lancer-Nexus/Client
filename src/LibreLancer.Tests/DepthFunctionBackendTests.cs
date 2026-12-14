using System;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Backends.OpenGL;
using LibreLancer.Graphics.Vertices;
using Xunit;

namespace LibreLancer.Tests;

public class DepthFunctionBackendTests
{
    [Fact]
    public void Less_MapsToOpenGlLess()
    {
        Assert.Equal(GL.GL_LESS, DepthFunction.Less.ToGL());
    }

    [Fact]
    public void LessEqual_MapsToOpenGlLessEqual()
    {
        Assert.Equal(GL.GL_LEQUAL, DepthFunction.LessEqual.ToGL());
    }

    [Fact]
    public void InvalidDepthFunction_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ((DepthFunction)99).ToGL());
    }

    [Theory]
    [InlineData(VertexElementType.Float, GL.GL_FLOAT)]
    [InlineData(VertexElementType.UnsignedShort, GL.GL_UNSIGNED_SHORT)]
    [InlineData(VertexElementType.UnsignedByte, GL.GL_UNSIGNED_BYTE)]
    [InlineData(VertexElementType.Short, GL.GL_SHORT)]
    public void VertexElementType_MapsToOpenGl(VertexElementType type, int expected)
    {
        Assert.Equal(expected, type.ToGL());
    }

    [Fact]
    public void InvalidVertexElementType_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ((VertexElementType)99).ToGL());
    }

    [Theory]
    [InlineData(WrapMode.ClampToEdge, GL.GL_CLAMP_TO_EDGE)]
    [InlineData(WrapMode.ClampToBorder, GL.GL_CLAMP_TO_BORDER)]
    [InlineData(WrapMode.MirroredRepeat, GL.GL_MIRRORED_REPEAT)]
    [InlineData(WrapMode.Repeat, GL.GL_REPEAT)]
    public void WrapMode_MapsToOpenGl(WrapMode mode, int expected)
    {
        Assert.Equal(expected, mode.ToGL());
    }

    [Fact]
    public void InvalidWrapMode_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ((WrapMode)99).ToGL());
    }
}
