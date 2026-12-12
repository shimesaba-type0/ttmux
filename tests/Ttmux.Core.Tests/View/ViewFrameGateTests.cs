using Ttmux.Core.View;
using Xunit;

namespace Ttmux.Core.Tests.View;

public class ViewFrameGateTests
{
    [Fact]
    public void SendsFirstFrameAndSkipsSameContent()
    {
        var gate = new ViewFrameGate();
        Assert.True(gate.ShouldSend("p1", 10, 20, "a"));
        Assert.False(gate.ShouldSend("p1", 10, 20, "a"));
        Assert.True(gate.ShouldSend("p1", 10, 20, "b"));
    }

    [Fact]
    public void SizeChangeCountsAsChange()
    {
        var gate = new ViewFrameGate();
        gate.ShouldSend("p1", 10, 20, "a");
        Assert.True(gate.ShouldSend("p1", 11, 20, "a"));
    }

    [Fact]
    public void PanesAreIndependent()
    {
        var gate = new ViewFrameGate();
        gate.ShouldSend("p1", 10, 20, "a");
        Assert.True(gate.ShouldSend("p2", 10, 20, "a"));
    }

    [Fact]
    public void ForceSendsNextFrameOnce()
    {
        var gate = new ViewFrameGate();
        gate.ShouldSend("p1", 10, 20, "a");
        gate.Force("p1");
        Assert.True(gate.ShouldSend("p1", 10, 20, "a"));
        Assert.False(gate.ShouldSend("p1", 10, 20, "a"));
    }

    [Fact]
    public void ForceManyMarksEachPane()
    {
        var gate = new ViewFrameGate();
        gate.ShouldSend("p1", 1, 1, "a");
        gate.ShouldSend("p2", 1, 1, "a");
        gate.Force(new[] { "p1", "p2" });
        Assert.True(gate.ShouldSend("p1", 1, 1, "a"));
        Assert.True(gate.ShouldSend("p2", 1, 1, "a"));
        Assert.False(gate.ShouldSend("p2", 1, 1, "a"));
    }

    [Fact]
    public void HeaderCountsSeqPerPaneAndRestartsAfterForget()
    {
        var gate = new ViewFrameGate();
        var h = gate.Header("p1", 640, 480);
        Assert.Equal(ViewMessageTypes.PaneFrame, h.Type);
        Assert.Equal(ViewFormats.Capture1, h.Format);
        Assert.Equal("png", h.Codec);
        Assert.Equal(1, h.Seq);
        Assert.Equal(640, h.Width);
        Assert.Equal(480, h.Height);
        Assert.Equal(2, gate.Header("p1", 1, 1).Seq);
        Assert.Equal(1, gate.Header("p2", 1, 1).Seq);
        gate.Forget("p1");
        Assert.Equal(1, gate.Header("p1", 1, 1).Seq);
    }

    [Fact]
    public void ForgetDropsLastContent()
    {
        var gate = new ViewFrameGate();
        gate.ShouldSend("p1", 1, 1, "a");
        gate.Forget("p1");
        Assert.True(gate.ShouldSend("p1", 1, 1, "a"));
    }
}
