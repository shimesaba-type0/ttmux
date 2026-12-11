namespace Ttmux.Core.Layout;

/// <summary>浮かせたペインのどこをつかんでいるか。端は組み合わせて角になる。</summary>
[Flags]
public enum FloatGrip
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
    /// <summary>見出しをつかんで動かす。</summary>
    Move = 16,
}

/// <summary>タイルから外して浮かせたペインの、位置と大きさの計算。</summary>
public static class FloatGeometry
{
    /// <summary>浮かせた直後の場所。元の場所の中ほどに、エリアの 6 割までの大きさで置く。</summary>
    public static Box Initial(Box current, Box area, int offset, int minWidth, int minHeight)
    {
        var w = Math.Max(minWidth, Math.Min(current.Width, area.Width * 3 / 5));
        var h = Math.Max(minHeight, Math.Min(current.Height, area.Height * 3 / 5));
        var x = current.X + Math.Max(offset, (current.Width - w) / 2);
        var y = current.Y + Math.Max(offset, (current.Height - h) / 2);
        return Clamp(new Box(x, y, w, h), area, minWidth, minHeight);
    }

    /// <summary>エリアの中に収める。大きすぎれば縮め、はみ出せば押し戻す。</summary>
    public static Box Clamp(Box b, Box area, int minWidth, int minHeight)
    {
        var w = Math.Max(Math.Min(minWidth, area.Width), Math.Min(b.Width, area.Width));
        var h = Math.Max(Math.Min(minHeight, area.Height), Math.Min(b.Height, area.Height));
        var x = Math.Max(area.X, Math.Min(b.X, area.Right - w));
        var y = Math.Max(area.Y, Math.Min(b.Y, area.Bottom - h));
        return new Box(x, y, w, h);
    }

    /// <summary>ペインの中の点 (x, y) がどこに当たるか。端から grip ピクセル以内なら端、見出しなら Move。</summary>
    public static FloatGrip HitTest(int width, int height, int x, int y, int grip, int headerHeight)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return FloatGrip.None;
        var g = FloatGrip.None;
        if (x < grip) g |= FloatGrip.Left;
        else if (x >= width - grip) g |= FloatGrip.Right;
        if (y < grip) g |= FloatGrip.Top;
        else if (y >= height - grip) g |= FloatGrip.Bottom;
        if (g == FloatGrip.None && y < headerHeight) g = FloatGrip.Move;
        return g;
    }

    /// <summary>つかんだ場所を dx, dy だけ動かしたあとの位置と大きさ。つかんでいない辺は動かさない。</summary>
    public static Box Drag(Box start, FloatGrip grip, int dx, int dy, Box area, int minWidth, int minHeight)
    {
        if (grip.HasFlag(FloatGrip.Move))
            return Clamp(start with { X = start.X + dx, Y = start.Y + dy }, area, minWidth, minHeight);

        int left = start.X, top = start.Y, right = start.Right, bottom = start.Bottom;
        if (grip.HasFlag(FloatGrip.Left)) left = Math.Max(area.X, Math.Min(start.X + dx, right - minWidth));
        if (grip.HasFlag(FloatGrip.Right)) right = Math.Min(area.Right, Math.Max(start.Right + dx, left + minWidth));
        if (grip.HasFlag(FloatGrip.Top)) top = Math.Max(area.Y, Math.Min(start.Y + dy, bottom - minHeight));
        if (grip.HasFlag(FloatGrip.Bottom)) bottom = Math.Min(area.Bottom, Math.Max(start.Bottom + dy, top + minHeight));
        return new Box(left, top, right - left, bottom - top);
    }
}
