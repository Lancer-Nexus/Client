using System.Reflection;
using LibreLancer.Graphics;
using Xunit;

namespace LibreLancer.Tests;

public class GLTextureSlotCapacityTests
{
    [Fact]
    public void OpenGlBindingCacheIncludesEverySharedTextureSlot()
    {
        const int PbrDetailTextureUnit = 8;
        Assert.True(TextureSlots.Capacity > PbrDetailTextureUnit);

        var bindType = typeof(TextureSlots).Assembly.GetType(
            "LibreLancer.Graphics.Backends.OpenGL.GLBind");
        Assert.NotNull(bindType);
        var textureCache = bindType.GetField("textures",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(textureCache);

        var slots = Assert.IsType<int[]>(textureCache.GetValue(null));
        Assert.Equal(TextureSlots.Capacity, slots.Length);
    }
}
