using Ttmux.Core.Layout;
using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class ViewLayoutTests
{
    [Fact]
    public void 一枚なら全体()
    {
        var r = ViewLayout.Compute(ViewLayoutKind.Auto, 1, 1000, 600, 6);
        Assert.Equal(new Box(0, 0, 1000, 600), r[0]);
    }

    [Fact]
    public void 自動は格子_最後の行は残りで分ける()
    {
        var r = ViewLayout.Compute(ViewLayoutKind.Auto, 3, 1000, 600, 0);
        Assert.Equal(3, r.Count);
        Assert.Equal(new Box(0, 0, 500, 300), r[0]);
        Assert.Equal(new Box(500, 0, 500, 300), r[1]);
        Assert.Equal(new Box(0, 300, 1000, 300), r[2]);
    }

    [Fact]
    public void 横並びと縦並び()
    {
        var h = ViewLayout.Compute(ViewLayoutKind.Horizontal, 2, 1000, 600, 10);
        Assert.Equal(new Box(0, 0, 495, 600), h[0]);
        Assert.Equal(new Box(505, 0, 495, 600), h[1]);
        var v = ViewLayout.Compute(ViewLayoutKind.Vertical, 2, 1000, 600, 10);
        Assert.Equal(new Box(0, 0, 1000, 295), v[0]);
        Assert.Equal(new Box(0, 305, 1000, 295), v[1]);
    }

    [Fact]
    public void 大きく表示するペインは左に_7_割()
    {
        var r = ViewLayout.Compute(ViewLayoutKind.Auto, 3, 1000, 600, 0, spotlight: 1);
        Assert.Equal(new Box(0, 0, 700, 600), r[1]);
        Assert.Equal(new Box(700, 0, 300, 300), r[0]);
        Assert.Equal(new Box(700, 300, 300, 300), r[2]);
    }

    [Fact]
    public void 絵は縦横比を保って真ん中に収める()
    {
        Assert.Equal(new Box(0, 50, 400, 200), ViewLayout.Fit(800, 400, new Box(0, 0, 400, 300)));
        Assert.Equal(new Box(50, 0, 300, 300), ViewLayout.Fit(100, 100, new Box(0, 0, 400, 300)));
    }

    [Fact]
    public void 枚数がゼロなら空()
    {
        Assert.Empty(ViewLayout.Compute(ViewLayoutKind.Auto, 0, 1000, 600, 6));
    }
}
