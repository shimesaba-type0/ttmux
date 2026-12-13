using Ttmux.Core.Terminal;
using Xunit;

namespace Ttmux.Core.Tests.Terminal;

public class LogTimestampsTests
{
    [Fact]
    public void RemovesTeraTermStampsAtLineStart()
    {
        var f = new LogTimestamps();
        var s = f.Filter("[Sun Dec 13 10:18:55.123 2026] show ver\r\n[Sun Dec 13 10:18:56.001 2026] IOS 15\r\n");
        Assert.Equal("show ver\r\nIOS 15\r\n", s);
    }

    [Fact]
    public void KeepsPromptsInBrackets()
    {
        var f = new LogTimestamps();
        Assert.Equal("[user@host ~]$ ls\n[ok] done\n", f.Filter("[user@host ~]$ ls\n[ok] done\n"));
    }

    [Fact]
    public void KeepsBracketsInsideLine()
    {
        var f = new LogTimestamps();
        Assert.Equal("x [10:00:00] y", f.Filter("x [10:00:00] y"));
    }

    [Fact]
    public void HandlesStampSplitAcrossChunks()
    {
        var f = new LogTimestamps();
        var a = f.Filter("line1\n[2026-12-13 10:");
        var b = f.Filter("18:55] line2\n");
        Assert.Equal("line1\nline2\n", a + b);
    }

    [Fact]
    public void ElapsedStamps()
    {
        var f = new LogTimestamps();
        Assert.Equal("a\nb", f.Filter("[0:00:01.234] a\n[0:00:02.000] b"));
    }

    [Fact]
    public void FlushReturnsHeldText()
    {
        var f = new LogTimestamps();
        Assert.Equal("", f.Filter("[12:00"));
        Assert.Equal("[12:00", f.Flush());
    }
}
