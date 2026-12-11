using Ttmux.Core.TeraTerm;
using Xunit;

namespace Ttmux.Core.Tests.TeraTerm;

public class ColorPairTests
{
    [Fact]
    public void ParsesAndFormats()
    {
        Assert.True(ColorPair.TryParse(" #fff / #3A1010 ", out var p));
        Assert.Equal(new RgbColor(255, 255, 255), p.Fg);
        Assert.Equal("#FFFFFF/#3A1010", p.ToString());
        Assert.Equal(new ColorPair(p.Bg, p.Fg), p.Swapped);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#FFFFFF")]
    [InlineData("#FFFFFF/#GG0000")]
    [InlineData("#FFFFFF/#000000/#111111")]
    public void RejectsBadText(string? text) => Assert.False(ColorPair.TryParse(text, out _));

    [Fact]
    public void PresetsAreAllValid() => Assert.All(ColorPair.Presets, p => Assert.NotEqual(default, p));

    [Fact]
    public void MacroSendsOsc10And11()
    {
        var ttl = LiveColorMacro.Build(new ColorPair(new RgbColor(255, 255, 255), new RgbColor(0x3A, 0x10, 0x10)));
        Assert.Contains("dispstr #27']10;rgb:ff/ff/ff'#27'\\'", ttl);
        Assert.Contains("dispstr #27']11;rgb:3a/10/10'#27'\\'", ttl);
        Assert.EndsWith("end\r\n", ttl);
    }
}
