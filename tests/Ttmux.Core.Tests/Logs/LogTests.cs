using System.Text;
using Ttmux.Core.Logs;
using Xunit;

namespace Ttmux.Core.Tests.Logs;

public class LogTests
{
    [Fact]
    public void 制御文字とエスケープを取り除く()
    {
        Assert.Equal("ok\nnext", LogText.Clean("\x1b[1;32mok\x1b[0m\r\nnext"));
        Assert.Equal("title gone", LogText.Clean("\x1b]0;user@host\atitle gone"));
        Assert.Equal("abd", LogText.Clean("abc\bd"));
        Assert.Equal("a\tb\nc", LogText.Clean("a\tb\rc\x07"));
        Assert.Equal("x", LogText.Clean("\x1b(Bx"));
    }

    [Fact]
    public void 増えた分だけ読む_元のファイルは変えない()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "line1\n", new UTF8Encoding(false));
            var f = new LogFollower(path);
            Assert.Equal("line1\n", f.ReadNew());
            Assert.Equal("", f.ReadNew());
            File.AppendAllText(path, "ログ2\n", new UTF8Encoding(false));
            Assert.Equal("ログ2\n", f.ReadNew());
            Assert.Equal("line1\nログ2\n", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 文字の途中で切れても次で続きが読める()
    {
        var path = Path.GetTempFileName();
        try
        {
            var bytes = Encoding.UTF8.GetBytes("あいう");
            File.WriteAllBytes(path, bytes[..4]);
            var f = new LogFollower(path);
            var first = f.ReadNew();
            using (var s = new FileStream(path, FileMode.Append)) s.Write(bytes, 4, bytes.Length - 4);
            Assert.Equal("あいう", first + f.ReadNew());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ShiftJISのログと_作り直されたログ()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var sjis = Encoding.GetEncoding(932);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, sjis.GetBytes("接続しました\r\n"));
            var f = new LogFollower(path);
            Assert.Equal("接続しました\r\n", f.ReadNew());
            File.WriteAllBytes(path, sjis.GetBytes("新"));
            Assert.Equal("新", f.ReadNew());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 書き込み中のファイルも読める()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);
            writer.Write(Encoding.UTF8.GetBytes("abc"));
            writer.Flush();
            Assert.Equal("abc", new LogFollower(path).ReadNew());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 大きなログは最後だけ読む()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "0123456789");
            var f = new LogFollower(path);
            Assert.True(f.SkipToTail(4));
            Assert.Equal("6789", f.ReadNew());
            Assert.False(new LogFollower(path).SkipToTail(100));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void 最後だけ読むときは行の頭から読む()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "あいうえお\nかきく\nけこ", new System.Text.UTF8Encoding(false));
            var f = new LogFollower(path);
            Assert.True(f.SkipToTail(14)); // 「かきく」の途中から
            Assert.Equal("けこ", f.ReadNew());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
