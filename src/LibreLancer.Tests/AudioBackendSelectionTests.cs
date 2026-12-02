using LibreLancer.Media;
using Xunit;

namespace LibreLancer.Tests;

public sealed class AudioBackendSelectionTests
{
    [Theory]
    [InlineData("auto", true, true)]
    [InlineData("AUTO", true, true)]
    [InlineData("auto", false, false)]
    [InlineData("sdl3", true, false)]
    [InlineData("openal", true, false)]
    public void AutoModeKeepsOpenAlWhenHrtfIsActive(string backend, bool hrtfActive, bool expected)
    {
        Assert.Equal(expected, AudioManager.ShouldKeepOpenAlForHrtf(backend, hrtfActive));
    }
}
