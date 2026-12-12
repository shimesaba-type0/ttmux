using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class SeqTrackerTests
{
    [Fact]
    public void 本体はペインごとに_1_から数える()
    {
        var c = new SeqCounter();
        Assert.Equal(1, c.Next("p1"));
        Assert.Equal(2, c.Next("p1"));
        Assert.Equal(1, c.Next("p2"));
        c.Forget("p1");
        Assert.Equal(1, c.Next("p1"));
    }

    [Fact]
    public void 番号が飛んだら_Gap_古い番号は_Stale()
    {
        var t = new SeqTracker();
        Assert.Equal(SeqResult.InOrder, t.Accept("p1", 1));
        Assert.Equal(SeqResult.InOrder, t.Accept("p1", 2));
        Assert.Equal(SeqResult.Gap, t.Accept("p1", 5));
        Assert.Equal(SeqResult.Stale, t.Accept("p1", 4));
        Assert.Equal(SeqResult.InOrder, t.Accept("p1", 6));
        Assert.Equal(SeqResult.InOrder, t.Accept("p2", 10));
    }

    [Fact]
    public void 画面全体を受け取ったら数え直す()
    {
        var t = new SeqTracker();
        t.Accept("p1", 1);
        t.Reset("p1", 20);
        Assert.Equal(SeqResult.InOrder, t.Accept("p1", 21));
    }
}
