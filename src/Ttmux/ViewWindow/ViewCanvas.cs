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
    private readonly Dictionary<string, Bitmap> _frames = new();

    public ViewCanvas()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Back;
        Font = Theme.UiFont(9f);
    }

    public ViewState? State { get; set; }

    public ViewLayoutKind LayoutKind { get; set; } = ViewLayoutKind.Auto;

    /// <summary>真ん中に出す知らせ(つないでいる、切れた など)。空なら出さない。</summary>
    public string Notice { get; set; } = "";

    public void SetFrame(string pane, Bitmap bitmap)
    {
        if (_frames.Remove(pane, out var old)) old.Dispose();
        _frames[pane] = bitmap;
        Invalidate();
    }

    public void RemoveFrame(string pane)
    {
        if (_frames.Remove(pane, out var old)) old.Dispose();
        Invalidate();
    }

    public void ClearFrames()
    {
        foreach (var b in _frames.Values) b.Dispose();
        _frames.Clear();
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) ClearFrames();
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
        for (var i = 0; i < panes.Count; i++)
        {
            var b = boxes[i];
            DrawPane(g, panes[i], new Rectangle(area.X + b.X, area.Y + b.Y, b.Width, b.Height));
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
        TextRenderer.DrawText(g, title, Font, new Rectangle(r.X + LogicalToDeviceUnits(10), r.Y, r.Width - LogicalToDeviceUnits(14), hh),
            Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var body = new Rectangle(r.X, r.Y + hh, r.Width, Math.Max(1, r.Height - hh));
        using (var bg = new SolidBrush(Body)) g.FillRectangle(bg, body);
        if (_frames.TryGetValue(p.Id, out var bmp))
        {
            var fit = ViewLayout.Fit(bmp.Width, bmp.Height, new Box(body.X, body.Y, body.Width, body.Height));
            g.DrawImage(bmp, new Rectangle(fit.X, fit.Y, fit.Width, fit.Height));
        }
        else
        {
            TextRenderer.DrawText(g, "画面を待っています…", Font, body, SubInk, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        using var line = new Pen(Color.FromArgb(0x33, 0x39, 0x41));
        g.DrawRectangle(line, r.X, r.Y, r.Width - 1, r.Height - 1);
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
