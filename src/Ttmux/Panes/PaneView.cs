using System.Diagnostics;
using Ttmux.Core.Layout;
using Ttmux.Ui;

namespace Ttmux.Panes;

/// <summary>ペイン 1 つ分。上に見出し(番号・名前)、下に Tera Term の入れ物。</summary>
internal sealed class PaneView : Control
{
    private const int HeaderHeight = 22;
    /// <summary>浮かせたときの、つかんで大きさを変えられる縁の太さ。</summary>
    private const int FloatGripWidth = 5;
    public const int MinFloatWidth = 200;
    public const int MinFloatHeight = 120;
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
    private bool _floating;
    private FloatGrip _dragGrip;
    private Point _dragStartScreen;
    private Box _dragStartBox;
    private bool _inView;
    private Rectangle _viewButton;

    /// <summary>view に出しているペインの印の色。</summary>
    public static readonly Color ViewColor = Color.FromArgb(0x23, 0x87, 0x5A);

    /// <summary>view からの入力を許しているペインの色。見るだけのときと見分けるため橙にする。</summary>
    public static readonly Color ViewInputColor = Color.FromArgb(0xC2, 0x61, 0x12);
    private bool _viewInput;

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
        _host.ChildClicked += (_, _) => TerminalClicked?.Invoke(this, EventArgs.Empty);
        _message.MouseDown += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
        _message.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right) ContextRequested?.Invoke(this, _message.PointToScreen(e.Location));
        };
    }

    /// <summary>ペインがクリックされたなど、選ばれたとき。</summary>
    public event EventHandler? Activated;

    /// <summary>中の Tera Term(端末の面)がクリックされたとき。</summary>
    public event EventHandler? TerminalClicked;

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

    /// <summary>タイルから外して浮かせているか。浮かせていると、見出しで動かし、縁で大きさを変えられる。</summary>
    public bool IsFloating
    {
        get => _floating;
        set
        {
            if (_floating == value) return;
            _floating = value;
            if (!value) EndFloatDrag();
            LayoutChildren();
            Invalidate();
        }
    }

    /// <summary>浮かせているときの位置と大きさ(親の座標)。最大化から戻すときなどに使う。</summary>
    public Rectangle FloatBounds { get; set; }

    /// <summary>浮かせたペインどうしの前後。大きいほど前。</summary>
    public long FloatOrder { get; set; }

    /// <summary>view からの入力を許しているか。許していると見出しに「入力可」が出て、ボタンと枠が橙になる。</summary>
    public bool ViewInputAllowed
    {
        get => _viewInput;
        set
        {
            if (_viewInput == value) return;
            _viewInput = value;
            Invalidate();
        }
    }

    /// <summary>view に出しているか。出していると見出しのボタンと枠が緑になる。</summary>
    public bool IsInView
    {
        get => _inView;
        set
        {
            if (_inView == value) return;
            _inView = value;
            Invalidate();
        }
    }

    /// <summary>見出しの「view」ボタンが押されたとき。</summary>
    public event EventHandler? ViewToggleRequested;

    /// <summary>浮かせたペインを動かした・大きさを変えたあと。</summary>
    public event EventHandler? FloatMoved;

    public int Number
    {
        get => _number;
        set { _number = value; Invalidate(); }
    }

    public bool IsFocusedPane
    {
        get => _focused;
        set
        {
            if (_focused == value) return;
            _focused = value;
            Invalidate();
        }
    }

    /// <summary>選択中(キー入力先)のペインの枠と見出しの色。</summary>
    public Color ActiveColor
    {
        get => _activeColor;
        set { _activeColor = value; Invalidate(); }
    }

    private Color _activeColor = Theme.Accent;

    /// <summary>選択中のペインの枠の太さ(論理ピクセル)。選んでいないペインは 1。</summary>
    public int ActiveBorderWidth
    {
        get => _activeBorder;
        set
        {
            _activeBorder = Math.Max(1, value);
            LayoutChildren();
            Invalidate();
        }
    }

    private int _activeBorder = 4;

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
        var border = Border;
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

    /// <summary>枠の太さ。浮かせているときは、つかみやすいように太くする。</summary>
    private int Border
    {
        get
        {
            // 選択中かどうかで太さを変えると、切り替えるたびに Tera Term の大きさ(行と桁)が変わってしまう。
            // どのペインも選択中の太さぶん空けておき、選んでいないペインは外側 1 ピクセルだけ線を引く
            var width = LogicalToDeviceUnits(_activeBorder);
            return _floating ? Math.Max(LogicalToDeviceUnits(FloatGripWidth), width) : width;
        }
    }

    private FloatGrip HitFloat(Point p) => _floating
        ? FloatGeometry.HitTest(Width, Height, p.X, p.Y, LogicalToDeviceUnits(FloatGripWidth), LogicalToDeviceUnits(HeaderHeight))
        : FloatGrip.None;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Activated?.Invoke(this, EventArgs.Empty);
        if (e.Button != MouseButtons.Left || Parent == null) return;
        if (_viewButton.Contains(e.Location)) return;
        var grip = HitFloat(e.Location);
        if (grip == FloatGrip.None) return;
        _dragGrip = grip;
        _dragStartScreen = Cursor.Position;
        _dragStartBox = new Box(Left, Top, Width, Height);
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragGrip != FloatGrip.None && Parent != null)
        {
            var now = Cursor.Position;
            var area = Parent.ClientRectangle;
            var b = FloatGeometry.Drag(_dragStartBox, _dragGrip, now.X - _dragStartScreen.X, now.Y - _dragStartScreen.Y,
                new Box(area.X, area.Y, area.Width, area.Height), LogicalToDeviceUnits(MinFloatWidth), LogicalToDeviceUnits(MinFloatHeight));
            var r = new Rectangle(b.X, b.Y, b.Width, b.Height);
            if (Bounds != r) Bounds = r;
            return;
        }
        Cursor = _viewButton.Contains(e.Location) ? Cursors.Hand : CursorFor(HitFloat(e.Location));
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragGrip != FloatGrip.None)
        {
            EndFloatDrag();
            return;
        }
        if (e.Button == MouseButtons.Left && _viewButton.Contains(e.Location))
        {
            ViewToggleRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (e.Button == MouseButtons.Right) ContextRequested?.Invoke(this, PointToScreen(e.Location));
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        EndFloatDrag();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dragGrip == FloatGrip.None) Cursor = Cursors.Default;
    }

    private void EndFloatDrag()
    {
        if (_dragGrip == FloatGrip.None) return;
        _dragGrip = FloatGrip.None;
        Capture = false;
        if (_floating) FloatBounds = Bounds;
        FloatMoved?.Invoke(this, EventArgs.Empty);
    }

    private static Cursor CursorFor(FloatGrip g) => g switch
    {
        FloatGrip.Move => Cursors.SizeAll,
        FloatGrip.Left or FloatGrip.Right => Cursors.SizeWE,
        FloatGrip.Top or FloatGrip.Bottom => Cursors.SizeNS,
        FloatGrip.Left | FloatGrip.Top or FloatGrip.Right | FloatGrip.Bottom => Cursors.SizeNWSE,
        FloatGrip.Right | FloatGrip.Top or FloatGrip.Left | FloatGrip.Bottom => Cursors.SizeNESW,
        _ => Cursors.Default,
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var hh = LogicalToDeviceUnits(HeaderHeight);
        // 選択中のペインは、太い枠と見出しを選択中の色で塗って、ひと目で分かるようにする
        if (_flashOn || _focused || _inView)
            g.Clear(_flashOn ? Theme.Prefix : _focused ? _activeColor : _viewInput ? ViewInputColor : ViewColor);
        else
        {
            g.Clear(Theme.Back);
            using var line = new Pen(Theme.Line);
            g.DrawRectangle(line, 0, 0, Width - 1, Height - 1);
        }
        var headBack = _flashOn ? Theme.Prefix : _focused ? _activeColor : Theme.Back;
        var headText = _focused || _flashOn ? (IsLight(headBack) ? Theme.Text : Color.White) : Theme.SubText;
        using (var head = new SolidBrush(headBack))
            g.FillRectangle(head, 0, 0, Width, hh);
        using (var bar = new SolidBrush(HeaderColor))
            g.FillRectangle(bar, 0, 0, LogicalToDeviceUnits(4), hh);
        // 見出しの右端に「view」ボタン。押すと view に出す / 外す。
        var buttonText = _inView ? (_viewInput ? "● view 表示中・view 入力可" : "● view に表示中") : "view へ";
        var bw = TextRenderer.MeasureText(g, buttonText, Font).Width + LogicalToDeviceUnits(12);
        var pad = LogicalToDeviceUnits(3);
        _viewButton = new Rectangle(Width - bw - LogicalToDeviceUnits(6), pad, bw, hh - pad * 2);
        using (var vb = new SolidBrush(_inView ? (_viewInput ? ViewInputColor : ViewColor) : Theme.Panel))
            g.FillRectangle(vb, _viewButton);
        if (!_inView)
        {
            using var vp = new Pen(Theme.Line);
            g.DrawRectangle(vp, _viewButton.X, _viewButton.Y, _viewButton.Width - 1, _viewButton.Height - 1);
        }
        TextRenderer.DrawText(g, buttonText, Font, _viewButton, _inView ? Color.White : Theme.SubText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var label = (_focused ? "▶ " : "") + (_floating ? $"#{_number}  {PaneName}   ・浮かせ中" : $"#{_number}  {PaneName}");
        using var bold = new Font(Font, _focused ? FontStyle.Bold : FontStyle.Regular);
        TextRenderer.DrawText(g, label, bold, new Rectangle(LogicalToDeviceUnits(10), 0, Math.Max(1, _viewButton.Left - LogicalToDeviceUnits(14)), hh),
            headText, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        LayoutChildren();
    }

    private static bool IsLight(Color c) => (c.R * 299 + c.G * 587 + c.B * 114) / 1000 >= 140;
}
