namespace Ttmux.Core.Terminal;

/// <summary>
/// 端末の色を RGB にする。16 色は xterm に近い色、16〜231 は 6×6×6 の色、232〜255 は灰色。
/// 太字の 0〜7 番は明るい色(8〜15 番)で描く。
/// </summary>
public static class VtPalette
{
    private static readonly int[] Base16 =
    {
        0x000000, 0xCD3131, 0x0DBC79, 0xE5E510, 0x2472C8, 0xBC3FBC, 0x11A8CD, 0xE5E5E5,
        0x666666, 0xF14C4C, 0x23D18B, 0xF5F543, 0x3B8EEA, 0xD670D6, 0x29B8DB, 0xFFFFFF,
    };

    /// <summary>既定の文字の色。</summary>
    public const int DefaultForeground = 0xD4D7DB;

    /// <summary>既定の背景の色。</summary>
    public const int DefaultBackground = 0x0E1013;

    /// <summary>番号の色(0〜255)を 0xRRGGBB にする。</summary>
    public static int Indexed(int index)
    {
        if (index is < 0 or > 255) return DefaultForeground;
        if (index < 16) return Base16[index];
        if (index < 232)
        {
            var i = index - 16;
            static int Level(int v) => v == 0 ? 0 : 55 + v * 40;
            return (Level(i / 36) << 16) | (Level(i / 6 % 6) << 8) | Level(i % 6);
        }
        var gray = 8 + (index - 232) * 10;
        return (gray << 16) | (gray << 8) | gray;
    }

    /// <summary>セルの文字の色と背景の色(0xRRGGBB)。反転と太字と薄字を当てはめたもの。</summary>
    public static (int Fg, int Bg) Resolve(VtAttr attr)
    {
        var fg = attr.Fg.IsIndexed && attr.Fg.Index < 8 && attr.Style.HasFlag(VtStyle.Bold)
            ? Base16[attr.Fg.Index + 8]
            : ToRgb(attr.Fg, DefaultForeground);
        var bg = ToRgb(attr.Bg, DefaultBackground);
        if (attr.Style.HasFlag(VtStyle.Dim)) fg = Mix(fg, bg);
        if (attr.Style.HasFlag(VtStyle.Inverse)) (fg, bg) = (bg, fg);
        if (attr.Style.HasFlag(VtStyle.Hidden)) fg = bg;
        return (fg, bg);
    }

    private static int ToRgb(VtColor color, int fallback)
    {
        if (color.IsDefault) return fallback;
        if (color.IsIndexed) return Indexed(color.Index);
        var (r, g, b) = color.ToRgb();
        return (r << 16) | (g << 8) | b;
    }

    private static int Mix(int a, int b)
    {
        int Half(int shift) => ((((a >> shift) & 0xFF) + ((b >> shift) & 0xFF)) / 2) << shift;
        return Half(16) | Half(8) | Half(0);
    }
}
