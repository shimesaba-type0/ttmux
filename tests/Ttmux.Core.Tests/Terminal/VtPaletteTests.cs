using Ttmux.Core.Terminal;

namespace Ttmux.Core.Tests.Terminal;

public class VtPaletteTests
{
    [Fact]
    public void 番号の色()
    {
        Assert.Equal(0x000000, VtPalette.Indexed(0));
        Assert.Equal(0xFFFFFF, VtPalette.Indexed(15));
        Assert.Equal(0x000000, VtPalette.Indexed(16));
        Assert.Equal(0xFF0000, VtPalette.Indexed(196));
        Assert.Equal(0xFFFFFF, VtPalette.Indexed(231));
        Assert.Equal(0x080808, VtPalette.Indexed(232));
        Assert.Equal(0xEEEEEE, VtPalette.Indexed(255));
    }

    [Fact]
    public void 既定の色と反転と太字()
    {
        Assert.Equal((VtPalette.DefaultForeground, VtPalette.DefaultBackground), VtPalette.Resolve(VtAttr.Default));
        var inverse = VtAttr.Default with { Style = VtStyle.Inverse };
        Assert.Equal((VtPalette.DefaultBackground, VtPalette.DefaultForeground), VtPalette.Resolve(inverse));
        var boldRed = new VtAttr(VtColor.Indexed(1), VtColor.Default, VtStyle.Bold);
        Assert.Equal(VtPalette.Indexed(9), VtPalette.Resolve(boldRed).Fg);
        var rgb = new VtAttr(VtColor.Rgb(1, 2, 3), VtColor.Indexed(4), VtStyle.None);
        Assert.Equal((0x010203, VtPalette.Indexed(4)), VtPalette.Resolve(rgb));
    }

    [Fact]
    public void 見えない文字は背景と同じ色()
    {
        var hidden = new VtAttr(VtColor.Indexed(2), VtColor.Indexed(0), VtStyle.Hidden);
        var (fg, bg) = VtPalette.Resolve(hidden);
        Assert.Equal(bg, fg);
    }
}
