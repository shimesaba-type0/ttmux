using Ttmux.Core.Terminal;
using Xunit;

namespace Ttmux.Core.Tests.Terminal;

public class VtSnapshotTests
{
    private static VtScreen Run(int cols, int rows, string text, bool ambiguousWide = false)
    {
        var s = new VtScreen(cols, rows, ambiguousWide);
        new VtParser(s).Feed(text);
        return s;
    }

    private static void AssertSame(VtScreen a, VtScreen b)
    {
        Assert.Equal((a.Cols, a.Rows), (b.Cols, b.Rows));
        Assert.Equal(a.AltScreen, b.AltScreen);
        for (var y = 0; y < a.Rows; y++)
        for (var x = 0; x < a.Cols; x++)
        {
            var ca = a[x, y];
            var cb = b[x, y];
            Assert.True(ca.Display == cb.Display && ca.Width == cb.Width && ca.Attr == cb.Attr,
                $"({x},{y}) '{ca.Display}' {ca.Attr} != '{cb.Display}' {cb.Attr}");
        }
        Assert.Equal((a.CursorX, a.CursorY), (b.CursorX, b.CursorY));
        Assert.Equal(a.WrapPending, b.WrapPending);
        Assert.Equal(a.Pen, b.Pen);
        Assert.Equal((a.ScrollTop, a.ScrollBottom), (b.ScrollTop, b.ScrollBottom));
        Assert.Equal(a.AutoWrap, b.AutoWrap);
        Assert.Equal(a.CursorVisible, b.CursorVisible);
        Assert.Equal(a.Title, b.Title);
    }

    private static void RoundTrip(int cols, int rows, string text, bool ambiguousWide = false)
    {
        var original = Run(cols, rows, text, ambiguousWide);
        var copy = Run(cols, rows, VtSnapshot.ToAnsi(original), ambiguousWide);
        AssertSame(original, copy);
    }

    [Fact]
    public void PlainText() => RoundTrip(10, 4, "hello\r\nworld\r\n$ ");

    [Fact]
    public void ColorsAndStyles() =>
        RoundTrip(12, 3, "\x1b[1;31mred\x1b[0m \x1b[48;5;22;38;2;9;8;7mrgb\x1b[4m_u\x1b[41m\x1b[K\r\n\x1b[7minv");

    [Fact]
    public void FullLastColumnKeepsWrapPending() => RoundTrip(4, 3, "abcd\r\nefgh");

    [Fact]
    public void WrapPendingAfterWideChar() => RoundTrip(4, 2, "abあ");

    [Fact]
    public void WideAndCombiningChars() => RoundTrip(8, 2, "あいé😀\r\n─○", ambiguousWide: true);

    [Fact]
    public void ScrollRegionModesAndPen() =>
        RoundTrip(10, 6, "x\x1b[2;5r\x1b[?25l\x1b[3;4H\x1b[32;1m");

    [Fact]
    public void AltScreenKeepsMainUnderneath()
    {
        var original = Run(10, 4, "main\r\n$ \x1b[?1049hfull\x1b[3;2Hscreen");
        var copy = Run(10, 4, VtSnapshot.ToAnsi(original));
        AssertSame(original, copy);
        for (var y = 0; y < original.Rows; y++) Assert.Equal(original.MainRowText(y), copy.MainRowText(y));
    }

    [Fact]
    public void TitleSurvives() => RoundTrip(10, 2, "\x1b]2;core-sw1\a$ ");

    [Fact]
    public void NoAutoWrapSurvives() => RoundTrip(5, 2, "\x1b[?7labcdefg");
}
