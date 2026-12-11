using Ttmux.Core.Memo;
using Xunit;

namespace Ttmux.Core.Tests.Memo;

public class MemoFilterTests
{
    private static readonly string[] Log =
    {
        "Gi0/1 up   10.0.0.1  admin",
        "Gi0/2 ERROR 10.0.0.2 guest",
        "Gi0/3 error 10.0.0.3 admin",
        "Gi0/4 down  10.0.0.4 admin",
    };

    private static FilterStage S(string text, bool exclude = false, bool regex = false, bool cs = false) =>
        new() { Text = text, Exclude = exclude, Regex = regex, CaseSensitive = cs };

    [Fact]
    public void 段はANDでつながる()
    {
        var r = MemoFilter.Run(Log, new[] { S("error"), S("admin") });
        Assert.Equal(new[] { false, false, true, false }, r.Lines.Select(l => l.PassedAll));
        Assert.Equal(new[] { 0, 1, 2, 0 }, r.Lines.Select(l => l.Passed));
        Assert.Equal(1, r.PassedCount);
    }

    [Fact]
    public void 既定では大文字小文字を区別しない_区別もできる()
    {
        Assert.Equal(2, MemoFilter.Run(Log, new[] { S("error") }).PassedCount);
        Assert.Equal(1, MemoFilter.Run(Log, new[] { S("ERROR", cs: true) }).PassedCount);
    }

    [Fact]
    public void 除外()
    {
        var r = MemoFilter.Run(Log, new[] { S("admin"), S("down", exclude: true) });
        Assert.Equal(new[] { true, false, true, false }, r.Lines.Select(l => l.PassedAll));
        Assert.DoesNotContain(r.Lines[3].Hits, h => h.Stage == 1);
    }

    [Fact]
    public void 正規表現と_ふつうの語では記号をそのまま探す()
    {
        Assert.Equal(4, MemoFilter.Run(Log, new[] { S(@"10\.0\.0\.\d", regex: true) }).PassedCount);
        Assert.Equal(0, MemoFilter.Run(Log, new[] { S(@"10\.0") }).PassedCount);
        Assert.Equal(2, MemoFilter.Run(Log, new[] { S("Gi0/[12]", regex: true) }).PassedCount);
    }

    [Fact]
    public void 一致した場所を段ごとに返す()
    {
        var r = MemoFilter.Run(Log, new[] { S("admin"), S("0.0.3") });
        var hits = r.Lines[2].Hits;
        Assert.Contains(new FilterHit(Log[2].IndexOf("admin"), 5, 0), hits);
        Assert.Contains(new FilterHit(Log[2].IndexOf("0.0.3"), 5, 1), hits);
    }

    [Fact]
    public void 書けていない正規表現と空の語は無いものとして扱う()
    {
        var r = MemoFilter.Run(Log, new[] { S("([", regex: true), S(""), S("up") });
        Assert.NotNull(r.Errors[0]);
        Assert.Null(r.Errors[1]);
        Assert.Equal(1, r.ActiveStages);
        Assert.Equal(1, r.PassedCount);
        Assert.Equal(1, r.Lines[0].Passed);
    }

    [Fact]
    public void 段が無ければ全部通る()
    {
        var r = MemoFilter.Run(Log, Array.Empty<FilterStage>());
        Assert.Equal(4, r.PassedCount);
        Assert.Equal(0, r.ActiveStages);
    }
}
