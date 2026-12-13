using System.Text;
using Ttmux.Core.Terminal;
using Xunit;

namespace Ttmux.Core.Tests.Terminal;

public class VtFuzzTests
{
    private static readonly string[] Pieces =
    {
        "a", "b", "Z", " ", "あ", "─", "é", "😀", "\r", "\n", "\r\n", "\b", "\t",
        "\x1b[1;31m", "\x1b[0m", "\x1b[7m", "\x1b[44m", "\x1b[38;5;99m", "\x1b[K", "\x1b[1K", "\x1b[2K",
        "\x1b[J", "\x1b[2J", "\x1b[H", "\x1b[3;5H", "\x1b[10;80H", "\x1b[A", "\x1b[2B", "\x1b[3C", "\x1b[D",
        "\x1b[2@", "\x1b[3P", "\x1b[2X", "\x1b[L", "\x1b[2M", "\x1b[2;5r", "\x1b[r", "\x1b[S", "\x1b[T",
        "\x1b[?7l", "\x1b[?7h", "\x1b[?25l", "\x1b[?25h", "\x1b[?1049h", "\x1b[?1049l", "\x1b[4h", "\x1b[4l",
        "\u001bM", "\u001bD", "\u001b7", "\u001b8", "\x1b(0", "\x1b(B", "\x1b]2;t\a",
    };

    private static string RandomStream(int seed, int count)
    {
        var rnd = new Random(seed);
        var sb = new StringBuilder();
        for (var i = 0; i < count; i++) sb.Append(Pieces[rnd.Next(Pieces.Length)]);
        return sb.ToString();
    }

    [Fact]
    public void RandomBytesNeverThrow()
    {
        var rnd = new Random(1);
        var s = new VtScreen(20, 6);
        var p = new VtParser(s);
        for (var i = 0; i < 50000; i++) p.Feed((char)rnd.Next(0, 0x3000));
        Assert.InRange(s.CursorX, 0, s.Cols - 1);
        Assert.InRange(s.CursorY, 0, s.Rows - 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void RandomScreensSurviveSnapshot(int seed)
    {
        var original = new VtScreen(16, 6);
        new VtParser(original).Feed(RandomStream(seed, 400));
        var copy = new VtScreen(16, 6);
        new VtParser(copy).Feed(VtSnapshot.ToAnsi(original));
        for (var y = 0; y < original.Rows; y++)
        for (var x = 0; x < original.Cols; x++)
        {
            var a = original[x, y];
            var b = copy[x, y];
            Assert.True(a.Display == b.Display && a.Width == b.Width && a.Attr == b.Attr,
                $"seed {seed} ({x},{y}) '{a.Display}' {a.Attr} w{a.Width} != '{b.Display}' {b.Attr} w{b.Width}");
        }
        Assert.Equal((original.CursorX, original.CursorY), (copy.CursorX, copy.CursorY));
        Assert.Equal(original.Pen, copy.Pen);
        Assert.Equal(original.AltScreen, copy.AltScreen);
    }

    [Fact]
    public void SplittingTheStreamAnywhereGivesSameScreen()
    {
        var stream = RandomStream(7, 300);
        var whole = new VtScreen(16, 6);
        new VtParser(whole).Feed(stream);
        var rnd = new Random(9);
        var parts = new VtScreen(16, 6);
        var p = new VtParser(parts);
        var i = 0;
        while (i < stream.Length)
        {
            var n = Math.Min(rnd.Next(1, 7), stream.Length - i);
            p.Feed(stream.Substring(i, n));
            i += n;
        }
        Assert.Equal(whole.Text(), parts.Text());
        Assert.Equal((whole.CursorX, whole.CursorY), (parts.CursorX, parts.CursorY));
    }
}
