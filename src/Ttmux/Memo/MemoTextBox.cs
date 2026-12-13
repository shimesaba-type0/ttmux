using Ttmux.Ui;

namespace Ttmux.Memo;

/// <summary>メモの文字の欄。日本語を日本語のフォントで描き、Shift + ホイールで左右に動かす。</summary>
internal sealed class MemoTextBox : RichTextBox
{
    private const int WM_MOUSEWHEEL = 0x020A;
    private const int WM_HSCROLL = 0x0114;
    private const int SB_LINELEFT = 0;
    private const int SB_LINERIGHT = 1;

    public MemoTextBox(bool readOnly)
    {
        Dock = DockStyle.Fill;
        ReadOnly = readOnly;
        BorderStyle = BorderStyle.None;
        WordWrap = false;
        DetectUrls = false;
        HideSelection = false;
        AcceptsTab = true;
        ScrollBars = RichTextBoxScrollBars.Both;
        // AutoFont: 今のフォントに無い字(日本語など)を描けるフォントに割り当てる。これが無いと字が重なる。
        // DualFont: 日本語の入力では日本語のフォントを使う。
        LanguageOption = RichTextBoxLanguageOptions.AutoFont | RichTextBoxLanguageOptions.DualFont | RichTextBoxLanguageOptions.UIFonts;
        ApplyLook();
    }

    public void ApplyLook()
    {
        Font = TextLook.Font;
        ForeColor = TextLook.Fore;
        BackColor = TextLook.Back;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEWHEEL && !WordWrap && (ModifierKeys & Keys.Shift) != 0)
        {
            var delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
            var steps = Math.Max(1, Math.Abs(delta) / 120) * 3;
            var dir = new IntPtr(delta > 0 ? SB_LINELEFT : SB_LINERIGHT);
            for (var i = 0; i < steps; i++) Native.Win32.SendMessage(Handle, WM_HSCROLL, dir, IntPtr.Zero);
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }
}
