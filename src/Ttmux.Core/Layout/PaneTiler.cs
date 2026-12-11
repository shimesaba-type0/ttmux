namespace Ttmux.Core.Layout;

/// <summary>ペインの並べ方。</summary>
public enum LayoutKind
{
    /// <summary>横に並べる。</summary>
    Columns,
    /// <summary>縦に積む。</summary>
    Rows,
    /// <summary>田の字(格子)。</summary>
    Grid,
    /// <summary>左に大きなメイン、右にサブを縦に積む。</summary>
    MainSub,
}

/// <summary>画面上の長方形(ピクセル)。</summary>
public readonly record struct Box(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public int CenterX => X + Width / 2;
    public int CenterY => Y + Height / 2;
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}

/// <summary>境界線の向き。Vertical は左右を分ける縦の線。</summary>
public enum SplitAxis
{
    Vertical,
    Horizontal,
}

/// <summary>
/// ドラッグできる境界線。Weights のうち Index 番目と Index+1 番目の間にある。
/// Group は比率の組(列の比率なら "cols"、行なら "rows"、メイン+サブの右側なら "subs")。
/// </summary>
public readonly record struct PaneSplitter(SplitAxis Axis, string Group, int Index, Box Bounds, int SpanStart, int SpanLength);

/// <summary>レイアウトの計算結果。</summary>
public sealed class LayoutResult
{
    public List<Box> Panes { get; } = new();
    public List<PaneSplitter> Splitters { get; } = new();
}

/// <summary>タブごとの並べ方と、境界線を動かしたときの比率。</summary>
public sealed class LayoutState
{
    public LayoutKind Kind { get; set; } = LayoutKind.Columns;

    /// <summary>比率の組。キーは "cols" / "rows" / "subs"。</summary>
    public Dictionary<string, List<double>> Weights { get; } = new();

    /// <summary>指定した数の比率を返す。数が合わなければ均等に作り直す。</summary>
    public List<double> GetWeights(string group, int count)
    {
        if (!Weights.TryGetValue(group, out var w) || w.Count != count || w.Any(x => x <= 0 || double.IsNaN(x)))
        {
            w = Enumerable.Repeat(1.0, count).ToList();
            Weights[group] = w;
        }
        return w;
    }

    public void ResetWeights() => Weights.Clear();

    public static LayoutKind Next(LayoutKind kind) => kind switch
    {
        LayoutKind.Columns => LayoutKind.Rows,
        LayoutKind.Rows => LayoutKind.Grid,
        LayoutKind.Grid => LayoutKind.MainSub,
        _ => LayoutKind.Columns,
    };

    public static string DisplayName(LayoutKind kind) => kind switch
    {
        LayoutKind.Columns => "横に並べる",
        LayoutKind.Rows => "縦に積む",
        LayoutKind.Grid => "田の字",
        LayoutKind.MainSub => "メイン+サブ",
        _ => kind.ToString(),
    };

    public static bool TryParse(string text, out LayoutKind kind)
    {
        foreach (var k in Enum.GetValues<LayoutKind>())
        {
            if (string.Equals(DisplayName(k), text.Trim(), StringComparison.Ordinal) ||
                string.Equals(k.ToString(), text.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                kind = k;
                return true;
            }
        }
        kind = LayoutKind.Columns;
        return false;
    }
}

/// <summary>ペインを隙間なく並べる計算。</summary>
public static class PaneTiler
{
    /// <summary>
    /// area の中に count 個のペインを並べる。gap はペインの間とまわりの隙間(境界線の太さ)。
    /// </summary>
    public static LayoutResult Compute(LayoutState state, int count, Box area, int gap)
    {
        var r = new LayoutResult();
        if (count <= 0) return r;
        var inner = new Box(area.X + gap, area.Y + gap, Math.Max(1, area.Width - gap * 2), Math.Max(1, area.Height - gap * 2));
        if (count == 1)
        {
            r.Panes.Add(inner);
            return r;
        }

        switch (state.Kind)
        {
            case LayoutKind.Columns:
                SplitLine(r, inner, SplitAxis.Vertical, state.GetWeights("cols", count), "cols", gap, addPanes: true);
                break;
            case LayoutKind.Rows:
                SplitLine(r, inner, SplitAxis.Horizontal, state.GetWeights("rows", count), "rows", gap, addPanes: true);
                break;
            case LayoutKind.Grid:
                ComputeGrid(r, state, count, inner, gap);
                break;
            case LayoutKind.MainSub:
                ComputeMainSub(r, state, count, inner, gap);
                break;
        }
        return r;
    }

    /// <summary>1 つの方向に、比率どおりに分ける。分けた箱を返す。</summary>
    private static List<Box> SplitLine(LayoutResult r, Box box, SplitAxis axis, List<double> weights, string group, int gap, bool addPanes)
    {
        var total = axis == SplitAxis.Vertical ? box.Width : box.Height;
        var sizes = Sizes(weights, total - gap * (weights.Count - 1));
        var boxes = new List<Box>();
        var pos = axis == SplitAxis.Vertical ? box.X : box.Y;
        for (var i = 0; i < sizes.Count; i++)
        {
            var b = axis == SplitAxis.Vertical
                ? new Box(pos, box.Y, sizes[i], box.Height)
                : new Box(box.X, pos, box.Width, sizes[i]);
            boxes.Add(b);
            if (addPanes) r.Panes.Add(b);
            pos += sizes[i];
            if (i < sizes.Count - 1)
            {
                var sb = axis == SplitAxis.Vertical
                    ? new Box(pos, box.Y, gap, box.Height)
                    : new Box(box.X, pos, box.Width, gap);
                var spanStart = axis == SplitAxis.Vertical ? box.X : box.Y;
                r.Splitters.Add(new PaneSplitter(axis, group, i, sb, spanStart, total));
                pos += gap;
            }
        }
        return boxes;
    }

