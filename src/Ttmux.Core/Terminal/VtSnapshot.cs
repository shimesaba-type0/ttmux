using System.Text;

namespace Ttmux.Core.Terminal;

/// <summary>
/// 画面の写しを、それを描き直す文字の流れ(エスケープシーケンス)にする。
/// 同じ大きさの真っさらな <see cref="VtScreen"/> に流すと、同じ画面になる。
/// 途中からつないだ view に画面全体を渡すのに使う。
/// </summary>
public static class VtSnapshot
{
    public static string ToAnsi(VtScreen screen)
    {
        var sb = new StringBuilder();
        sb.Append("\x1b[0m\x1b[?7l"); // 描いている間は折り返さない

        if (screen.AltScreen)
        {
            DrawBuffer(sb, screen, (x, y) => screen.MainCell(x, y));
            // 主画面に戻ったときのカーソルは分からないので、左下に置いておく
            sb.Append($"\x1b[{screen.Rows};1H\x1b[?1049h");
        }
        DrawBuffer(sb, screen, (x, y) => screen[x, y]);

        // 状態を戻す
        sb.Append("\x1b[0m");
        if (screen.ScrollTop != 0 || screen.ScrollBottom != screen.Rows - 1)
            sb.Append($"\x1b[{screen.ScrollTop + 1};{screen.ScrollBottom + 1}r");
        if (screen.AutoWrap) sb.Append("\x1b[?7h");
        if (screen.OriginMode) sb.Append("\x1b[?6h");
        if (screen.InsertMode) sb.Append("\x1b[4h");
        sb.Append(screen.CursorVisible ? "\x1b[?25h" : "\x1b[?25l");
        // 原点モードの前にカーソルを置くと位置がずれるので、原点モードでは領域の中の位置で書く
        var y = screen.OriginMode ? screen.CursorY - screen.ScrollTop : screen.CursorY;
        sb.Append($"\x1b[{y + 1};{screen.CursorX + 1}H");
        if (screen.WrapPending)
        {
            // 最後の桁に書いた直後の状態は、その桁の文字を書き直して作る
            var x = screen.CursorX;
            var cell = screen[x, screen.CursorY];
            if (cell.IsContinuation && x > 0)
            {
                x--;
                cell = screen[x, screen.CursorY];
                sb.Append($"\x1b[{y + 1};{x + 1}H");
            }
            if (screen.AutoWrap && !cell.IsContinuation)
            {
                AppendSgr(sb, VtAttr.Default, cell.Attr);
                sb.Append(cell.Text ?? " ");
                sb.Append("\x1b[0m");
            }
        }
        AppendSgr(sb, VtAttr.Default, screen.Pen);
        if (screen.G0LineDrawing) sb.Append("\x1b(0");
        if (screen.G1LineDrawing) sb.Append("\x1b)0");
        if (screen.ShiftOut) sb.Append('\x0e');
        if (screen.Title.Length > 0) sb.Append("\x1b]2;").Append(screen.Title.Replace("\a", "").Replace("\x1b", "")).Append('\a');
        return sb.ToString();
    }

    private static void DrawBuffer(StringBuilder sb, VtScreen screen, Func<int, int, VtCell> cellAt)
    {
        sb.Append("\x1b[0m\x1b[H\x1b[2J");
        var attr = VtAttr.Default;
        for (var y = 0; y < screen.Rows; y++)
        {
            // 行末の、飾りのない空白は書かない
            var end = screen.Cols;
            while (end > 0)
            {
                var c = cellAt(end - 1, y);
                if (c.Text != null || c.IsContinuation || c.Attr != VtAttr.Default) break;
                end--;
            }
            if (end == 0) continue;
            sb.Append($"\x1b[{y + 1};1H");
            for (var x = 0; x < end; x++)
            {
                var c = cellAt(x, y);
                if (c.IsContinuation) continue;
                if (c.Attr != attr)
                {
                    AppendSgr(sb, attr, c.Attr);
                    attr = c.Attr;
                }
                sb.Append(c.Text ?? " ");
            }
        }
        sb.Append("\x1b[0m");
    }

    /// <summary>from から to へ飾りを変える SGR。いったん 0 に戻してから全部書く。</summary>
    private static void AppendSgr(StringBuilder sb, VtAttr from, VtAttr to)
    {
        if (from == to) return;
        sb.Append("\x1b[0");
        var s = to.Style;
        if (s.HasFlag(VtStyle.Bold)) sb.Append(";1");
        if (s.HasFlag(VtStyle.Dim)) sb.Append(";2");
        if (s.HasFlag(VtStyle.Italic)) sb.Append(";3");
        if (s.HasFlag(VtStyle.Underline)) sb.Append(";4");
        if (s.HasFlag(VtStyle.Blink)) sb.Append(";5");
        if (s.HasFlag(VtStyle.Inverse)) sb.Append(";7");
        if (s.HasFlag(VtStyle.Hidden)) sb.Append(";8");
        if (s.HasFlag(VtStyle.Strike)) sb.Append(";9");
        AppendColor(sb, to.Fg, 38);
        AppendColor(sb, to.Bg, 48);
        sb.Append('m');
    }

    private static void AppendColor(StringBuilder sb, VtColor color, int code)
    {
        if (color.IsDefault) return;
        if (color.IsIndexed)
        {
            sb.Append(';').Append(code).Append(";5;").Append(color.Index);
            return;
        }
        var (r, g, b) = color.ToRgb();
        sb.Append(';').Append(code).Append(";2;").Append(r).Append(';').Append(g).Append(';').Append(b);
    }
}
