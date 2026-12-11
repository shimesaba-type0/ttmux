using Ttmux.Core.Layout;

namespace Ttmux.Core.Tests.Layout;

public class FloatGeometryTests
{
    private static readonly Box Area = new(0, 0, 1000, 600);

    [Fact]
    public void 浮かせた直後はエリアの6割までに縮めて中ほどに置く()
    {
        var b = FloatGeometry.Initial(Area, Area, 24, 200, 120);
        Assert.Equal(600, b.Width);
        Assert.Equal(360, b.Height);
        Assert.Equal(200, b.X);
        Assert.Equal(120, b.Y);
    }

    [Fact]
    public void 小さいペインは大きさを保ったまま少しずらす()
    {
        var b = FloatGeometry.Initial(new Box(500, 300, 300, 200), Area, 24, 200, 120);
        Assert.Equal(new Box(524, 324, 300, 200), b);
    }

    [Fact]
    public void はみ出した分は押し戻す()
    {
        Assert.Equal(new Box(700, 400, 300, 200), FloatGeometry.Clamp(new Box(900, 550, 300, 200), Area, 100, 80));
        Assert.Equal(new Box(0, 0, 1000, 600), FloatGeometry.Clamp(new Box(-50, -10, 2000, 900), Area, 100, 80));
    }

    [Theory]
    [InlineData(2, 50, FloatGrip.Left)]
    [InlineData(297, 50, FloatGrip.Right)]
    [InlineData(150, 197, FloatGrip.Bottom)]
    [InlineData(2, 2, FloatGrip.Left | FloatGrip.Top)]
    [InlineData(297, 197, FloatGrip.Right | FloatGrip.Bottom)]
    [InlineData(150, 10, FloatGrip.Move)]
    [InlineData(150, 100, FloatGrip.None)]
    public void つかんだ場所を判定する(int x, int y, FloatGrip expected)
    {
        Assert.Equal(expected, FloatGeometry.HitTest(300, 200, x, y, 5, 22));
    }

    [Fact]
    public void 見出しのドラッグで動かしエリアの外へは出さない()
    {
        var start = new Box(100, 100, 300, 200);
        Assert.Equal(new Box(150, 80, 300, 200), FloatGeometry.Drag(start, FloatGrip.Move, 50, -20, Area, 100, 80));
        Assert.Equal(new Box(0, 0, 300, 200), FloatGeometry.Drag(start, FloatGrip.Move, -500, -500, Area, 100, 80));
    }

    [Fact]
    public void 右下の角で大きさを変え最小より小さくしない()
    {
        var start = new Box(100, 100, 300, 200);
        Assert.Equal(new Box(100, 100, 350, 260), FloatGeometry.Drag(start, FloatGrip.Right | FloatGrip.Bottom, 50, 60, Area, 100, 80));
        Assert.Equal(new Box(100, 100, 100, 80), FloatGeometry.Drag(start, FloatGrip.Right | FloatGrip.Bottom, -900, -900, Area, 100, 80));
    }

    [Fact]
    public void 左上の角では反対側の辺を動かさない()
    {
        var start = new Box(100, 100, 300, 200);
        var b = FloatGeometry.Drag(start, FloatGrip.Left | FloatGrip.Top, -40, -30, Area, 100, 80);
        Assert.Equal(new Box(60, 70, 340, 230), b);
        var tooSmall = FloatGeometry.Drag(start, FloatGrip.Left | FloatGrip.Top, 500, 500, Area, 100, 80);
        Assert.Equal(start.Right, tooSmall.Right);
        Assert.Equal(start.Bottom, tooSmall.Bottom);
        Assert.Equal(100, tooSmall.Width);
        Assert.Equal(80, tooSmall.Height);
    }
}
