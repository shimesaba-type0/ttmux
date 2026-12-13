using System.Globalization;
using Markdig;
using Ttmux.Core.TeraTerm;

namespace Ttmux.Core.Text;

/// <summary>プレビューの見た目。フォントと色はメモの設定に合わせる。</summary>
public sealed record MarkdownStyle(string FontName, float FontSize, RgbColor Fore, RgbColor Back);

/// <summary>メモの Markdown を HTML にする。メモに書いた HTML はそのまま文字として出す(動かさない)。</summary>
public static class MarkdownHtml
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    /// <summary>本文の HTML(body の中身)。</summary>
    public static string Body(string markdown) => Markdown.ToHtml(markdown ?? "", Pipeline);

    /// <summary>
    /// プレビューに出す HTML 全体。スクリプトと外のページの読み込みは CSP で止め、画像は https と data だけ許す。
    /// </summary>
    public static string Page(string body, MarkdownStyle style)
    {
        var fg = style.Fore;
        var bg = style.Back;
        var dark = Luma(bg) < 128;
        var line = Mix(bg, fg, 0.2);
        var code = Mix(bg, fg, dark ? 0.12 : 0.06);
        var sub = Mix(bg, fg, 0.65);
        var link = dark ? new RgbColor(0x6C, 0xB6, 0xFF) : new RgbColor(0x09, 0x69, 0xDA);
        var size = style.FontSize.ToString("0.#", CultureInfo.InvariantCulture);
        var font = CssString(style.FontName);
        return $$"""
            <!DOCTYPE html>
            <html><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; img-src https: data:">
            <style>
            html { background: {{Hex(bg)}}; }
            body { margin: 12px 16px; color: {{Hex(fg)}}; background: {{Hex(bg)}}; font-family: {{font}}, "Yu Gothic UI", "Meiryo", sans-serif; font-size: {{size}}pt; line-height: 1.6; word-wrap: break-word; }
            h1, h2 { border-bottom: 1px solid {{Hex(line)}}; padding-bottom: .2em; }
            h1, h2, h3, h4, h5, h6 { margin: 1.2em 0 .5em; line-height: 1.3; }
            a { color: {{Hex(link)}}; }
            code, pre { font-family: {{font}}, "BIZ UDGothic", "MS Gothic", monospace; background: {{Hex(code)}}; border-radius: 4px; }
            code { padding: .1em .3em; }
            pre { padding: 10px 12px; overflow-x: auto; }
            pre code { padding: 0; background: none; }
            blockquote { margin: 0; padding: 0 1em; color: {{Hex(sub)}}; border-left: 4px solid {{Hex(line)}}; }
            table { border-collapse: collapse; }
            th, td { border: 1px solid {{Hex(line)}}; padding: 4px 10px; }
            th { background: {{Hex(code)}}; }
            hr { border: none; border-top: 1px solid {{Hex(line)}}; }
            img { max-width: 100%; }
            ul.contains-task-list { list-style: none; padding-left: 1.2em; }
            </style></head>
            <body>{{body}}</body></html>
            """;
    }

    private static string Hex(RgbColor c) => c.ToString();

    private static int Luma(RgbColor c) => (c.R * 299 + c.G * 587 + c.B * 114) / 1000;

    private static RgbColor Mix(RgbColor a, RgbColor b, double t) => new(
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    /// <summary>CSS の文字列として安全に引用する(フォント名に " や \ や改行があっても壊れない)。</summary>
    public static string CssString(string text)
    {
        var sb = new System.Text.StringBuilder("\"");
        foreach (var ch in text ?? "")
        {
            if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
            else if (ch < 0x20 || ch == '<' || ch == '>') sb.Append('\\').Append(((int)ch).ToString("X", CultureInfo.InvariantCulture)).Append(' ');
            else sb.Append(ch);
        }
        return sb.Append('"').ToString();
    }

    /// <summary>JavaScript の文字列リテラルにする(プレビューの本文を差し替えるときに使う)。</summary>
    public static string JsString(string text) => System.Text.Json.JsonSerializer.Serialize(text ?? "");

    /// <summary>リンクとして開いてよい先か(http / https / mailto だけ)。</summary>
    public static bool IsOpenableLink(string? uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeMailto);
}
