using LibreLancer.Graphics;
using Xunit;

namespace LibreLancer.Tests;

public class ScreenSpaceAmbientOcclusionOffsetTests
{
    [Fact]
    public void IntermediateTargetUsesLocalOrigin()
    {
        Assert.Equal(Point.Zero, ScreenSpaceAmbientOcclusionPass.ResolveTargetOffset(new Point(0, 101), true));
    }

    [Fact]
    public void DrawableTargetRetainsCallerOffset()
    {
        var offset = new Point(0, 101);
        Assert.Equal(offset, ScreenSpaceAmbientOcclusionPass.ResolveTargetOffset(offset, false));
    }
}
