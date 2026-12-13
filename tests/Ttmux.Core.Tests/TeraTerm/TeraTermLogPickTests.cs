using Ttmux.Core.TeraTerm;
using Xunit;

namespace Ttmux.Core.Tests.TeraTerm;

public class TeraTermLogPickTests
{
    private static DateTime Time(string p) => p.Contains("new") ? new DateTime(2026, 12, 13) : new DateTime(2026, 1, 1);

    [Fact]
    public void PrefersLogFolder()
    {
        var files = new[] { "/work/notes.log", "/logs/router1.txt" };
        Assert.Equal("/logs/router1.txt", TeraTermLogPick.Choose(files, "/logs/", Time));
    }

    [Fact]
    public void FallsBackToLogExtensions()
    {
        var files = new[] { "/a/TERATERM.INI", "/a/session.log", "/a/cache.bin" };
        Assert.Equal("/a/session.log", TeraTermLogPick.Choose(files, "/logs", Time));
    }

    [Fact]
    public void NewestWins()
    {
        var files = new[] { "/logs/old.log", "/logs/new.log" };
        Assert.Equal("/logs/new.log", TeraTermLogPick.Choose(files, null, Time));
    }

    [Fact]
    public void NothingLikeALog()
    {
        Assert.Null(TeraTermLogPick.Choose(new[] { "/a/TERATERM.INI", "/a/x.bin" }, null, Time));
        Assert.Null(TeraTermLogPick.Choose(Array.Empty<string>(), "/logs", Time));
    }

    [Fact]
    public void UnreadableTimesDoNotThrow()
    {
        var files = new[] { "/logs/a.log", "/logs/b.log" };
        Assert.NotNull(TeraTermLogPick.Choose(files, null, _ => throw new IOException()));
    }
}
