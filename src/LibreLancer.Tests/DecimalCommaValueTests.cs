using LibreLancer.Data.Ini;
using Xunit;

namespace LibreLancer.Tests;

/// <summary>
/// Discovery writes scalar floats with a decimal comma ("0,5", "20,0"). The INI
/// reader splits on ',' so a single-value field receives two integer components;
/// without joining them back, 0,5 became 0.
/// </summary>
public class DecimalCommaValueTests
{
    private static Entry Entry(params int[] components)
    {
        var entry = new Entry(new Section("Test"), "value");
        foreach (var component in components)
        {
            entry.Add(new Int32Value(component));
        }

        return entry;
    }

    [Fact]
    public void JoinsDecimalCommaIntoFraction()
    {
        Assert.True(ParseHelpers.IsDecimalCommaPair(Entry(0, 5)));
        Assert.Equal(0.5f, ParseHelpers.ScalarFloat(Entry(0, 5)));
    }

    [Theory]
    [InlineData(1, 0, 1.0f)]
    [InlineData(20, 0, 20.0f)]
    [InlineData(-1, 5, -1.5f)]
    [InlineData(1, 8, 1.8f)]
    public void JoinsWholeAndFraction(int whole, int fraction, float expected)
    {
        Assert.Equal(expected, ParseHelpers.ScalarFloat(Entry(whole, fraction)));
    }

    [Fact]
    public void SingleComponentStaysUnchanged()
    {
        Assert.False(ParseHelpers.IsDecimalCommaPair(Entry(5)));
        Assert.Equal(5f, ParseHelpers.ScalarFloat(Entry(5)));
    }

    [Fact]
    public void ThreeComponentsAreNotADecimalComma()
    {
        Assert.False(ParseHelpers.IsDecimalCommaPair(Entry(1, 2, 3)));
    }
}