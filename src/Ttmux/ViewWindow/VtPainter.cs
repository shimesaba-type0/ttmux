using System.Drawing.Imaging;
using Ttmux.Core.Terminal;
using Ttmux.Core.View;

namespace Ttmux.ViewWindow;

/// <summary>
/// 文字の流れ(vt/1)で届いたペインの画面を、等幅の升目で絵にする。
/// 画面が変わったときと、升目の大きさが変わったときだけ描き直す。
/// </summary>
internal sealed class VtPainter : IDisposable
{
    private const string FontName = "MS Gothic";
    private readonly Dictionary<string, (ViewTerminal Terminal, long Version, Size Cell, Bitmap Image)> _cache = new();
    private readonly Dictionary<(int Height, bool Bold), Font> _fonts = new();

    /// <summary>この広さに収まる升目の大きさ(幅は高さの半分)。</summary>
    public static Size CellFor(VtScreen screen, Size area)
    {
        var h = Math.Min(area.Height / Math.Max(1, screen.Rows), area.Width * 2 / Math.Max(1, screen.Cols));
        h = Math.Max(2, h);
        return new Size(Math.Max(1, h / 2), h);
    }

    /// <summary>ペインの画面の絵。返した絵は次に呼ぶまで使える(破棄しないこと)。</summary>
    public Bitmap Render(string pane, ViewTerminal terminal, Size cell)
    {
        var screen = terminal.Screen;
        if (_cache.TryGetValue(pane, out var c) && ReferenceEquals(c.Terminal, terminal) && c.Version == screen.Version && c.Cell == cell)
            return c.Image;
        if (c.Image != null) c.Image.Dispose();
        var image = Draw(screen, cell);
        _cache[pane] = (terminal, screen.Version, cell, image);
        return image;
    }

    public void Forget(string pane)
    {
        if (_cache.Remove(pane, out var c)) c.Image.Dispose();
    }

    public void Clear()
    {
        foreach (var c in _cache.Values) c.Image.Dispose();
        _cache.Clear();
    }

    public void Dispose()
    {
        Clear();
        foreach (var f in _fonts.Values) f.Dispose();
        _fonts.Clear();
    }

    private Bitmap Draw(VtScreen screen, Size cell)
    {
        var bmp = new Bitmap(screen.Cols * cell.Width, screen.Rows * cell.Height, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bmp);
        var defaultBg = ToColor(VtPalette.DefaultBackground);
        g.Clear(defaultBg);
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping;
        for (var y = 0; y < screen.Rows; y++)
        {
            for (var x = 0; x < screen.Cols; x++)
            {
                var cellData = screen[x, y];
                if (cellData.Width == 0) continue;
                var width = Math.Min(cellData.Width, screen.Cols - x) * cell.Width;
                var r = new Rectangle(x * cell.Width, y * cell.Height, width, cell.Height);
                var (fg, bg) = VtPalette.Resolve(cellData.Attr);
                if (bg != VtPalette.DefaultBackground)
                    using (var b = new SolidBrush(ToColor(bg))) g.FillRectangle(b, r);
                var style = cellData.Attr.Style;
                var fore = ToColor(fg);
                if (!string.IsNullOrWhiteSpace(cellData.Text) && !style.HasFlag(VtStyle.Hidden))
                    TextRenderer.DrawText(g, cellData.Text, FontOf(cell.Height, style.HasFlag(VtStyle.Bold)), r, fore, ToColor(bg), flags);
                if (style.HasFlag(VtStyle.Underline))
                    using (var p = new Pen(fore)) g.DrawLine(p, r.Left, r.Bottom - 1, r.Right - 1, r.Bottom - 1);
                if (style.HasFlag(VtStyle.Strike))
                    using (var p = new Pen(fore)) g.DrawLine(p, r.Left, r.Top + r.Height / 2, r.Right - 1, r.Top + r.Height / 2);
            }
        }
        if (screen.CursorVisible && screen.CursorX < screen.Cols && screen.CursorY < screen.Rows)
        {
            var w = screen[screen.CursorX, screen.CursorY].Width == 2 ? 2 : 1;
            var r = new Rectangle(screen.CursorX * cell.Width, screen.CursorY * cell.Height, w * cell.Width - 1, cell.Height - 1);
            using var p = new Pen(ToColor(VtPalette.DefaultForeground));
            g.DrawRectangle(p, r);
        }
        return bmp;
    }

    private Font FontOf(int cellHeight, bool bold)
    {
        if (_fonts.TryGetValue((cellHeight, bold), out var f)) return f;
        f = new Font(FontName, Math.Max(1f, cellHeight * 0.85f), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        _fonts[(cellHeight, bold)] = f;
        return f;
    }

    private static Color ToColor(int rgb) => Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
}
