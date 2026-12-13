using System.Text;

namespace Ttmux.Core.Terminal;

/// <summary>
/// 端末に届いた文字の流れ(エスケープシーケンスを含む)を読み、<see cref="VtScreen"/> を書き換える。
/// 途中で切れた流れを何回に分けて渡しても、続きから読む。
/// 応答を返す種類のもの(DSR など)は、見るだけなので何もしない。
/// </summary>
public sealed class VtParser
{
    private const int MaxParams = 32;
    private const int MaxString = 4096;

    private enum State { Ground, Escape, EscapeIntermediate, Csi, Osc, OscEscape, IgnoreString, IgnoreStringEscape }

    private readonly VtScreen _screen;
    private State _state = State.Ground;
    private readonly List<int> _params = new();
    private int _current = -1;
    private char _private;
    private char _intermediate;
    private readonly StringBuilder _osc = new();
    private char _pendingHigh;
    private string? _lastPrinted;

    public VtParser(VtScreen screen) => _screen = screen;

    public VtScreen Screen => _screen;

    public void Feed(string text)
    {
        foreach (var c in text) Feed(c);
    }

    public void Feed(char c)
    {
        // 文字列の中(OSC など)でも、CAN と SUB は打ち切り、ESC は終わりの印になりうる
        switch (_state)
        {
            case State.Osc:
                FeedOsc(c);
                return;
            case State.OscEscape:
                if (c == '\\')
                {
                    FinishOsc();
                    _state = State.Ground;
                    return;
                }
                FinishOsc();
                _state = State.Escape;
                break; // ESC の次の文字として読み直す
            case State.IgnoreString:
                if (c == '\x1b') _state = State.IgnoreStringEscape;
                else if (c is '\a' or '\x18' or '\x1a') _state = State.Ground;
                return;
            case State.IgnoreStringEscape:
                _state = c == '\\' ? State.Ground : State.IgnoreString;
                if (c == '\x1b') _state = State.IgnoreStringEscape;
                return;
        }

        if (_state == State.Ground && _pendingHigh == '\0' && c >= 0x20 && c != 0x7f && !char.IsSurrogate(c))
        {
            Print(c.ToString());
            return;
        }

        if (c < 0x20 || c == 0x7f)
        {
            if (c == '\x1b')
            {
                StartEscape();
                return;
            }
            if (c is '\x18' or '\x1a')
            {
                _state = State.Ground;
                return;
            }
            Control(c);
            return;
        }

        switch (_state)
        {
            case State.Ground:
                PrintPossiblySurrogate(c);
                break;
            case State.Escape:
                Escape(c);
                break;
            case State.EscapeIntermediate:
                EscapeWithIntermediate(c);
                break;
            case State.Csi:
                FeedCsi(c);
                break;
        }
    }

    // ---- 普通の文字 ----

    private void PrintPossiblySurrogate(char c)
    {
        if (char.IsHighSurrogate(c))
        {
            _pendingHigh = c;
            return;
        }
        if (char.IsLowSurrogate(c))
        {
            if (_pendingHigh != '\0')
            {
                var s = new string(new[] { _pendingHigh, c });
                _pendingHigh = '\0';
                Print(s);
            }
            return;
        }
        _pendingHigh = '\0';
        Print(c.ToString());
    }

    private void Print(string s)
    {
        _screen.Print(s);
        _lastPrinted = s;
    }

    private void Control(char c)
    {
        switch (c)
        {
            case '\b': _screen.Backspace(); break;
            case '\t': _screen.Tab(); break;
            case '\n':
            case '\v':
            case '\f':
                _screen.LineFeed();
                break;
            case '\r': _screen.CarriageReturn(); break;
            case '\x0e': _screen.ShiftOut = true; break;
            case '\x0f': _screen.ShiftOut = false; break;
        }
    }

    // ---- ESC ----

    private void StartEscape()
    {
        _pendingHigh = '\0';
        _state = State.Escape;
        _intermediate = '\0';
    }

    private void Escape(char c)
    {
        _state = State.Ground;
        switch (c)
        {
            case '[':
                _params.Clear();
                _current = -1;
                _private = '\0';
                _intermediate = '\0';
                _state = State.Csi;
                return;
            case ']':
                _osc.Clear();
                _state = State.Osc;
                return;
            case 'P':
            case 'X':
            case '^':
            case '_':
                _state = State.IgnoreString;
                return;
            case '(':
            case ')':
            case '*':
            case '+':
            case '#':
            case '%':
                _intermediate = c;
                _state = State.EscapeIntermediate;
                return;
            case '7': _screen.SaveCursor(); return;
            case '8': _screen.RestoreCursor(); return;
            case 'D': _screen.LineFeed(); return;
            case 'E':
                _screen.CarriageReturn();
                _screen.LineFeed();
                return;
            case 'H': _screen.SetTabStop(); return;
            case 'M': _screen.ReverseIndex(); return;
            case 'c': _screen.Reset(); return;
        }
    }

