using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class ViewShareTests
{
    private sealed class Pane { }

    private static ViewPaneLook Look(string name = "web01", string tab = "作業", int w = 800) => new(name, tab, "#2f6fb8", w, 480);

    [Fact]
    public void 送ると番号が付き_二度目は何もしない()
    {
        var s = new ViewShare<Pane>();
        var a = new Pane();
        var m = s.Add(a, Look());
        Assert.Equal(ViewMessageTypes.PaneAdded, m!.Type);
        Assert.Equal("p1", m.Pane);
        Assert.Equal("web01", m.Name);
        Assert.Null(s.Add(a, Look()));
        Assert.Equal("p2", s.Add(new Pane(), Look("db01"))!.Pane);
        Assert.Equal(2, s.Count);
    }

    [Fact]
    public void 外すと_pane_removed_大きく表示していたら戻す()
    {
        var s = new ViewShare<Pane>();
        var a = new Pane();
        s.Add(a, Look());
        s.ToggleSpotlight(a);
        var msgs = s.Remove(a);
        Assert.Equal(new[] { ViewMessageTypes.Spotlight, ViewMessageTypes.PaneRemoved }, msgs.Select(m => m.Type));
        Assert.Null(msgs[0].Pane);
        Assert.False(s.Contains(a));
        Assert.Empty(s.Remove(a));
    }

    [Fact]
    public void 外したあと送り直すと新しい番号()
    {
        var s = new ViewShare<Pane>();
        var a = new Pane();
        s.Add(a, Look());
        s.Remove(a);
        Assert.Equal("p2", s.Add(a, Look())!.Pane);
    }

    [Fact]
    public void 変わったところだけ送る()
    {
        var s = new ViewShare<Pane>();
        var a = new Pane();
        s.Add(a, Look());
        Assert.Empty(s.Update(a, Look()));
        var styled = s.Update(a, Look(tab: "監視"));
        Assert.Single(styled);
        Assert.Equal(ViewMessageTypes.PaneStyle, styled[0].Type);
        Assert.Equal("監視", styled[0].Tab);
        Assert.Null(styled[0].Name);
        var resized = s.Update(a, Look(tab: "監視", w: 1024));
        Assert.Equal(ViewMessageTypes.PaneResize, Assert.Single(resized).Type);
        Assert.Equal(1024, resized[0].Width);
        Assert.Empty(s.Update(new Pane(), Look()));
    }

    [Fact]
    public void 大きく表示は同じペインでもう一度押すと戻る()
    {
        var s = new ViewShare<Pane>();
        var a = new Pane();
        Assert.Null(s.ToggleSpotlight(a));
        s.Add(a, Look());
        Assert.Equal("p1", s.ToggleSpotlight(a)!.Pane);
        Assert.Same(a, s.Spotlight);
        Assert.Null(s.ToggleSpotlight(a)!.Pane);
        Assert.Null(s.Spotlight);
    }

    [Fact]
    public void つながった_view_にはいまの様子を伝える()
    {
        var s = new ViewShare<Pane>();
        var a = new Pane();
        var b = new Pane();
        s.Add(a, Look());
        s.Add(b, Look("db01"));
        s.ToggleSpotlight(b);
        s.SetPaused(true);
        var g = s.Greeting();
        Assert.Equal(new[] { "pane.added", "pane.added", "view.spotlight", "view.paused" }, g.Select(m => m.Type));
        Assert.Equal("p2", g[2].Pane);
        Assert.Equal("db01", g[1].Name);
    }

    [Fact]
    public void 一時停止と再開()
    {
        var s = new ViewShare<Pane>();
        Assert.Equal(ViewMessageTypes.Paused, s.SetPaused(true).Type);
        Assert.True(s.Paused);
        Assert.Equal(ViewMessageTypes.Resumed, s.SetPaused(false).Type);
    }
}
