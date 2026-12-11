using Ttmux.Core.Layout;

namespace Ttmux.Core.Tests.Layout;

public class PaneTilerTests
{
    private static readonly Box Area = new(0, 0, 1000, 600);
    private const int Gap = 4;

    private static void AssertNoOverlap(List<Box> boxes)
    {
        for (var i = 0; i < boxes.Count; i++)
        for (var j = i + 1; j < boxes.Count; j++)
        {
            var a = boxes[i];
            var b = boxes[j];
            var overlap = a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;
            Assert.False(overlap, $"{a} と {b} が重なっている");
        }
    }

    private static void AssertInside(List<Box> boxes)
    {
        foreach (var b in boxes)
        {
            Assert.True(b.X >= Gap && b.Y >= Gap && b.Right <= Area.Width - Gap && b.Bottom <= Area.Height - Gap, $"{b} がはみ出している");
            Assert.True(b.Width > 0 && b.Height > 0);
        }
    }

    [Theory]
    [InlineData(LayoutKind.Columns)]
    [InlineData(LayoutKind.Rows)]
    [InlineData(LayoutKind.Grid)]
    [InlineData(LayoutKind.MainSub)]
    public void どの並べ方でも重ならずはみ出さない(LayoutKind kind)
    {
        for (var n = 1; n <= 9; n++)
        {
            var r = PaneTiler.Compute(new LayoutState { Kind = kind }, n, Area, Gap);
            Assert.Equal(n, r.Panes.Count);
            AssertNoOverlap(r.Panes);
            AssertInside(r.Panes);
        }
    }

    [Theory]
    [InlineData(LayoutKind.Columns)]
    [InlineData(LayoutKind.Rows)]
    [InlineData(LayoutKind.Grid)]
    [InlineData(LayoutKind.MainSub)]
    public void 隙間なく埋まる(LayoutKind kind)
    {
        for (var n = 1; n <= 9; n++)
        {
            var r = PaneTiler.Compute(new LayoutState { Kind = kind }, n, Area, Gap);
            long paneArea = r.Panes.Sum(b => (long)b.Width * b.Height);
            long inner = (long)(Area.Width - Gap * 2) * (Area.Height - Gap * 2);
            // ペインと境界線の面積の合計が内側の面積に近い(境界線の分だけ減る)
            Assert.True(paneArea > inner * 0.9, $"{kind} {n} 枚で隙間が大きすぎる");
        }
    }

    [Fact]
    public void 横に並べると幅が等しい()
    {
        var r = PaneTiler.Compute(new LayoutState { Kind = LayoutKind.Columns }, 3, Area, Gap);
        Assert.True(Math.Abs(r.Panes[0].Width - r.Panes[2].Width) <= 1);
        Assert.Equal(2, r.Splitters.Count);
        Assert.All(r.Splitters, s => Assert.Equal(SplitAxis.Vertical, s.Axis));
    }

    [Fact]
    public void 田の字で3枚なら最後が横に広がる()
    {
        var r = PaneTiler.Compute(new LayoutState { Kind = LayoutKind.Grid }, 3, Area, Gap);
        Assert.Equal(r.Panes[0].X, r.Panes[2].X);
        Assert.Equal(r.Panes[1].Right, r.Panes[2].Right);
    }

    [Fact]
    public void メインとサブ()
    {
        var r = PaneTiler.Compute(new LayoutState { Kind = LayoutKind.MainSub }, 4, Area, Gap);
        Assert.Equal(Area.Height - Gap * 2, r.Panes[0].Height);
        Assert.Equal(r.Panes[1].X, r.Panes[3].X);
        Assert.True(r.Panes[1].Y < r.Panes[2].Y && r.Panes[2].Y < r.Panes[3].Y);
    }

    [Fact]
    public void 比率どおりに分ける()
    {
        var s = new LayoutState { Kind = LayoutKind.Columns };
        s.Weights["cols"] = new List<double> { 65, 35 };
        var r = PaneTiler.Compute(s, 2, Area, Gap);
        var total = r.Panes[0].Width + r.Panes[1].Width;
        Assert.InRange(r.Panes[0].Width / (double)total, 0.64, 0.66);
    }

    [Fact]
    public void ドラッグで隣だけが伸び縮みする()
    {
        var w = new List<double> { 1, 1, 1 };
        PaneTiler.ApplyDrag(w, 0, 100, 900, 50);
        Assert.InRange(w[0] / w.Sum() * 900, 399, 401);
        Assert.InRange(w[1] / w.Sum() * 900, 199, 201);
        Assert.InRange(w[2] / w.Sum() * 900, 299, 301);
    }

    [Fact]
    public void ドラッグしても最小幅より小さくならない()
    {
        var w = new List<double> { 1, 1 };
        PaneTiler.ApplyDrag(w, 0, -10000, 1000, 80);
        Assert.InRange(w[0] / w.Sum() * 1000, 79, 81);
    }

    [Fact]
    public void 数が変わったら比率を作り直す()
    {
        var s = new LayoutState();
        s.Weights["cols"] = new List<double> { 3, 1 };
        Assert.Equal(new List<double> { 1, 1, 1 }, s.GetWeights("cols", 3));
    }

    [Fact]
    public void 矢印の方向の隣へ移る()
    {
        var r = PaneTiler.Compute(new LayoutState { Kind = LayoutKind.Grid }, 4, Area, Gap);
        Assert.Equal(1, PaneTiler.Neighbor(r.Panes, 0, 1, 0));
        Assert.Equal(2, PaneTiler.Neighbor(r.Panes, 0, 0, 1));
        Assert.Equal(3, PaneTiler.Neighbor(r.Panes, 2, 1, 0));
        Assert.Equal(1, PaneTiler.Neighbor(r.Panes, 3, 0, -1));
    }

    [Fact]
    public void 端なら前後へ回る()
    {
        var r = PaneTiler.Compute(new LayoutState { Kind = LayoutKind.Columns }, 3, Area, Gap);
        Assert.Equal(0, PaneTiler.Neighbor(r.Panes, 2, 1, 0));
        Assert.Equal(2, PaneTiler.Neighbor(r.Panes, 0, -1, 0));
    }

    [Fact]
    public void 並べ方の名前()
    {
        Assert.True(LayoutState.TryParse("メイン+サブ", out var k));
        Assert.Equal(LayoutKind.MainSub, k);
        Assert.Equal(LayoutKind.Rows, LayoutState.Next(LayoutKind.Columns));
        Assert.Equal(LayoutKind.Columns, LayoutState.Next(LayoutKind.MainSub));
    }
}
