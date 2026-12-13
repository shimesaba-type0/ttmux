using Ttmux.Native;
using Ttmux.Ui;

namespace Ttmux.Memo;

/// <summary>
/// メモの左の行番号。文字の欄の、見えている行の位置に合わせて番号を描く。
/// 折り返した行は、元の行の頭にだけ番号を出す。
/// </summary>
internal sealed class LineGutter : Control
{
    public LineGutter()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Left;
        Width = 40;
    }

    /// <summary>番号を合わせる文字の欄。</summary>
    public RichTextBox? Target { get; set; }

    /// <summary>文字の位置から、その行の番号(1 から)と、その位置が行の頭かを返す。番号が無ければ 0。</summary>
    public Func<int, (int Number, bool LineStart)> NumberAt { get; set; } = _ => (0, false);

    /// <summary>いちばん大きい番号(幅を決める)。</summary>
    public void SetMaxNumber(int max)
    {
        var digits = Math.Max(2, Math.Max(1, max).ToString().Length);
        var width = TextRenderer.MeasureText(new string('0', digits), TextLook.Font).Width + 14;
        if (Width != width) Width = width;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var back = TextLook.Mix(TextLook.Back, TextLook.Fore, 0.05);
        using (var b = new SolidBrush(back)) e.Graphics.FillRectangle(b, ClientRectangle);
        using (var p = new Pen(TextLook.Mix(TextLook.Back, TextLook.Fore, 0.15))) e.Graphics.DrawLine(p, Width - 1, 0, Width - 1, Height);
        var box = Target;
        if (box == null || !box.IsHandleCreated || !box.Visible) return;

        var color = TextLook.Mix(TextLook.Back, TextLook.Fore, 0.5);
        var first = Win32.SendMessage(box.Handle, Win32.EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero).ToInt32();
        var lineHeight = TextLook.Font.Height;
        var lastY = int.MinValue;
        for (var line = first; ; line++)
        {
            var ci = box.GetFirstCharIndexFromLine(line);
            if (ci < 0) break;
            int y;
            if (ci >= box.TextLength && ci > 0)
            {
                // 末尾の空の行は位置が取れないことがあるので、前の行の下に置く
                y = lastY == int.MinValue ? box.GetPositionFromCharIndex(ci - 1).Y + lineHeight : lastY + lineHeight;
            }
            else
            {
                y = box.GetPositionFromCharIndex(ci).Y;
            }
            if (y > ClientSize.Height) break;
            lastY = y;
            var (number, start) = NumberAt(ci);
            if (number > 0 && start)
                TextRenderer.DrawText(e.Graphics, number.ToString(), TextLook.Font, new Rectangle(0, y, Width - 7, lineHeight), color,
                    TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            if (ci >= box.TextLength) break;
        }
    }
}