    private void EscapeWithIntermediate(char c)
    {
        _state = State.Ground;
        switch (_intermediate)
        {
            case '(':
                _screen.G0LineDrawing = c == '0';
                break;
            case ')':
                _screen.G1LineDrawing = c == '0';
                break;
        }
    }

    // ---- OSC ----

    private void FeedOsc(char c)
    {
        if (c == '\a')
        {
            FinishOsc();
            _state = State.Ground;
            return;
        }
        if (c == '\x1b')
        {
            _state = State.OscEscape;
            return;
        }
        if (c is '\x18' or '\x1a')
        {
            _state = State.Ground;
            return;
        }
        if (_osc.Length < MaxString) _osc.Append(c);
    }

    private void FinishOsc()
    {
        var s = _osc.ToString();
        var semi = s.IndexOf(';');
        if (semi > 0 && (s[..semi] == "0" || s[..semi] == "2")) _screen.Title = s[(semi + 1)..];
        _osc.Clear();
    }

    // ---- CSI ----

    private void FeedCsi(char c)
    {
        if (c >= '0' && c <= '9')
        {
            _current = _current < 0 ? c - '0' : Math.Min(_current * 10 + (c - '0'), 99999);
            return;
        }
        if (c == ';' || c == ':')
        {
            if (_params.Count < MaxParams) _params.Add(_current);
            _current = -1;
            return;
        }
        if (c is '?' or '>' or '<' or '=')
        {
            _private = c;
            return;
        }
        if (c >= 0x20 && c <= 0x2f)
        {
            _intermediate = c;
            return;
        }
        if (c >= 0x40 && c <= 0x7e)
        {
            if (_current >= 0 || _params.Count > 0)
                if (_params.Count < MaxParams) _params.Add(_current);
            _state = State.Ground;
            DispatchCsi(c);
            return;
        }
        // それ以外は読み捨てる
    }

    /// <summary>i 番目の引数。無いか 0 のときは def。</summary>
    private int P(int i, int def = 1) => i < _params.Count && _params[i] > 0 ? _params[i] : def;

    /// <summary>i 番目の引数。無いときは def(0 をそのまま使う)。</summary>
    private int P0(int i, int def = 0) => i < _params.Count && _params[i] >= 0 ? _params[i] : def;

    private void DispatchCsi(char final)
    {
        if (_intermediate != '\0') return; // DECSCUSR などは見た目に関係しないので無視
        if (_private == '?')
        {
            if (final is 'h' or 'l') DecMode(final == 'h');
            return;
        }
        if (_private != '\0') return;

        var s = _screen;
        switch (final)
        {
            case '@': s.InsertChars(P(0)); break;
            case 'A': s.MoveVertical(-P(0)); break;
            case 'B':
            case 'e':
                s.MoveVertical(P(0));
                break;
            case 'C':
            case 'a':
                s.MoveHorizontal(P(0));
                break;
            case 'D': s.MoveHorizontal(-P(0)); break;
            case 'E':
                s.MoveVertical(P(0));
                s.CarriageReturn();
                break;
            case 'F':
                s.MoveVertical(-P(0));
                s.CarriageReturn();
                break;
            case 'G':
            case '`':
                s.SetColumn(P(0) - 1);
                break;
            case 'H':
            case 'f':
                s.MoveTo(P(1) - 1, P(0) - 1);
                break;
            case 'I': s.Tab(P(0)); break;
            case 'J': s.EraseInDisplay(P0(0)); break;
            case 'K': s.EraseInLine(P0(0)); break;
            case 'L': s.InsertLines(P(0)); break;
            case 'M': s.DeleteLines(P(0)); break;
            case 'P': s.DeleteChars(P(0)); break;
            case 'S': s.ScrollUp(P(0)); break;
            case 'T':
                if (_params.Count <= 1) s.ScrollDown(P(0));
                break;
            case 'X': s.EraseChars(P(0)); break;
            case 'Z': s.BackTab(P(0)); break;
            case 'b':
                if (_lastPrinted != null)
                    for (var i = 0; i < Math.Min(P(0), s.Cols * s.Rows); i++) s.Print(_lastPrinted);
                break;
            case 'd': s.SetRow(P(0) - 1); break;
            case 'g': s.ClearTabStop(P0(0) == 3); break;
            case 'h':
                if (P0(0) == 4) s.InsertMode = true;
                break;
            case 'l':
                if (P0(0) == 4) s.InsertMode = false;
                break;
            case 'm': Sgr(); break;
            case 'r': s.SetScrollRegion(P(0) - 1, P(1, s.Rows) - 1); break;
            case 's': s.SaveCursor(); break;
            case 'u': s.RestoreCursor(); break;
        }
    }

