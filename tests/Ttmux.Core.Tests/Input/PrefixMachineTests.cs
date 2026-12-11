using Ttmux.Core.Input;

namespace Ttmux.Core.Tests.Input;

public class PrefixMachineTests
{
    private static PrefixMachine New(string key = "G", int interval = 500) => new(key, interval, new KeyMap());

    private static KeyResult Press(PrefixMachine m, string key, long t, bool ctrl = false, bool shift = false)
    {
        var r = m.KeyDown(key, ctrl, shift, false, t);
        m.KeyUp(key);
        return r;
    }

    [Fact]
    public void 一回だけなら端末へ届く()
    {
        var m = New();
        var r = Press(m, "G", 0, ctrl: true);
        Assert.Equal(KeyDecision.PassThrough, r.Decision);
        Assert.False(m.IsActive);
    }

    [Fact]
    public void 間隔以内に二回でトリガー待ち()
    {
        var m = New();
        Press(m, "G", 0, ctrl: true);
        var r = m.KeyDown("G", true, false, false, 400);
        Assert.Equal(KeyDecision.Swallow, r.Decision);
        Assert.True(m.IsActive);
        Assert.Equal(KeyDecision.Swallow, m.KeyUp("G"));
    }

    [Fact]
    public void 間隔を過ぎたら二回目も端末へ届く()
    {
        var m = New();
        Press(m, "G", 0, ctrl: true);
        var r = Press(m, "G", 501, ctrl: true);
        Assert.Equal(KeyDecision.PassThrough, r.Decision);
        Assert.False(m.IsActive);
        // その次の 1 回とは組になる
        Assert.Equal(KeyDecision.Swallow, Press(m, "G", 800, ctrl: true).Decision);
    }

    [Fact]
    public void 押しっぱなしはトリガーにならない()
    {
        var m = New();
        m.KeyDown("G", true, false, false, 0);
        var r = m.KeyDown("G", true, false, false, 30);
        Assert.Equal(KeyDecision.PassThrough, r.Decision);
        Assert.False(m.IsActive);
    }

    [Fact]
    public void Ctrlなしや別のキーを挟むとトリガーにならない()
    {
        var m = New();
        Press(m, "G", 0, ctrl: true);
        Press(m, "A", 100);
        Assert.Equal(KeyDecision.PassThrough, Press(m, "G", 200, ctrl: true).Decision);
        var m2 = New();
        Press(m2, "G", 0);
        Assert.Equal(KeyDecision.PassThrough, Press(m2, "G", 100).Decision);
    }

    [Fact]
    public void トリガーのあとのキーは操作になり端末へ届かない()
    {
        var m = New();
        Press(m, "G", 0, ctrl: true);
        Press(m, "G", 100, ctrl: true);
        var r = m.KeyDown("Z", false, false, false, 1000);
        Assert.Equal(KeyDecision.Swallow, r.Decision);
        Assert.Equal(PrefixAction.Zoom, r.Action);
        Assert.False(m.IsActive);
        Assert.Equal(KeyDecision.Swallow, m.KeyUp("Z"));
    }

    [Fact]
    public void Shiftは押したままでも数えずに次のキーを待つ()
    {
        var m = New();
        Press(m, "G", 0, ctrl: true);
        Press(m, "G", 100, ctrl: true);
        Assert.Equal(KeyDecision.PassThrough, m.KeyDown("LShiftKey", false, true, false, 200).Decision);
        Assert.True(m.IsActive);
        var r = m.KeyDown("Left", false, true, false, 300);
        Assert.Equal(PrefixAction.SwapLeft, r.Action);
    }

    [Fact]
    public void 知らないキーやEscやトリガーは取り消し()
    {
        foreach (var (key, ctrl) in new[] { ("J", false), ("Escape", false), ("G", true) })
        {
            var m = New();
            Press(m, "G", 0, ctrl: true);
            Press(m, "G", 100, ctrl: true);
            var r = m.KeyDown(key, ctrl, false, false, 200);
            Assert.Equal(KeyDecision.Swallow, r.Decision);
            Assert.Equal(PrefixAction.Cancel, r.Action);
            Assert.False(m.IsActive);
        }
    }

    [Fact]
    public void トリガーキーと間隔を変えられる()
    {
        var m = New("Q", 300);
        Press(m, "Q", 0, ctrl: true);
        Assert.Equal(KeyDecision.PassThrough, Press(m, "Q", 301, ctrl: true).Decision);
        Assert.Equal(KeyDecision.Swallow, Press(m, "Q", 500, ctrl: true).Decision);
    }
}

public class KeyMapTests
{
    [Fact]
    public void 既定の対応()
    {
        var k = new KeyMap();
        Assert.Equal(PrefixAction.FocusLeft, k.Resolve("Left", false));
        Assert.Equal(PrefixAction.SwapLeft, k.Resolve("Left", true));
        Assert.Equal(PrefixAction.Tab3, k.Resolve("D3", false));
        Assert.Equal(PrefixAction.Tab3, k.Resolve("NumPad3", false));
        Assert.Equal(PrefixAction.TabMoveLeft, k.Resolve("Oemcomma", true));
        Assert.Equal(PrefixAction.Colors, k.Resolve("K", false));
        Assert.Equal(PrefixAction.None, k.Resolve("J", false));
    }

    [Fact]
    public void 上書きできて元のキーは外れる()
    {
        var k = new KeyMap(new Dictionary<string, string> { ["Zoom"] = "M", ["Launcher"] = "Space|f" });
        Assert.Equal(PrefixAction.Zoom, k.Resolve("M", false));
        Assert.Equal(PrefixAction.None, k.Resolve("Z", false));
        Assert.Equal(PrefixAction.Launcher, k.Resolve("Space", false));
        Assert.Empty(k.ChordsOf(PrefixAction.Memo));
        Assert.Empty(k.ChordsOf(PrefixAction.NextLayout));
    }

    [Theory]
    [InlineData(PrefixAction.SwapLeft, "Shift+←")]
    [InlineData(PrefixAction.TabMoveLeft, "<")]
    [InlineData(PrefixAction.Zoom, "z")]
    [InlineData(PrefixAction.Tab1, "1")]
    [InlineData(PrefixAction.Cancel, "Esc")]
    public void 表示用の表記(PrefixAction a, string expected)
    {
        Assert.Equal(expected, new KeyMap().DisplayOf(a));
    }
}
