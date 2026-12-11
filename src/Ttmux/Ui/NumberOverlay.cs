namespace Ttmux.Ui;

/// <summary>
/// ペインの上に大きな番号を重ねて出す、透明な枠なしウィンドウ。
/// 埋め込んだ Tera Term は別プロセスの子ウィンドウなので、ふつうのコントロールでは上に描けないため、別ウィンドウにしている。
/// </summary>
internal sealed class NumberOverlay : Form
{
    private static readonly Color Key = Color.FromArgb(1, 2, 3);
    private readonly List<(Rectangle bounds, int number)> _marks = new();

    public NumberOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Key;
        TransparencyKey = Key;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_NOACTIVATE = 0x08000000;
            const int WS_EX_TOOLWINDOW = 0x00000080;
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    /// <summary>画面座標の範囲と、その中に出す番号(ペインの画面座標と番号)。</summary>
    public void SetMarks(Rectangle screenArea, IEnumerable<(Rectangle screenBounds, int number)> marks)
    {
        Bounds = screenArea;
        _marks.Clear();
        foreach (var (b, n) in marks)
            _marks.Add((new Rectangle(b.X - screenArea.X, b.Y - screenArea.Y, b.Width, b.Height), n));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Key);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        foreach (var (b, n) in _marks)
        {
            var size = Math.Min(LogicalToDeviceUnits(120), Math.Min(b.Width, b.Height) - 8);
            if (size < 24) size = 24;
            var r = new Rectangle(b.X + (b.Width - size) / 2, b.Y + (b.Height - size) / 2, size, size);
            using (var back = new SolidBrush(Theme.Prefix)) g.FillEllipse(back, r);
            using var font = new Font("Segoe UI", size * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel);
            TextRenderer.DrawText(g, n.ToString(), font, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
