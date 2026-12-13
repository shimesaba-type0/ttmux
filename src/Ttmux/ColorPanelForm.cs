using Ttmux.Core.TeraTerm;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>
/// ペインの色を決めるパネル。開いたまま何色でも試せて、外をクリックするか Esc で確定する。
/// </summary>
internal sealed class ColorPanelForm : Form
{
    private readonly ColorPair _original;
    private readonly List<string> _myColors;
    private ColorPair _current;
    private bool _editFg = true;
    private bool _inDialog;
    private bool _updating;
    private bool _closing;

    private readonly Panel _preview = new() { Height = 64, Dock = DockStyle.Top };
    private readonly FlowLayoutPanel _swatches = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, 2, 0, 2) };
    private readonly FlowLayoutPanel _mine = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, 2, 0, 2), MinimumSize = new Size(0, 30) };
    private readonly RadioButton _fgRadio = new() { Text = "文字", Checked = true, AutoSize = true };
    private readonly RadioButton _bgRadio = new() { Text = "背景", AutoSize = true };
    private readonly TrackBar[] _bars = new TrackBar[3];
    private readonly Label[] _values = new Label[3];

    public ColorPanelForm(string paneName, ColorPair start, IEnumerable<ColorPair> envColors, List<string> myColors, bool teraTermSetup = true)
    {
        _original = _current = start;
        _myColors = myColors;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        Text = $"色: {paneName}";
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        Font = Theme.UiFont();
        BackColor = Theme.Panel;
        AutoScaleMode = AutoScaleMode.Dpi;
        Padding = new Padding(10);
        ClientSize = new Size(392, 10);

        _preview.Paint += (_, e) => PaintPreview(e.Graphics, _preview.ClientRectangle);

        var rgb = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        rgb.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rgb.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rgb.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        var names = new[] { "赤", "緑", "青" };
        for (var i = 0; i < 3; i++)
        {
            var bar = new TrackBar { Minimum = 0, Maximum = 16, TickFrequency = 1, SmallChange = 1, LargeChange = 4, Dock = DockStyle.Fill, AutoSize = false, Height = 30 };
            bar.ValueChanged += (_, _) => OnBarChanged();
            _bars[i] = bar;
            _values[i] = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.SubText, Font = Theme.MonoFont(9f) };
            rgb.Controls.Add(new Label { Text = names[i], AutoSize = true, Anchor = AnchorStyles.Left }, 0, i);
            rgb.Controls.Add(bar, 1, i);
            rgb.Controls.Add(_values[i], 2, i);
        }

        var target = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        target.Controls.Add(new Label { Text = "変える色:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
        target.Controls.Add(_fgRadio);
        target.Controls.Add(_bgRadio);
        var swap = SmallButton("入れ替え", (_, _) => SetCurrent(_current.Swapped));
        var pick = SmallButton("直接選ぶ…", (_, _) => PickDirect());
        target.Controls.Add(swap);
        target.Controls.Add(pick);
        _fgRadio.CheckedChanged += (_, _) => { _editFg = _fgRadio.Checked; SyncBars(); };

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
        actions.Controls.Add(SmallButton("マイ配色に保存", (_, _) => SaveMine()));
        actions.Controls.Add(SmallButton("開いたときの色に戻す", (_, _) => SetCurrent(_original)));
        if (teraTermSetup) actions.Controls.Add(SmallButton("Tera Term の色設定…", (_, _) => OpenTeraTermSetup?.Invoke()));

        var hint = new Label
        {
            Text = "この画面の外をクリックするか Esc で確定します。",
            Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.SubText, Padding = new Padding(0, 8, 0, 0),
        };

        foreach (var p in envColors.Concat(ColorPair.Presets).Distinct()) _swatches.Controls.Add(Swatch(p, removable: false));
        RebuildMine();

        // Dock=Top は後に足したものほど上に来る
        Controls.Add(hint);
        Controls.Add(actions);
        Controls.Add(rgb);
        Controls.Add(target);
        Controls.Add(_mine);
        Controls.Add(Caption("マイ配色(右クリックで消す)"));
        Controls.Add(_swatches);
        Controls.Add(Caption("色見本"));
        Controls.Add(_preview);

        SyncBars();
    }

    /// <summary>色が変わるたび(試しているあいだも)。</summary>
    public event Action<ColorPair>? ColorChanged;

    /// <summary>「Tera Term の色設定」が押されたとき。</summary>
    public event Action? OpenTeraTermSetup;

    public ColorPair Current => _current;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeight();
    }

    private void FitHeight()
    {
        PerformLayout();
        var bottom = Controls.Cast<Control>().Max(c => c.Bottom);
        ClientSize = new Size(ClientSize.Width, bottom + Padding.Bottom);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!_inDialog && !_closing) BeginInvoke(Close);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _closing = true;
        base.OnFormClosing(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void SetCurrent(ColorPair pair)
    {
        if (pair == _current) return;
        _current = pair;
        SyncBars();
        _preview.Invalidate();
        foreach (Control c in _swatches.Controls) c.Invalidate();
        foreach (Control c in _mine.Controls) c.Invalidate();
        ColorChanged?.Invoke(pair);
    }

    private void SyncBars()
    {
        _updating = true;
        var c = _editFg ? _current.Fg : _current.Bg;
        var v = new[] { c.R, c.G, c.B };
        for (var i = 0; i < 3; i++)
        {
            _bars[i].Value = RgbColor.ToStep(v[i]);
            _values[i].Text = v[i].ToString();
        }
        _updating = false;
    }

    private void OnBarChanged()
    {
        if (_updating) return;
        var c = new RgbColor(RgbColor.FromStep(_bars[0].Value), RgbColor.FromStep(_bars[1].Value), RgbColor.FromStep(_bars[2].Value));
        SetCurrent(_editFg ? _current with { Fg = c } : _current with { Bg = c });
    }

    private void PickDirect()
    {
        var c = _editFg ? _current.Fg : _current.Bg;
        using var dlg = new ColorDialog { FullOpen = true, Color = Color.FromArgb(c.R, c.G, c.B) };
        _inDialog = true;
        try
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
        }
        finally
        {
            _inDialog = false;
        }
        var picked = new RgbColor(dlg.Color.R, dlg.Color.G, dlg.Color.B);
        SetCurrent(_editFg ? _current with { Fg = picked } : _current with { Bg = picked });
    }

    private void SaveMine()
    {
        var text = _current.ToString();
        if (_myColors.Contains(text)) return;
        _myColors.Add(text);
        RebuildMine();
        MyColorsChanged?.Invoke();
    }

    /// <summary>マイ配色が増えた・減ったとき(設定に保存する)。</summary>
    public event Action? MyColorsChanged;

    private void RebuildMine()
    {
        _mine.Controls.Clear();
        foreach (var text in _myColors)
            if (ColorPair.TryParse(text, out var p)) _mine.Controls.Add(Swatch(p, removable: true));
        if (_mine.Controls.Count == 0)
            _mine.Controls.Add(new Label { Text = "まだありません", AutoSize = true, ForeColor = Theme.SubText, Margin = new Padding(0, 6, 0, 6) });
        if (IsHandleCreated) FitHeight();
    }

    private Control Swatch(ColorPair pair, bool removable)
    {
        var b = new Panel { Size = new Size(42, 26), Margin = new Padding(0, 0, 4, 4), Cursor = Cursors.Hand };
        b.Paint += (_, e) =>
        {
            var r = b.ClientRectangle;
            using (var bg = new SolidBrush(Color.FromArgb(pair.Bg.R, pair.Bg.G, pair.Bg.B))) e.Graphics.FillRectangle(bg, r);
            TextRenderer.DrawText(e.Graphics, "Aa", Theme.MonoFont(9f), r, Color.FromArgb(pair.Fg.R, pair.Fg.G, pair.Fg.B),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            using var pen = new Pen(pair == _current ? Theme.Prefix : Theme.Line, pair == _current ? 2 : 1);
            e.Graphics.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
        };
        b.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                SetCurrent(pair);
            }
            else if (e.Button == MouseButtons.Right && removable)
            {
                _myColors.Remove(pair.ToString());
                RebuildMine();
                MyColorsChanged?.Invoke();
            }
        };
        new ToolTip().SetToolTip(b, $"文字 {pair.Fg}  背景 {pair.Bg}");
        return b;
    }

    private void PaintPreview(Graphics g, Rectangle r)
    {
        using (var bg = new SolidBrush(Color.FromArgb(_current.Bg.R, _current.Bg.G, _current.Bg.B))) g.FillRectangle(bg, r);
        var fg = Color.FromArgb(_current.Fg.R, _current.Fg.G, _current.Fg.B);
        using var font = Theme.MonoFont(10f);
        TextRenderer.DrawText(g, "user@web01:~$ ls -l\r\ndrwxr-xr-x 2 user user 4096 logs", font, Rectangle.Inflate(r, -8, -6), fg, TextFormatFlags.Left | TextFormatFlags.Top);
        TextRenderer.DrawText(g, $"文字 {_current.Fg}  背景 {_current.Bg}", Theme.UiFont(8f), Rectangle.Inflate(r, -6, -4), fg,
            TextFormatFlags.Right | TextFormatFlags.Bottom);
    }

    private static Label Caption(string text) =>
        new() { Text = text, Dock = DockStyle.Top, AutoSize = true, ForeColor = Theme.SubText, Padding = new Padding(0, 8, 0, 2) };

    private static Button SmallButton(string text, EventHandler click)
    {
        var b = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 0, 6, 0) };
        b.Click += click;
        return b;
    }
}