    private void DecMode(bool on)
    {
        var s = _screen;
        for (var i = 0; i < Math.Max(1, _params.Count); i++)
        {
            switch (P0(i, -1))
            {
                case 6: s.SetOriginMode(on); break;
                case 7: s.AutoWrap = on; break;
                case 25: s.CursorVisible = on; break;
                case 47:
                    if (on) s.EnterAltScreen(clear: false);
                    else s.LeaveAltScreen(clear: false);
                    break;
                case 1047:
                    if (on) s.EnterAltScreen(clear: false);
                    else s.LeaveAltScreen(clear: true);
                    break;
                case 1048:
                    if (on) s.SaveCursor();
                    else s.RestoreCursor();
                    break;
                case 1049:
                    if (on)
                    {
                        s.SaveCursor();
                        s.EnterAltScreen(clear: true);
                    }
                    else
                    {
                        s.LeaveAltScreen(clear: true);
                        s.RestoreCursor();
                    }
                    break;
            }
        }
    }

    private void Sgr()
    {
        var pen = _screen.Pen;
        if (_params.Count == 0)
        {
            _screen.Pen = VtAttr.Default;
            return;
        }
        for (var i = 0; i < _params.Count; i++)
        {
            var p = _params[i] < 0 ? 0 : _params[i];
            switch (p)
            {
                case 0: pen = VtAttr.Default; break;
                case 1: pen = pen with { Style = pen.Style | VtStyle.Bold }; break;
                case 2: pen = pen with { Style = pen.Style | VtStyle.Dim }; break;
                case 3: pen = pen with { Style = pen.Style | VtStyle.Italic }; break;
                case 4: pen = pen with { Style = pen.Style | VtStyle.Underline }; break;
                case 5:
                case 6:
                    pen = pen with { Style = pen.Style | VtStyle.Blink };
                    break;
                case 7: pen = pen with { Style = pen.Style | VtStyle.Inverse }; break;
                case 8: pen = pen with { Style = pen.Style | VtStyle.Hidden }; break;
                case 9: pen = pen with { Style = pen.Style | VtStyle.Strike }; break;
                case 21:
                case 22:
                    pen = pen with { Style = pen.Style & ~(VtStyle.Bold | VtStyle.Dim) };
                    break;
                case 23: pen = pen with { Style = pen.Style & ~VtStyle.Italic }; break;
                case 24: pen = pen with { Style = pen.Style & ~VtStyle.Underline }; break;
                case 25: pen = pen with { Style = pen.Style & ~VtStyle.Blink }; break;
                case 27: pen = pen with { Style = pen.Style & ~VtStyle.Inverse }; break;
                case 28: pen = pen with { Style = pen.Style & ~VtStyle.Hidden }; break;
                case 29: pen = pen with { Style = pen.Style & ~VtStyle.Strike }; break;
                case >= 30 and <= 37: pen = pen with { Fg = VtColor.Indexed(p - 30) }; break;
                case 38:
                    if (ExtendedColor(ref i) is { } fg) pen = pen with { Fg = fg };
                    break;
                case 39: pen = pen with { Fg = VtColor.Default }; break;
                case >= 40 and <= 47: pen = pen with { Bg = VtColor.Indexed(p - 40) }; break;
                case 48:
                    if (ExtendedColor(ref i) is { } bg) pen = pen with { Bg = bg };
                    break;
                case 49: pen = pen with { Bg = VtColor.Default }; break;
                case >= 90 and <= 97: pen = pen with { Fg = VtColor.Indexed(p - 90 + 8) }; break;
                case >= 100 and <= 107: pen = pen with { Bg = VtColor.Indexed(p - 100 + 8) }; break;
            }
        }
        _screen.Pen = pen;
    }

    /// <summary>38;5;n と 38;2;r;g;b を読む。読んだ分だけ i を進める。</summary>
    private VtColor? ExtendedColor(ref int i)
    {
        if (i + 1 >= _params.Count) return null;
        var kind = _params[i + 1];
        if (kind == 5 && i + 2 < _params.Count)
        {
            var n = _params[i + 2];
            i += 2;
            return n >= 0 ? VtColor.Indexed(n) : null;
        }
        if (kind == 2 && i + 4 < _params.Count)
        {
            var r = Math.Clamp(_params[i + 2], 0, 255);
            var g = Math.Clamp(_params[i + 3], 0, 255);
            var b = Math.Clamp(_params[i + 4], 0, 255);
            i += 4;
            return VtColor.Rgb((byte)r, (byte)g, (byte)b);
        }
        i++;
        return null;
    }
}
