using Ttmux.Core.Config;
using Ttmux.Core.TeraTerm;
using Ttmux.Core.Text;

namespace Ttmux.Ui;

/// <summary>
/// メモとマクロビューワーの見た目(フォント・大きさ・色・行番号・折り返し)。設定を保存したら Apply し直し、
/// Changed で開いている画面に知らせる(再起動はいらない)。
/// </summary>
internal static class TextLook
{
    public static Font Font { get; private set; } = new(TextFonts.Fallbacks[^1], TextFonts.DefaultSize);

    /// <summary>RTF のフォント表に書く名前。</summary>
    public static string FontName { get; private set; } = TextFonts.Fallbacks[^1];

    public static Color Fore { get; private set; } = Color.FromArgb(0x1F, 0x23, 0x28);
    public static Color Back { get; private set; } = Color.White;
    public static bool LineNumbers { get; private set; } = true;
    public static bool WordWrap { get; private set; }

    /// <summary>見た目が変わったとき。</summary>
    public static event Action? Changed;

    /// <summary>右クリックで行番号や折り返しを変えたとき、設定へ書き戻して保存する。</summary>
    public static Action<Action<AppSettings>>? Update;

    public static void Apply(AppSettings s)
    {
        FontName = TextFonts.Pick(s.TextFont, IsInstalled);
        var old = Font;
        Font = new Font(FontName, s.TextFontSize);
        if (ColorPair.TryParse(s.TextColors, out var c))
        {
            Fore = ToColor(c.Fg);
            Back = ToColor(c.Bg);
        }
        LineNumbers = s.MemoLineNumbers;
        WordWrap = s.MemoWordWrap;
        Changed?.Invoke();
        if (!ReferenceEquals(old, Font)) old.Dispose();
    }

    /// <summary>二つの色の間(t = 0 で a、1 で b)。</summary>
    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (int)Math.Round(a.R + (b.R - a.R) * t), (int)Math.Round(a.G + (b.G - a.G) * t), (int)Math.Round(a.B + (b.B - a.B) * t));

    public static RgbColor ToRgb(Color c) => new(c.R, c.G, c.B);

    private static Color ToColor(RgbColor c) => Color.FromArgb(c.R, c.G, c.B);

    private static bool IsInstalled(string name)
    {
        try
        {
            using var family = new FontFamily(name);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