    private static void ComputeGrid(LayoutResult r, LayoutState state, int count, Box inner, int gap)
    {
        var cols = (int)Math.Ceiling(Math.Sqrt(count));
        var rows = (int)Math.Ceiling(count / (double)cols);
        // 行の境界線はそのまま使う
        var rowBoxes = SplitLine(r, inner, SplitAxis.Horizontal, state.GetWeights("rows", rows), "rows", gap, addPanes: false);

        var colWeights = state.GetWeights("cols", cols);
        var full = new LayoutResult();
        var colBoxes = SplitLine(full, inner, SplitAxis.Vertical, colWeights, "cols", gap, addPanes: false);

        var index = 0;
        for (var row = 0; row < rows; row++)
        {
            var rb = rowBoxes[row];
            var inRow = Math.Min(cols, count - index);
            for (var c = 0; c < inRow; c++)
            {
                var left = colBoxes[c].X;
                // 最後の行で足りない分は、最後のペインが右端まで広がる
                var right = c == inRow - 1 ? colBoxes[cols - 1].Right : colBoxes[c].Right;
                r.Panes.Add(new Box(left, rb.Y, right - left, rb.Height));
                index++;
            }
        }
        // 列の境界線(上の行から下の行まで通す。最後の行が欠けている所は除く)
        for (var c = 0; c < cols - 1; c++)
        {
            var sp = full.Splitters[c];
            var bottom = rowBoxes[rows - 1].Bottom;
            var lastRowCount = count - (rows - 1) * cols;
            if (c >= lastRowCount - 1 && rows > 1) bottom = rowBoxes[rows - 2].Bottom;
            var b = new Box(sp.Bounds.X, inner.Y, sp.Bounds.Width, bottom - inner.Y);
            r.Splitters.Add(sp with { Bounds = b });
        }
    }

    private static void ComputeMainSub(LayoutResult r, LayoutState state, int count, Box inner, int gap)
    {
        var mainWeights = state.GetWeights("cols", 2);
        var halves = SplitLine(r, inner, SplitAxis.Vertical, mainWeights, "cols", gap, addPanes: false);
        r.Panes.Add(halves[0]);
        r.Panes.AddRange(SplitLine(r, halves[1], SplitAxis.Horizontal, state.GetWeights("subs", count - 1), "subs", gap, addPanes: false));
    }

    /// <summary>比率を合計 total のピクセルに割り振る(端数は最後に寄せる)。</summary>
    public static List<int> Sizes(IReadOnlyList<double> weights, int total)
    {
        total = Math.Max(weights.Count, total);
        var sum = weights.Sum();
        var sizes = new List<int>(weights.Count);
        var used = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            var s = i == weights.Count - 1 ? total - used : (int)Math.Round(total * weights[i] / sum);
            s = Math.Max(1, s);
            sizes.Add(s);
            used += s;
        }
        return sizes;
    }

    /// <summary>
    /// 境界線を delta ピクセル動かしたときの比率を求める。隣どうしの 2 つだけが伸び縮みし、
    /// どちらも minSize ピクセルより小さくはならない。totalPixels は比率の組全体の長さ(隙間を除く)。
    /// </summary>
    public static void ApplyDrag(List<double> weights, int index, int delta, int totalPixels, int minSize)
    {
        if (index < 0 || index + 1 >= weights.Count || totalPixels <= 0) return;
        var sum = weights.Sum();
        var a = weights[index] / sum * totalPixels;
        var b = weights[index + 1] / sum * totalPixels;
        var pair = a + b;
        var min = Math.Min(minSize, pair / 2);
        var na = Math.Clamp(a + delta, min, pair - min);
        var nb = pair - na;
        weights[index] = na / totalPixels * sum;
        weights[index + 1] = nb / totalPixels * sum;
    }

    /// <summary>
    /// 今のペインから見て、矢印の方向にいちばん近いペインを返す。無ければ前後へ順に回る。
    /// dx, dy は -1, 0, 1。
    /// </summary>
    public static int Neighbor(IReadOnlyList<Box> panes, int current, int dx, int dy)
    {
        if (panes.Count == 0) return -1;
        if (current < 0 || current >= panes.Count) return 0;
        var c = panes[current];
        var best = -1;
        var bestScore = double.MaxValue;
        for (var i = 0; i < panes.Count; i++)
        {
            if (i == current) continue;
            var p = panes[i];
            bool inDirection = dx > 0 ? p.X >= c.Right - 1
                : dx < 0 ? p.Right <= c.X + 1
                : dy > 0 ? p.Y >= c.Bottom - 1
                : p.Bottom <= c.Y + 1;
            if (!inDirection) continue;
            // 進む方向の距離と、横ずれ(重なっていなければ罰点)
            double along, across;
            if (dx != 0)
            {
                along = Math.Abs(p.CenterX - c.CenterX);
                across = Overlap(p.Y, p.Bottom, c.Y, c.Bottom) > 0 ? 0 : Math.Abs(p.CenterY - c.CenterY) * 2;
            }
            else
            {
                along = Math.Abs(p.CenterY - c.CenterY);
                across = Overlap(p.X, p.Right, c.X, c.Right) > 0 ? 0 : Math.Abs(p.CenterX - c.CenterX) * 2;
            }
            var score = along + across;
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        if (best >= 0) return best;
        var step = dx + dy > 0 ? 1 : -1;
        return (current + step + panes.Count) % panes.Count;
    }

    private static int Overlap(int a1, int a2, int b1, int b2) => Math.Min(a2, b2) - Math.Max(a1, b1);
}
