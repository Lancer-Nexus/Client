using LibreLancer.Graphics.Backends.OpenGL;
using Xunit;

namespace LibreLancer.Tests;

public sealed class OpenGlVersionStringTests
{
    [Theory]
    [InlineData("4.3.0 NVIDIA 580.196.07", 4, 3)]
    [InlineData("4.6 (Core Profile) Mesa 25.2.8", 4, 6)]
    [InlineData("3.3.0 Intel", 3, 3)]
    public void ParsesMajorAndMinorAndIgnoresReleaseSuffix(string version, int expectedMajor,
        int expectedMinor)
    {
        Assert.True(GL.TryParseVersionString(version, out var major, out var minor));
        Assert.Equal(expectedMajor, major);
        Assert.Equal(expectedMinor, minor);
    }

    [Theory]
    [InlineData("")]
    [InlineData("NVIDIA 580.196")]
    [InlineData("4.x.0 NVIDIA")]
    [InlineData("4. NVIDIA")]
    public void RejectsMalformedVersionStrings(string version)
    {
        Assert.False(GL.TryParseVersionString(version, out _, out _));
    }
}
