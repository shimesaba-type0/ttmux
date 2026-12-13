using System.Text;
using Ttmux.Core.TeraTerm;

namespace Ttmux.Core.Text;

/// <summary>RichTextBox に渡す RTF を組み立てる部品。</summary>
public static class RtfText
{
    /// <summary>\f0 だけのフォント表。日本語のフォントなら文字集合を Shift_JIS(128)にする。</summary>
    public static string FontTable(string fontName)
    {
        var japanese = TextFonts.LooksJapanese(fontName);
        var sb = new StringBuilder(@"{\fonttbl{\f0\fmodern\fcharset").Append(japanese ? 128 : 0).Append(' ');
        AppendFontName(sb, fontName, japanese);
        sb.Append(";}}");
        return sb.ToString();
    }

    /// <summary>文書の頭。フォント表と、\f0 と文字の大きさまで。色表はこのあとに足す。</summary>
    public static string Header(string fontName) =>
        @"{\rtf1\ansi\deff0\uc1" + FontTable(fontName);

    /// <summary>文字の大きさ(\fs は半ポイント)。</summary>
    public static string FontSize(float points) => $@"\f0\fs{(int)Math.Round(Math.Clamp(points, 1f, 200f) * 2)} ";

    public static string ColorEntry(RgbColor c) => $@"\red{c.R}\green{c.G}\blue{c.B};";

    /// <summary>本文の文字を RTF に書く。日本語などは \uN? にする。タブ以外の制御文字は落とす。</summary>
    public static void Escape(StringBuilder sb, string text)
    {
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '\\': sb.Append(@"\\"); break;
                case '{': sb.Append(@"\{"); break;
                case '}': sb.Append(@"\}"); break;
                case '\t': sb.Append(@"\tab "); break;
                default:
                    if (ch < 0x20) break;
                    if (ch < 0x80) sb.Append(ch);
                    else sb.Append(@"\u").Append((short)ch).Append('?');
                    break;
            }
        }
    }

    public static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length);
        Escape(sb, text);
        return sb.ToString();
    }

    /// <summary>フォント名。英数字はそのまま、日本語の名前は Shift_JIS の \'hh で書く(RichEdit がそう読む)。</summary>
    private static void AppendFontName(StringBuilder sb, string name, bool japanese)
    {
        Encoding? sjis = null;
        if (japanese && name.Any(c => c >= 0x80))
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            sjis = Encoding.GetEncoding(932);
        }
        foreach (var ch in name)
        {
            if (ch is ';' or '{' or '}' or '\\' || ch < 0x20) continue;
            if (ch < 0x80) sb.Append(ch);
            else if (sjis != null)
                foreach (var b in sjis.GetBytes(ch.ToString())) sb.Append(@"\'").Append(b.ToString("x2"));
            else sb.Append(@"\u").Append((short)ch).Append('?');
        }
    }
}
