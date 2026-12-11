namespace Ttmux.Core.TeraTerm;

/// <summary>文字色と背景色の組。設定には "#FFFFFF/#3A1010" の形で書く。</summary>
public readonly record struct ColorPair(RgbColor Fg, RgbColor Bg)
{
    public static bool TryParse(string? text, out ColorPair pair)
    {
        pair = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !RgbColor.TryParse(parts[0], out var fg) || !RgbColor.TryParse(parts[1], out var bg)) return false;
        pair = new ColorPair(fg, bg);
        return true;
    }

    public override string ToString() => $"{Fg}/{Bg}";

    public ColorPair Swapped => new(Bg, Fg);

    /// <summary>色見本に最初から並べる配色。</summary>
    public static IReadOnlyList<ColorPair> Presets { get; } = new[]
    {
        "#FFFFFF/#000000", "#C0C0C0/#000000", "#000000/#FFFFFF", "#00FF00/#000000",
        "#FFFFFF/#3A1010", "#FFFFFF/#3A2E10", "#FFFFFF/#102A3A", "#FFFFFF/#103A20",
        "#FFFFFF/#2A1040", "#F0F0F0/#202020", "#E0E0E0/#102040", "#202020/#F0E8D0",
    }.Select(s => TryParse(s, out var p) ? p : default).ToArray();
}

/// <summary>動いている Tera Term の色を変えるための一時マクロ。</summary>
public static class LiveColorMacro
{
    /// <summary>
    /// OSC 10 / 11(既定の文字色・背景色を変える制御シーケンス)を、
    /// 接続先から届いたものとして Tera Term に表示させる(dispstr)マクロの中身。
    /// </summary>
    public static string Build(ColorPair pair) =>
        "; ttmux がペインの色を変えるために作った一時ファイル\r\n" +
        $"dispstr #27']10;{Osc(pair.Fg)}'#27'\\'\r\n" +
        $"dispstr #27']11;{Osc(pair.Bg)}'#27'\\'\r\n" +
        "end\r\n";

    /// <summary>"rgb:rr/gg/bb" の形。</summary>
    public static string Osc(RgbColor c) => $"rgb:{c.R:x2}/{c.G:x2}/{c.B:x2}";
}
