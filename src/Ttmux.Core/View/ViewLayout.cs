using Ttmux.Core.Layout;

namespace Ttmux.Core.View;

/// <summary>view 側のペインの並べ方。メイン側の並べ方とは別に、view で選ぶ。</summary>
public enum ViewLayoutKind
{
    /// <summary>枚数に合わせて格子に並べる。</summary>
    Auto,
    /// <summary>横に並べる。</summary>
    Horizontal,
    /// <summary>縦に並べる。</summary>
    Vertical,
}

public static class ViewLayout
{
    public static string DisplayName(ViewLayoutKind k) => k switch
    {
        ViewLayoutKind.Horizontal => "横並び",
        ViewLayoutKind.Vertical => "縦並び",
        _ => "自動",
    };

    /// <summary>
    /// ペインの置き場所を決める。spotlight が範囲内なら、そのペインを左に大きく(幅の 7 割)、残りを右に縦に並べる。
    /// </summary>
    public static IReadOnlyList<Box> Compute(ViewLayoutKind kind, int count, int width, int height, int gap, int spotlight = -1)
    {
        var result = new List<Box>(count);
        if (count <= 0 || width <= 0 || height <= 0) return result;
        if (count == 1)
        {
            result.Add(new Box(0, 0, width, height));
            return result;
        }
        if (spotlight >= 0 && spotlight < count)
        {
            var bigW = (int)Math.Round((width - gap) * 0.7);
            var rest = Column(count - 1, bigW + gap, width - bigW - gap, height, gap);
            var r = 0;
            for (var i = 0; i < count; i++)
                result.Add(i == spotlight ? new Box(0, 0, bigW, height) : rest[r++]);
            return result;
        }
        int cols, rows;
        switch (kind)
        {
            case ViewLayoutKind.Horizontal:
                cols = count;
                rows = 1;
                break;
            case ViewLayoutKind.Vertical:
                cols = 1;
                rows = count;
                break;
            default:
                cols = (int)Math.Ceiling(Math.Sqrt(count));
                rows = (int)Math.Ceiling(count / (double)cols);
                break;
        }
        for (var i = 0; i < count; i++)
        {
            var row = i / cols;
            var col = i % cols;
            // 最後の行が埋まらないときは、その行の枚数で幅を分ける。
            var inRow = row == rows - 1 ? count - row * cols : cols;
            var x0 = Split(width, inRow, gap, col);
            var y0 = Split(height, rows, gap, row);
            result.Add(new Box(x0.Start, y0.Start, x0.Size, y0.Size));
        }
        return result;
    }

    private static List<Box> Column(int n, int x, int w, int height, int gap)
    {
        var list = new List<Box>(n);
        for (var i = 0; i < n; i++)
        {
            var y = Split(height, n, gap, i);
            list.Add(new Box(x, y.Start, w, y.Size));
        }
        return list;
    }

    /// <summary>長さ total を n 個に分けたときの i 番目(すき間 gap)。端数は最後に寄せる。</summary>
    private static (int Start, int Size) Split(int total, int n, int gap, int i)
    {
        var each = Math.Max(1, (total - gap * (n - 1)) / n);
        var start = i * (each + gap);
        var size = i == n - 1 ? Math.Max(1, total - start) : each;
        return (start, size);
    }

    /// <summary>絵を縦横比を保って枠に収めたときの場所。</summary>
    public static Box Fit(int imageW, int imageH, Box frame)
    {
        if (imageW <= 0 || imageH <= 0 || frame.Width <= 0 || frame.Height <= 0) return frame;
        var scale = Math.Min(frame.Width / (double)imageW, frame.Height / (double)imageH);
        var w = Math.Max(1, (int)Math.Round(imageW * scale));
        var h = Math.Max(1, (int)Math.Round(imageH * scale));
        return new Box(frame.X + (frame.Width - w) / 2, frame.Y + (frame.Height - h) / 2, w, h);
    }
}
