using Ttmux.Core.Layout;
using Ttmux.Core.View;
using Ttmux.Ui;

namespace Ttmux.ViewWindow;

/// <summary>view ウィンドウの中身。受け取ったペインの画面を並べて描く。</summary>
internal sealed class ViewCanvas : Control
{
    private const int HeaderHeight = 24;
    private const int Gap = 6;
    private static readonly Color Back = Color.FromArgb(0x15, 0x18, 0x1C);
    private static readonly Color Head = Color.FromArgb(0x23, 0x27, 0x2E);
    private static readonly Color Body = Color.FromArgb(0x0E, 0x10, 0x13);
    private static readonly Color Ink = Color.FromArgb(0xE6, 0xE8, 0xEB);
    private static readonly Color SubInk = Color.FromArgb(0x9A, 0xA3, 0xAD);
    private static readonly Color InputColor = Color.FromArgb(0x2E, 0xB8, 0x72);
    private readonly Dictionary<string, Bitmap> _frames = new();
    private readonly Dictionary<string, Rectangle> _boxes = new();
    private readonly VtPainter _vt = new();

    public ViewCanvas()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        BackColor = Back;
        Font = Theme.UiFont(9f);
    }

    public ViewState? State { get; set; }

    public ViewLayoutKind LayoutKind { get; set; } = ViewLayoutKind.Auto;

    /// <summary>真ん中に出す知らせ(つないでいる、切れた など)。空なら出さない。</summary>
    public string Notice { get; set; } = "";

    /// <summary>打ったキーを届けるペイン。本体が入力を許したペインをクリックすると選ばれる。</summary>
    public string? Target { get; private set; }

    /// <summary>選んだペインに届ける文字。</summary>
    public event Action<string, string>? InputText;

    /// <summary>選んだペインに届けるキー(Enter、Up、Ctrl+C など)。</summary>
    public event Action<string, string>? InputKey;

    /// <summary>入力の許可が取り消されたペインなら、選択を外す。</summary>
    public void RefreshTarget()
    {
        if (Target != null && State?.Find(Target) is not { InputAllowed: true }) Target = null;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        var hit = _boxes.FirstOrDefault(b => b.Value.Contains(e.Location)).Key;
        Target = hit != null && State?.Find(hit) is { InputAllowed: true } ? hit : null;
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        Target != null || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Target == null) return;
        var name = ViewInputKeys.NameOf((int)e.KeyCode, e.Control, e.Alt);
        if (name == null) return;
        e.Handled = true;
        e.SuppressKeyPress = true;
        InputKey?.Invoke(Target, name);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (Target == null || !ViewInputKeys.IsTextChar(e.KeyChar)) return;
        e.Handled = true;
        InputText?.Invoke(Target, e.KeyChar.ToString());
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    public void SetFrame(string pane, Bitmap bitmap)
    {
        if (_frames.Remove(pane, out var old)) old.Dispose();
        _frames[pane] = bitmap;
        Invalidate();
    }

    public void RemoveFrame(string pane)
    {
        if (_frames.Remove(pane, out var old)) old.Dispose();
        _vt.Forget(pane);
        Invalidate();
    }

    public void ClearFrames()
    {
        foreach (var b in _frames.Values) b.Dispose();
        _frames.Clear();
        _vt.Clear();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ClearFrames();
            _vt.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Back);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        var panes = State?.Panes ?? Array.Empty<ViewPaneInfo>();
        var gap = LogicalToDeviceUnits(Gap);
        var area = new Rectangle(gap, gap, Math.Max(1, Width - gap * 2), Math.Max(1, Height - gap * 2));
        var spot = State?.Spotlight == null ? -1 : panes.ToList().FindIndex(p => p.Id == State.Spotlight);
        var boxes = ViewLayout.Compute(LayoutKind, panes.Count, area.Width, area.Height, gap, spot);
        _boxes.Clear();
        for (var i = 0; i < panes.Count; i++)
        {
            var b = boxes[i];
            var r = new Rectangle(area.X + b.X, area.Y + b.Y, b.Width, b.Height);
            _boxes[panes[i].Id] = r;
            DrawPane(g, panes[i], r);
        }
        if (panes.Count == 0 && Notice.Length == 0)
            DrawCenter(g, "まだペインが届いていません。\r\nttmux でペインを view に送ると、ここに並びます。");
        if (Notice.Length > 0) DrawCenter(g, Notice);
        if (State?.Paused == true) DrawPausedBand(g);
    }

    private void DrawPane(Graphics g, ViewPaneInfo p, Rectangle r)
    {
        var hh = LogicalToDeviceUnits(HeaderHeight);
        using (var head = new SolidBrush(Head)) g.FillRectangle(head, r.X, r.Y, r.Width, hh);
        using (var bar = new SolidBrush(ParseColor(p.Color))) g.FillRectangle(bar, r.X, r.Y, LogicalToDeviceUnits(4), hh);
        var title = string.IsNullOrEmpty(p.Tab) ? p.Name : $"{p.Name}    {p.Tab}";
        if (p.IsVt) title += "    ・ログから文字で表示";
        var right = 0;
        if (p.InputAllowed)
        {
            var targeted = p.Id == Target && Focused;
            var mark = targeted ? "● ここに打ったキーが届きます" : "操作できます(クリックして打つ)";
            var mw = TextRenderer.MeasureText(g, mark, Font).Width + LogicalToDeviceUnits(12);
            right = mw + LogicalToDeviceUnits(6);
            var mr = new Rectangle(r.Right - right, r.Y + LogicalToDeviceUnits(3), mw, hh - LogicalToDeviceUnits(6));
            using (var mb = new SolidBrush(targeted ? InputColor : Head)) g.FillRectangle(mb, mr);
            using (var mp = new Pen(InputColor)) g.DrawRectangle(mp, mr.X, mr.Y, mr.Width - 1, mr.Height - 1);
            TextRenderer.DrawText(g, mark, Font, mr, targeted ? Color.Black : InputColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        TextRenderer.DrawText(g, title, Font, new Rectangle(r.X + LogicalToDeviceUnits(10), r.Y, Math.Max(1, r.Width - LogicalToDeviceUnits(14) - right), hh),
            Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var body = new Rectangle(r.X, r.Y + hh, r.Width, Math.Max(1, r.Height - hh));
        using (var bg = new SolidBrush(Body)) g.FillRectangle(bg, body);
        if (p.IsVt && p.Terminal is { } terminal)
        {
            var cell = VtPainter.CellFor(terminal.Screen, body.Size);
            var image = _vt.Render(p.Id, terminal, cell);
            g.DrawImageUnscaled(image, body.X + (body.Width - image.Width) / 2, body.Y + (body.Height - image.Height) / 2);
        }
        else if (!p.IsVt && _frames.TryGetValue(p.Id, out var bmp))
        {
            var fit = ViewLayout.Fit(bmp.Width, bmp.Height, new Box(body.X, body.Y, body.Width, body.Height));
            g.DrawImage(bmp, new Rectangle(fit.X, fit.Y, fit.Width, fit.Height));
        }
        else
        {
            TextRenderer.DrawText(g, "画面を待っています…", Font, body, SubInk, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (p.InputAllowed)
        {
            var w = LogicalToDeviceUnits(p.Id == Target && Focused ? 3 : 2);
            using var frame = new Pen(InputColor, w) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
            g.DrawRectangle(frame, r.X, r.Y, r.Width - 1, r.Height - 1);
        }
        else
        {
            using var line = new Pen(Color.FromArgb(0x33, 0x39, 0x41));
            g.DrawRectangle(line, r.X, r.Y, r.Width - 1, r.Height - 1);
        }
    }

    private void DrawCenter(Graphics g, string text)
    {
        using var big = Theme.UiFont(11f);
        var size = TextRenderer.MeasureText(text, big);
        var pad = LogicalToDeviceUnits(16);
        var box = new Rectangle((Width - size.Width) / 2 - pad, (Height - size.Height) / 2 - pad, size.Width + pad * 2, size.Height + pad * 2);
        using (var bg = new SolidBrush(Color.FromArgb(230, Head))) g.FillRectangle(bg, box);
        TextRenderer.DrawText(g, text, big, box, Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private void DrawPausedBand(Graphics g)
    {
        var h = LogicalToDeviceUnits(30);
        var r = new Rectangle(0, Height - h, Width, h);
        using (var bg = new SolidBrush(Color.FromArgb(235, 0x5A, 0x43, 0x0E))) g.FillRectangle(bg, r);
        TextRenderer.DrawText(g, "ttmux が一時停止しています。最後に届いた画面のまま止まっています。", Font, r, Color.FromArgb(0xF6, 0xE7, 0xB8),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private static Color ParseColor(string text)
    {
        if (text.Length == 7 && text[0] == '#' && int.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out var rgb))
            return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        return Theme.Neutral;
    }
}
