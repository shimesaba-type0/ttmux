using System.Text;

namespace Ttmux.Core.Logs;

/// <summary>端末のログから、表示用でない制御文字やエスケープシーケンスを取り除く。</summary>
public static class LogText
{
    public static string Clean(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\x1b')
            {
                i = SkipEscape(text, i);
                continue;
            }
            switch (c)
            {
                case '\r':
                    if (i + 1 < text.Length && text[i + 1] == '\n') continue;
                    sb.Append('\n'); // 行頭へ戻るだけの CR も改行として扱う
                    continue;
                case '\b':
                    if (sb.Length > 0 && sb[^1] != '\n') sb.Length--;
                    continue;
                case '\n':
                case '\t':
                    sb.Append(c);
                    continue;
            }
            if (c < 0x20 || c == 0x7f) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>ESC から始まる並びの最後の位置を返す。</summary>
    private static int SkipEscape(string t, int i)
    {
        if (i + 1 >= t.Length) return i;
        var next = t[i + 1];
        if (next == '[')
        {
            // CSI: 引数のあとの 0x40〜0x7E で終わる
            for (var j = i + 2; j < t.Length; j++)
                if (t[j] >= 0x40 && t[j] <= 0x7e) return j;
            return t.Length - 1;
        }
        if (next == ']' || next == 'P' || next == '_' || next == '^')
        {
            // OSC / DCS など: BEL か ESC \ で終わる
            for (var j = i + 2; j < t.Length; j++)
            {
                if (t[j] == '\a') return j;
                if (t[j] == '\x1b' && j + 1 < t.Length && t[j + 1] == '\\') return j + 1;
            }
            return t.Length - 1;
        }
        if (next is '(' or ')' or '*' or '+' or '#') return Math.Min(i + 2, t.Length - 1);
        return i + 1;
    }
}
