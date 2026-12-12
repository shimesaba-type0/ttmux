using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class ViewStateTests
{
    private static ViewMessage Added(string pane, string name = "web01") =>
        new() { Type = ViewMessageTypes.PaneAdded, Pane = pane, Name = name, Tab = "作業", Color = "#2f6fb8", Width = 800, Height = 480 };

    private static ViewMessage Frame(string pane, long seq) =>
        new() { Type = ViewMessageTypes.PaneFrame, Pane = pane, Seq = seq, Format = ViewFormats.Capture1, Width = 800, Height = 480 };

    [Fact]
    public void 届いた順にペインが並ぶ()
    {
        var s = new ViewState();
        Assert.Equal(ViewChange.PaneAdded, s.Apply(Added("p1")).Change);
        Assert.Equal(ViewChange.PaneAdded, s.Apply(Added("p2", "db01")).Change);
        Assert.Equal(new[] { "p1", "p2" }, s.Panes.Select(p => p.Id));
        Assert.Equal("作業", s.Panes[0].Tab);
    }

    [Fact]
    public void 外されたペインは消え_大きく表示も戻る()
    {
        var s = new ViewState();
        s.Apply(Added("p1"));
        s.Apply(Added("p2"));
        s.Apply(new ViewMessage { Type = ViewMessageTypes.Spotlight, Pane = "p1" });
        Assert.Equal("p1", s.Spotlight);
        Assert.Equal(ViewChange.PaneRemoved, s.Apply(new ViewMessage { Type = ViewMessageTypes.PaneRemoved, Pane = "p1" }).Change);
        Assert.Single(s.Panes);
        Assert.Null(s.Spotlight);
    }

    [Fact]
    public void 画面は番号が飛んでもそのまま描き_古いものは捨てる()
    {
        var s = new ViewState();
        s.Apply(Added("p1"));
        Assert.Equal(ViewChange.Frame, s.Apply(Frame("p1", 1)).Change);
        var jump = s.Apply(Frame("p1", 5));
        Assert.Equal(ViewChange.Frame, jump.Change);
        Assert.False(jump.SendResync);
        Assert.Equal(ViewChange.Ignored, s.Apply(Frame("p1", 4)).Change);
        Assert.Equal(ViewChange.Frame, s.Apply(Frame("p1", 6)).Change);
    }

    [Fact]
    public void 端末の出力は番号が飛んだら送り直してもらう()
    {
        var s = new ViewState();
        s.Apply(Added("p1"));
        s.Apply(new ViewMessage { Type = ViewMessageTypes.PaneSnapshot, Pane = "p1", Seq = 10 });
        Assert.Equal(ViewChange.Output, s.Apply(new ViewMessage { Type = ViewMessageTypes.PaneOutput, Pane = "p1", Seq = 11 }).Change);
        var gap = s.Apply(new ViewMessage { Type = ViewMessageTypes.PaneOutput, Pane = "p1", Seq = 13 });
        Assert.True(gap.SendResync);
        Assert.Equal("p1", gap.Pane);
    }

    [Fact]
    public void 知らないペイン宛てや知らない種類は無視する()
    {
        var s = new ViewState();
        Assert.Equal(ViewChange.Ignored, s.Apply(Frame("zz", 1)).Change);
        Assert.Equal(ViewChange.Ignored, s.Apply(new ViewMessage { Type = "future.thing" }).Change);
    }

    [Fact]
    public void 一時停止と再開()
    {
        var s = new ViewState();
        s.Apply(new ViewMessage { Type = ViewMessageTypes.Paused });
        Assert.True(s.Paused);
        s.Apply(new ViewMessage { Type = ViewMessageTypes.Resumed });
        Assert.False(s.Paused);
    }

    [Fact]
    public void 見出しと大きさが変わる()
    {
        var s = new ViewState();
        s.Apply(Added("p1"));
        s.Apply(new ViewMessage { Type = ViewMessageTypes.PaneStyle, Pane = "p1", Name = "web02" });
        s.Apply(new ViewMessage { Type = ViewMessageTypes.PaneResize, Pane = "p1", Width = 1024, Height = 600 });
        var p = s.Panes[0];
        Assert.Equal("web02", p.Name);
        Assert.Equal("作業", p.Tab);
        Assert.Equal(1024, p.Width);
    }

    [Fact]
    public void 入力の許可はペインごと()
    {
        var s = new ViewState();
        s.Apply(Added("p1"));
        s.Apply(Added("p2"));
        s.Apply(new ViewMessage { Type = ViewMessageTypes.InputAllowed, Pane = "p2", Allowed = true });
        Assert.False(s.Panes[0].InputAllowed);
        Assert.True(s.Panes[1].InputAllowed);
    }

    [Fact]
    public void bye_の理由を覚える()
    {
        var s = new ViewState();
        Assert.Equal(ViewChange.Bye, s.Apply(new ViewMessage { Type = ViewMessageTypes.Bye, Reason = "closing" }).Change);
        Assert.Equal("closing", s.ByeReason);
    }
}
