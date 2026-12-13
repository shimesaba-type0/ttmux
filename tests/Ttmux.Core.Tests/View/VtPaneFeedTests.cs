using System.Text;
using Ttmux.Core.Terminal;
using Ttmux.Core.View;
using Xunit;

namespace Ttmux.Core.Tests.View;

public sealed class VtPaneFeedTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"ttmux-vt-{Guid.NewGuid():N}.log");

    public void Dispose() => File.Delete(_path);

    private void Append(string text) => File.AppendAllText(_path, text, new UTF8Encoding(false));

    [Fact]
    public void ReadsExistingTailIntoScreenWithoutOutput()
    {
        Append("old\r\n$ ");
        var feed = new VtPaneFeed(_path, 20, 4);
        Assert.Equal("old", feed.Screen.RowText(0));
        Assert.Equal(0, feed.Seq);
        Assert.Equal("", feed.Pump());
    }

    [Fact]
    public void OnlyLastPartIsReadAtStart()
    {
        Append(new string('x', 1000) + "\r\nend");
        var feed = new VtPaneFeed(_path, 20, 4, tailBytes: 10);
        Assert.Contains("end", feed.Screen.Text());
    }

    [Fact]
    public void PumpReturnsNewTextAndAppliesIt()
    {
        Append("$ ");
        var feed = new VtPaneFeed(_path, 20, 4);
        Append("ls\r\nfile1\r\n");
        var text = feed.Pump();
        Assert.Equal("ls\r\nfile1\r\n", text);
        Assert.Equal("$ ls", feed.Screen.RowText(0));
        Assert.Equal("file1", feed.Screen.RowText(1));
    }

    [Fact]
    public void TimestampsAreRemoved()
    {
        Append("");
        var feed = new VtPaneFeed(_path, 40, 4);
        Append("[Sun Dec 13 10:18:55.123 2026] show clock\r\n[Sun Dec 13 10:18:55.200 2026] 10:18\r\n");
        Assert.Equal("show clock\r\n10:18\r\n", feed.Pump());
    }

    [Fact]
    public void OutputsCountUpAndSnapshotKeepsLastSeq()
    {
        Append("");
        var feed = new VtPaneFeed(_path, 20, 4);
        var a = feed.Outputs("p1", "abc");
        var b = feed.Outputs("p1", "def");
        Assert.Equal(1, a.Single().Header.Seq);
        Assert.Equal(2, b.Single().Header.Seq);
        Assert.Equal("abc", Encoding.UTF8.GetString(a[0].Payload));
        var (h, _) = feed.Snapshot("p1");
        Assert.Equal(2, h.Seq);
        Assert.Equal(ViewMessageTypes.PaneSnapshot, h.Type);
        Assert.Equal((20, 4), (h.Width, h.Height));
        Assert.Equal(3, feed.Outputs("p1", "g").Single().Header.Seq);
    }

    [Fact]
    public void LongOutputIsSplitWithoutBreakingSurrogates()
    {
        Append("");
        var feed = new VtPaneFeed(_path, 20, 4);
        var text = new string('a', VtPaneFeed.MaxOutputChars - 1) + "😀" + "b";
        var parts = feed.Outputs("p1", text);
        Assert.Equal(2, parts.Count);
        var joined = string.Concat(parts.Select(p => Encoding.UTF8.GetString(p.Payload)));
        Assert.Equal(text, joined);
    }

    [Fact]
    public void SnapshotRebuildsSameScreen()
    {
        Append("\x1b[1;32mgreen\x1b[0m\r\nあい\r\n$ ");
        var feed = new VtPaneFeed(_path, 20, 4);
        var (h, payload) = feed.Snapshot("p1");
        var copy = new VtScreen(h.Width!.Value, h.Height!.Value);
        new VtParser(copy).Feed(Encoding.UTF8.GetString(payload));
        Assert.Equal(feed.Screen.Text(), copy.Text());
        Assert.Equal(feed.Screen[0, 0].Attr, copy[0, 0].Attr);
        Assert.Equal((feed.Screen.CursorX, feed.Screen.CursorY), (copy.CursorX, copy.CursorY));
    }

    [Fact]
    public void ResizeReportsChange()
    {
        Append("");
        var feed = new VtPaneFeed(_path, 20, 4);
        Assert.False(feed.Resize(20, 4));
        Assert.True(feed.Resize(30, 5));
        Assert.Equal((30, 5), (feed.Screen.Cols, feed.Screen.Rows));
    }

    [Fact]
    public void ViewRebuildsSameScreenFromSnapshotAndOutputs()
    {
        Append("\u001b[1;32mgreen\u001b[0m ○※\r\n");
        var feed = new VtPaneFeed(_path, 20, 4, ambiguousWide: true);
        var view = new ViewState();
        view.Apply(new ViewMessage { Type = ViewMessageTypes.PaneAdded, Pane = "p1", Format = ViewFormats.Vt1 });
        var (h, payload) = feed.Snapshot("p1");
        Assert.True(h.AmbiguousWide);
        view.Apply(h, payload);
        Append("\u001b[7mrev\u001b[0m ○x");
        foreach (var (oh, op) in feed.Outputs("p1", feed.Pump()))
            Assert.Equal(ViewChange.Output, view.Apply(oh, op).Change);
        var screen = view.Find("p1")!.Terminal!.Screen;
        Assert.Equal(feed.Screen.Text(), screen.Text());
        Assert.Equal((feed.Screen.CursorX, feed.Screen.CursorY), (screen.CursorX, screen.CursorY));
        Assert.Equal(feed.Screen[0, 1].Attr, screen[0, 1].Attr);
    }
}
