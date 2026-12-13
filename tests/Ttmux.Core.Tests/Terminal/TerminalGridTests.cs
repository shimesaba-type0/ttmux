using Ttmux.Core.Terminal;
using Xunit;

namespace Ttmux.Core.Tests.Terminal;

public class TerminalGridTests
{
    [Fact]
    public void ParsesVtFont()
    {
        Assert.True(TerminalGrid.TryParseVtFont("Terminal,0,-12,128", out var f));
        Assert.Equal(new TerminalGrid.VtFont("Terminal", 0, -12, 128), f);
        Assert.True(TerminalGrid.TryParseVtFont("ＭＳ ゴシック, 0, -16", out var g));
        Assert.Equal("ＭＳ ゴシック", g.Name);
        Assert.Equal(-16, g.Height);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Terminal")]
    [InlineData("Terminal,0,x")]
    [InlineData(",0,-12")]
    public void RejectsBrokenFont(string value) => Assert.False(TerminalGrid.TryParseVtFont(value, out _));

    [Fact]
    public void FitsColumnsAndRows()
    {
        Assert.Equal((80, 24), TerminalGrid.Fit(645, 390, 8, 16));
        Assert.Equal((1, 1), TerminalGrid.Fit(3, 3, 8, 16));
        Assert.Equal((80, 24), TerminalGrid.Fit(100, 100, 0, 16));
    }

    [Fact]
    public void CharWidths()
    {
        Assert.Equal(1, CharWidth.Of('a'));
        Assert.Equal(2, CharWidth.Of('あ'));
        Assert.Equal(2, CharWidth.Of('漢'));
        Assert.Equal(2, CharWidth.Of(0xFF21)); // Ａ
        Assert.Equal(0, CharWidth.Of(0x0301));
        Assert.Equal(1, CharWidth.Of('─'));
        Assert.Equal(2, CharWidth.Of('─', ambiguousWide: true));
        Assert.Equal(2, CharWidth.Of(0x1F600));
    }
}
