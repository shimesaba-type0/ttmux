using Ttmux.Native;
using Ttmux.Ui;

namespace Ttmux.Panes;

/// <summary>
/// 埋め込んだ Tera Term のメニューバーを、ペインの中に描き直したもの。
/// 子ウィンドウにするとメニューバーは出せないので、取っておいたメニューの上の段をここに並べ、押されたらその下の段をポップアップで出す。
/// 選ばれた項目は、その Tera Term に WM_COMMAND で送る。
/// </summary>
internal sealed class PaneMenuBar : Control
{
    public const int BarHeight = 20;
    private readonly WindowHost _host;
    private readonly List<(string Text, Rectangle Bounds)> _items = new();
    private int _hot = -1;
    private int _open = -1;
    private IntPtr _builtFrom;
    private int _builtCount = -1;

    public PaneMenuBar(WindowHost host)
    {
        _host = host;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Font = Theme.UiFont(8.5f);
        BackColor = Color.FromArgb(0xF0, 0xF1, 0xF3);
        Cursor = Cursors.Default;
    }

    /// <summary>メニューが選ばれたあと(端末へフォーカスを戻すため)。</summary>
    public event EventHandler? CommandSent;

    /// <summary>出せるメニューがあるか。</summary>
    public bool HasMenu => _host.HasChild && _host.Menu != IntPtr.Zero && Win32.IsMenu(_host.Menu);

    /// <summary>Tera Term がメニューの上の段を変えていたら、並べ直す。</summary>
    public void Rebuild()
    {
        var menu = HasMenu ? _host.Menu : IntPtr.Zero;
        var count = menu == IntPtr.Zero ? 0 : Win32.GetMenuItemCount(menu);
        if (menu == _builtFrom && count == _builtCount && _items.Count > 0) return;
        _builtFrom = menu;
        _builtCount = count;
        _items.Clear();
        var x = LogicalToDeviceUnits(4);
        var pad = LogicalToDeviceUnits(8);
        for (var i = 0; i < count; i++)
        {
            var text = Win32.MenuText(menu, i);
            var w = TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.HidePrefix | TextFormatFlags.NoPadding).Width + pad * 2;
            _items.Add((text, new Rectangle(x, 0, w, Height)));
            x += w;
        }
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        _builtCount = -1;
        Rebuild();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        using (var line = new Pen(Theme.Line))
            g.DrawLine(line, 0, Height - 1, Width, Height - 1);
        for (var i = 0; i < _items.Count; i++)
        {
            var (text, r) = _items[i];
            r.Height = Height - 1;
            if (i == _open || i == _hot)
            {
                using var b = new SolidBrush(i == _open ? Color.FromArgb(0xCC, 0xE0, 0xF7) : Color.FromArgb(0xE2, 0xEC, 0xF8));
                g.FillRectangle(b, r);
            }
            TextRenderer.DrawText(g, text, Font, r, Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.HidePrefix | TextFormatFlags.SingleLine);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var i = HitTest(e.Location);
        if (i != _hot)
        {
            _hot = i;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = -1;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Rebuild();
        var i = HitTest(e.Location);
        if (i >= 0) BeginInvoke(() => OpenMenu(i));
    }

    private int HitTest(Point p)
    {
        for (var i = 0; i < _items.Count; i++)
            if (_items[i].Bounds.Contains(p.X, 1)) return i;
        return -1;
    }

    /// <summary>上の段の index 番目を開く。</summary>
    private void OpenMenu(int index)
    {
        if (!HasMenu || index < 0 || index >= _items.Count) return;
        var sub = Win32.GetSubMenu(_host.Menu, index);
        if (sub == IntPtr.Zero)
        {
            // 下の段の無い項目は、そのままコマンドとして送る
            var direct = Win32.GetMenuItemID(_host.Menu, index);
            if (direct != 0 && direct != uint.MaxValue) Send(direct);
            return;
        }
        // 開く前に Tera Term に知らせて、チェックや使える / 使えないを今の状態にしてもらう
        Win32.SendMessageTimeout(_host.Child, Win32.WM_INITMENUPOPUP, sub, new IntPtr(index),
            Win32.SMTO_ABORTIFHUNG, 500, out _);
        _open = index;
        Invalidate();
        Update();
        var r = _items[index].Bounds;
        var at = PointToScreen(new Point(r.Left, Height));
        var id = Win32.TrackPopupMenuEx(sub, Win32.TPM_RETURNCMD | Win32.TPM_NONOTIFY | Win32.TPM_LEFTBUTTON,
            at.X, at.Y, Handle, IntPtr.Zero);
        _open = -1;
        Invalidate();
        if (id != 0) Send((uint)id);
    }

    private void Send(uint id)
    {
        Win32.FocusForeignWindow(_host.Child);
        Win32.PostMessage(_host.Child, Win32.WM_COMMAND, new IntPtr(id), IntPtr.Zero);
        CommandSent?.Invoke(this, EventArgs.Empty);
    }
}
