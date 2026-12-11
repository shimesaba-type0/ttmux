using Ttmux.Core.Layout;
using Ttmux.Core.Workspace;
using Xunit;

namespace Ttmux.Core.Tests.Workspace;

public class WorkspaceScriptTests
{
    [Fact]
    public void 見本を読める()
    {
        var s = WorkspaceScript.Parse(WorkspaceScript.Sample, "朝");
        Assert.Empty(s.Errors);
        var t = Assert.Single(s.Tabs);
        Assert.Equal("本番監視(朝)", t.Title);
        Assert.Equal(OpenMode.Sequential, t.Mode);
        Assert.Equal(LayoutKind.MainSub, t.Layout);
        Assert.Equal(new[] { 65.0, 35.0 }, t.Sizes);
        Assert.Equal(new[] { new ScriptItem(ScriptItemKind.Open, "web01-prod", 8), new ScriptItem(ScriptItemKind.Macro, "show-run-all.ttl", 9) }, t.Items);
    }

    [Fact]
    public void tabが無ければファイル名のタブ_modeは後のタブの既定()
    {
        var s = WorkspaceScript.Parse("mode 一度に\nopen a\ntab 二つ目\nopen b\nmode 順番\n", "ファイル名");
        Assert.Equal(2, s.Tabs.Count);
        Assert.Equal("ファイル名", s.Tabs[0].Title);
        Assert.Equal(OpenMode.Parallel, s.Tabs[0].Mode);
        Assert.Equal(OpenMode.Sequential, s.Tabs[1].Mode);
        Assert.Equal("b", s.Tabs[1].Items[0].Value);
    }

    [Fact]
    public void 名前の中のシャープは残す_引用符は外す()
    {
        var s = WorkspaceScript.Parse("open sw#1  # コメント\nmacro \"C:\\my macros\\a.ttl\"", "x");
        Assert.Equal("sw#1", s.Tabs[0].Items[0].Value);
        Assert.Equal("C:\\my macros\\a.ttl", s.Tabs[0].Items[1].Value);
    }

    [Fact]
    public void sizeはカンマやパーセントでもよい()
    {
        var s = WorkspaceScript.Parse("size 50%, 30%, 20%", "x");
        Assert.Equal(new[] { 50.0, 30.0, 20.0 }, s.Tabs[0].Sizes);
    }

    [Fact]
    public void 間違いは行番号つきで返す()
    {
        var s = WorkspaceScript.Parse("mode たまに\nlayout 斜め\nsize 0 10\nopen\nfoo bar", "x");
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, s.Errors.Select(e => e.Line));
    }
}
