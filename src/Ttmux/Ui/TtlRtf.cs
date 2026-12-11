using System.Text;
using Ttmux.Core.Macro;

namespace Ttmux.Ui;

/// <summary>TTL を色付きの RTF にする(マクロビューワー用)。</summary>
internal static class TtlRtf
{
    // 色表の順番。\cf1 から数える
    private static readonly (TtlKind Kind, Color Color, bool Bold)[] Styles =
    {
        (TtlKind.Text, Color.FromArgb(0x1F, 0x23, 0x28), false),
        (TtlKind.Comment, Color.FromArgb(0x3C, 0x8A, 0x3C), false),
        (TtlKind.String, Color.FromArgb(0xA3, 0x15, 0x15), false),
        (TtlKind.CharCode, Color.FromArgb(0xB5, 0x5A, 0x00), false),
        (TtlKind.Number, Color.FromArgb(0x09, 0x86, 0x58), false),
        (TtlKind.Keyword, Color.FromArgb(0x00, 0x33, 0xCC), true),
        (TtlKind.Command, Color.FromArgb(0x7A, 0x3E, 0x9D), true),
        (TtlKind.Label, Color.FromArgb(0xC0, 0x30, 0x30), true),
        (TtlKind.Variable, Color.FromArgb(0x00, 0x52, 0x80), false),
        (TtlKind.Operator, Color.FromArgb(0x55, 0x5B, 0x63), false),
    };

    private const int LineNumberColor = 11;

    public static string Build(IReadOnlyList<string> lines)
    {
        var sb = new StringBuilder(lines.Sum(l => l.Length) * 2 + 512);
        sb.Append(@"{\rtf1\ansi\deff0{\fonttbl{\f0\fmodern\fcharset0 Consolas;}{\f1\fnil\fcharset128 MS Gothic;}}");
        sb.Append(@"{\colortbl ;");
        foreach (var (_, c, _) in Styles) sb.Append($@"\red{c.R}\green{c.G}\blue{c.B};");
        sb.Append(@"\red160\green166\blue173;}");
        sb.Append(@"\f0\fs20 ");

        var width = lines.Count.ToString().Length;
        var tokens = TtlTokenizer.Tokenize(lines);
        for (var n = 0; n < lines.Count; n++)
        {
            sb.Append($@"\cf{LineNumberColor}\b0 ");
            Escape(sb, (n + 1).ToString().PadLeft(width) + "  ");
            var line = lines[n];
            foreach (var t in tokens[n])
            {
                var style = Array.FindIndex(Styles, s => s.Kind == t.Kind);
                sb.Append($@"\cf{style + 1}{(Styles[style].Bold ? @"\b" : @"\b0")} ");
                Escape(sb, line.Substring(t.Start, t.Length));
            }
            sb.Append(@"\par").Append('\n');
        }
        sb.Append('}');
        return sb.ToString();
    }

    private static void Escape(StringBuilder sb, string text)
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
                    if (ch < 0x80) sb.Append(ch);
                    else sb.Append(@"\u").Append((short)ch).Append('?');
                    break;
            }
        }
    }
}
