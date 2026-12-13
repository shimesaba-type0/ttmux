using Ttmux.Core.View;
using Ttmux.Core.Terminal;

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

    private static ViewMessage AddedVt(string pane) =>
        new() { Type = ViewMessageTypes.PaneAdded, Pane = pane, Name = "web01", Width = 800, Height = 480, Format = ViewFormats.Vt1 };

    private static ViewMessage Snapshot(string pane, long seq, int cols = 20, int rows = 3) =>
        new() { Type = ViewMessageTypes.PaneSnapshot, Pane = pane, Seq = seq, Format = ViewFormats.Vt1, Width = cols, Height = rows };

    private static ViewMessage Output(string pane, long seq) =>
        new() { Type = ViewMessageTypes.PaneOutput, Pane = pane, Seq = seq, Format = ViewFormats.Vt1 };

    private static ReadOnlyMemory<byte> Utf8(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    [Fact]
    public void 端末の出力は番号が飛んだら送り直してもらう()
    {
        var s = new ViewState();
        s.Apply(AddedVt("p1"));
        s.Apply(Snapshot("p1", 10));
        Assert.Equal(ViewChange.Output, s.Apply(Output("p1", 11)).Change);
        var gap = s.Apply(Output("p1", 13));
        Assert.True(gap.SendResync);
        Assert.Equal("p1", gap.Pane);
    }

    [Fact]
    public void 取りこぼしたあとは画面全体が届くまで出力を捨て_送り直しは1回だけ頼む()
    {
        var s = new ViewState();
        s.Apply(AddedVt("p1"));
        s.Apply(Snapshot("p1", 0), Utf8("abc"));
        Assert.True(s.Apply(Output("p1", 2), Utf8("X")).SendResync);
        var next = s.Apply(Output("p1", 3), Utf8("Y"));
        Assert.Equal(ViewChange.Ignored, next.Change);
        Assert.False(next.SendResync);
        Assert.Equal("abc", s.Find("p1")!.Terminal!.Screen.RowText(0).TrimEnd());

        Assert.Equal(ViewChange.Frame, s.Apply(Snapshot("p1", 3), Utf8("abcXY")).Change);
        Assert.Equal(ViewChange.Output, s.Apply(Output("p1", 4), Utf8("Z")).Change);
        Assert.Equal("abcXYZ", s.Find("p1")!.Terminal!.Screen.RowText(0).TrimEnd());
    }

    [Fact]
    public void 画面全体はもう見た番号でも受け取って作り直す()
    {
        var s = new ViewState();
        s.Apply(AddedVt("p1"));
        s.Apply(Snapshot("p1", 5), Utf8("old"));
        s.Apply(Output("p1", 6), Utf8("!"));
        Assert.Equal(ViewChange.Frame, s.Apply(Snapshot("p1", 6, 30, 4), Utf8("new")).Change);
        var t = s.Find("p1")!.Terminal!;
        Assert.Equal("new", t.Screen.RowText(0).TrimEnd());
        Assert.Equal((30, 4), (t.Screen.Cols, t.Screen.Rows));
        Assert.Equal(ViewChange.Output, s.Apply(Output("p1", 7), Utf8("?")).Change);
    }

    [Fact]
    public void 端末の出力を画面に流し込む_文字の途中で切れてもつなげる()
    {
        var s = new ViewState();
        s.Apply(AddedVt("p1"));
        s.Apply(Snapshot("p1", 0));
        var bytes = System.Text.Encoding.UTF8.GetBytes("\u001b[31mあい");
        s.Apply(Output("p1", 1), bytes.AsMemory(0, 7));
        s.Apply(Output("p1", 2), bytes.AsMemory(7));
        var screen = s.Find("p1")!.Terminal!.Screen;
        Assert.Equal("あい", screen.RowText(0).TrimEnd());
        Assert.Equal(VtColor.Indexed(1), screen[0, 0].Attr.Fg);
    }

    [Fact]
    public void 幅があいまいな文字の数え方は画面全体の知らせに従う()
    {
        var s = new ViewState();
        s.Apply(AddedVt("p1"));
        var m = Snapshot("p1", 0);
        m.AmbiguousWide = true;
        s.Apply(m, Utf8("○x"));
        var screen = s.Find("p1")!.Terminal!.Screen;
        Assert.True(screen.AmbiguousWide);
        Assert.Equal(3, screen.CursorX);
    }

    [Fact]
    public void ペインの形式は増えたときの知らせと切り替えの知らせに従う()
    {
        var s = new ViewState();
        s.Apply(Added("p1"));
        s.Apply(AddedVt("p2"));
        Assert.False(s.Find("p1")!.IsVt);
        Assert.True(s.Find("p2")!.IsVt);

        // 絵のペインに文字の流れは来ない
        Assert.Equal(ViewChange.Ignored, s.Apply(Snapshot("p1", 0)).Change);
        Assert.Equal(ViewChange.Ignored, s.Apply(Frame("p2", 1)).Change);

        Assert.Equal(ViewChange.Frame, s.Apply(Frame("p1", 9)).Change);
        var to = new ViewMessage { Type = ViewMessageTypes.PaneFormat, Pane = "p1", Format = ViewFormats.Vt1 };
        Assert.Equal(ViewChange.FormatChanged, s.Apply(to).Change);
        Assert.True(s.Find("p1")!.IsVt);
        Assert.Null(s.Find("p1")!.Terminal);
        Assert.Equal(ViewChange.Ignored, s.Apply(Output("p1", 1)).Change);
        Assert.Equal(ViewChange.Frame, s.Apply(Snapshot("p1", 0)).Change);

        var back = new ViewMessage { Type = ViewMessageTypes.PaneFormat, Pane = "p1", Format = ViewFormats.Capture1 };
        Assert.Equal(ViewChange.FormatChanged, s.Apply(back).Change);
        Assert.Null(s.Find("p1")!.Terminal);
        // 絵に戻ったら、番号は数え直す(前の絵より小さい番号でも描く)
        Assert.Equal(ViewChange.Frame, s.Apply(Frame("p1", 2)).Change);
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
