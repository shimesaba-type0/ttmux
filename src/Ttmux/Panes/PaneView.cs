using System.Diagnostics;
using Ttmux.Ui;

namespace Ttmux.Panes;

/// <summary>ペイン 1 つ分。上に見出し(番号・名前)、下に Tera Term の入れ物。</summary>
internal sealed class PaneView : Control
{
    private const int HeaderHeight = 22;
    private readonly WindowHost _host = new();
    private readonly PaneMenuBar _menuBar;
    private bool _showMenuBar = true;
    private readonly Label _message = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Color.Gainsboro,
        BackColor = Color.FromArgb(0x1E, 0x22, 0x27),
    };
    private bool _focused;
    private bool _flashOn;
    private System.Windows.Forms.Timer? _flashTimer;
    private int _number;

    public PaneView(string name)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        PaneName = name;
        Font = Theme.UiFont(9f);
        BackColor = Theme.Panel;
        _menuBar = new PaneMenuBar(_host) { Visible = false };
        Controls.Add(_host);
        Controls.Add(_menuBar);
        Controls.Add(_message);
        _menuBar.MouseDown += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
        _message.Visible = false;
        _host.MouseDown += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
        _message.MouseDown += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
        _message.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right) ContextRequested?.Invoke(this, _message.PointToScreen(e.Location));
        };
    }

    /// <summary>ペインがクリックされたなど、選ばれたとき。</summary>
    public event EventHandler? Activated;

    /// <summary>見出しが右クリックされたとき(画面上の点)。</summary>
    public event Action<PaneView, Point>? ContextRequested;

    /// <summary>中の Tera Term が終了したとき。</summary>
    public event EventHandler? Exited;

    public string PaneName { get; set; }

    /// <summary>見出しの色(グループ色)。</summary>
    public Color HeaderColor { get; set; } = Theme.Neutral;

    /// <summary>Tera Term の文字色と背景色(分かっていれば)。</summary>
    public Ttmux.Core.TeraTerm.ColorPair? TermColors { get; set; }

    /// <summary>このペインを開いたマクロ(あれば)。</summary>
    public string? MacroPath { get; set; }

    public Process? Process { get; private set; }

    public WindowHost Host => _host;

    /// <summary>Tera Term のメニューバーをペインの中に出すか。</summary>
    public bool ShowMenuBar
    {
        get => _showMenuBar;
        set
        {
            _showMenuBar = value;
            LayoutChildren();
        }
    }

    public int Number
    {
        get => _number;
        set { _number = value; Invalidate(); }
    }

    public bool IsFocusedPane
    {
        get => _focused;
        set { _focused = value; Invalidate(); }
    }

    /// <summary>見出しを数回光らせて、どこにあるかを知らせる。</summary>
    public void Flash()
    {
        _flashTimer?.Dispose();
        var count = 0;
        _flashTimer = new System.Windows.Forms.Timer { Interval = 220 };
        _flashTimer.Tick += (_, _) =>
        {
            _flashOn = !_flashOn;
            Invalidate();
            if (++count >= 8)
            {
                _flashOn = false;
                _flashTimer?.Dispose();
                _flashTimer = null;
                Invalidate();
            }
        };
        _flashTimer.Start();
    }

    public void ShowMessage(string text)
    {
        _message.Text = text;
        _message.Visible = true;
        _message.BringToFront();
    }

    public void HideMessage() => _message.Visible = false;

    /// <summary>起動した Tera Term を見張り、ウィンドウが出たら入れる。</summary>
    public async Task AttachProcessAsync(Process process)
    {
        Process = process;
        process.Exited += (_, _) =>
        {
            if (IsHandleCreated) BeginInvoke(() => Exited?.Invoke(this, EventArgs.Empty));
        };
        ShowMessage($"{PaneName} を開いています…");
        var hwnd = await TeraTermLauncher.WaitForWindowAsync(process, TimeSpan.FromSeconds(20));
        if (hwnd == IntPtr.Zero)
        {
            if (process.HasExited) return;
            ShowMessage("Tera Term のウィンドウが見つかりませんでした。\r\nTera Term 側でダイアログが出ていないか確認してください。");
            return;
        }
        HideMessage();
        _host.Attach(hwnd);
        LayoutChildren();
        _menuBar.Rebuild();
    }

    public void FocusTerminal() => _host.FocusChild();

    protected override void Dispose(bool disposing)
    {
        if (disposing) _flashTimer?.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChildren();
    }

    private void LayoutChildren()
    {
        var hh = LogicalToDeviceUnits(HeaderHeight);
        var border = _focused ? 2 : 1;
        var inner = Math.Max(1, Width - border * 2);
        var bar = _showMenuBar && _menuBar.HasMenu ? LogicalToDeviceUnits(PaneMenuBar.BarHeight) : 0;
        if (bar > 0)
        {
            var mb = new Rectangle(border, hh, inner, bar);
            if (_menuBar.Bounds != mb) _menuBar.Bounds = mb;
        }
        if (_menuBar.Visible != bar > 0) _menuBar.Visible = bar > 0;
        var r = new Rectangle(border, hh + bar, inner, Math.Max(1, Height - hh - bar - border));
        if (_host.Bounds != r) _host.Bounds = r;
        _message.Bounds = new Rectangle(border, hh, inner, Math.Max(1, Height - hh - border));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Activated?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right) ContextRequested?.Invoke(this, PointToScreen(e.Location));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var hh = LogicalToDeviceUnits(HeaderHeight);
        g.Clear(_flashOn ? Theme.Prefix : _focused ? Theme.Accent : Theme.Line);
        using (var head = new SolidBrush(_flashOn ? Theme.Prefix : _focused ? Theme.Panel : Theme.Back))
            g.FillRectangle(head, 0, 0, Width, hh);
        using (var bar = new SolidBrush(HeaderColor))
            g.FillRectangle(bar, 0, 0, LogicalToDeviceUnits(4), hh);
        var label = $"#{_number}  {PaneName}";
        using var bold = new Font(Font, _focused ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(g, label, bold, new Rectangle(LogicalToDeviceUnits(10), 0, Width - LogicalToDeviceUnits(14), hh),
            _focused ? Theme.Text : Theme.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        LayoutChildren();
    }
}
