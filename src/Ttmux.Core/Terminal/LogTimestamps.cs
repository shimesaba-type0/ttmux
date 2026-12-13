using System.Text.RegularExpressions;

namespace Ttmux.Core.Terminal;

/// <summary>
/// Tera Term のテキストのログで、行の頭に付く時刻([Sun Dec 13 10:18:55.123 2026] など)を取り除く。
/// 流れを何回に分けて渡しても、行の頭かどうかを覚えて続きから読む。
/// 時刻に見えるのは、[ と ] の間が数字と : を含み、英数字と空白と . - / : + だけでできているものだけ。
/// プロンプト([user@host ~]$ など)は @ や ~ を含むので消さない。
/// </summary>
public sealed class LogTimestamps
{
    private const int MaxLength = 48;
    private static readonly Regex Stamp = new(@"^\[[A-Za-z0-9 .\-/:+]*\d[A-Za-z0-9 .\-/:+]*\] ?$", RegexOptions.CultureInvariant);

    private bool _atLineStart = true;
    private string _held = "";

    /// <summary>時刻を除いた文字列を返す。行の頭の [ から先は、時刻かどうか分かるまで持っておく。</summary>
    public string Filter(string text)
    {
        if (_held.Length > 0)
        {
            text = _held + text;
            _held = "";
        }
        var sb = new System.Text.StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            if (_atLineStart && text[i] == '[')
            {
                var close = text.IndexOf(']', i, Math.Min(MaxLength, text.Length - i));
                if (close < 0)
                {
                    var nl = text.IndexOfAny(new[] { '\r', '\n' }, i);
                    if (nl < 0 && text.Length - i < MaxLength)
                    {
                        _held = text[i..]; // まだ ] が来ていない
                        return sb.ToString();
                    }
                }
                else
                {
                    var end = close + 1;
                    if (end < text.Length && text[end] == ' ') end++;
                    else if (end == text.Length)
                    {
                        // 後ろに空白が続くか分からないので待つ
                        _held = text[i..];
                        return sb.ToString();
                    }
                    var candidate = text[i..end];
                    if (candidate.Contains(':') && Stamp.IsMatch(candidate))
                    {
                        i = end;
                        _atLineStart = false;
                        continue;
                    }
                }
            }
            var c = text[i];
            sb.Append(c);
            _atLineStart = c == '\n';
            i++;
        }
        return sb.ToString();
    }

    /// <summary>持っている分を出し切る(流れが終わったとき)。</summary>
    public string Flush()
    {
        var s = _held;
        _held = "";
        return s;
    }
}
