namespace Ttmux.Core.Text;

/// <summary>メモやマクロビューワーに使う等幅フォントを決める。</summary>
public static class TextFonts
{
    /// <summary>設定が空か、入っていないフォントのときに順に試す。日本語の入った等幅フォントを先にする。</summary>
    public static readonly IReadOnlyList<string> Fallbacks = new[] { "BIZ UDGothic", "MS Gothic", "Consolas" };

    public const float DefaultSize = 10f;
    public const float MinSize = 6f;
    public const float MaxSize = 48f;

    /// <summary>使うフォント。configured が入っていればそれ、なければ Fallbacks のうち入っているもの。</summary>
    public static string Pick(string? configured, Func<string, bool> isInstalled)
    {
        if (!string.IsNullOrWhiteSpace(configured) && isInstalled(configured.Trim())) return configured.Trim();
        foreach (var name in Fallbacks)
            if (isInstalled(name)) return name;
        return Fallbacks[^1];
    }

    private static readonly string[] JapaneseHints =
    {
        "Gothic", "Mincho", "Meiryo", "Yu ", "BIZ UD", "UD Digi", "HG", "Osaka", "Noto Sans JP", "Noto Sans CJK", "Noto Serif JP", "Source Han", "Sarasa", "Myrica", "Cica", "HackGen", "PlemolJP", "UDEV", "Migu", "Ricty",
        "ゴシック", "明朝", "メイリオ", "游", "教科書", "丸",
    };

    /// <summary>名前から、日本語の字が入っていそうなフォントか。RTF の文字集合を決めるのに使う。</summary>
    public static bool LooksJapanese(string name) =>
        name.Any(c => c >= 0x3000) || JapaneseHints.Any(h => name.Contains(h, StringComparison.OrdinalIgnoreCase));
}
