using System.Drawing.Drawing2D;

namespace Ttmux.Ui;

/// <summary>タブの見出し 1 つ分。</summary>
internal sealed class TabHeader
{
    public TabHeader(string title, Color color)
    {
        Title = title;
        Color = color;
    }

    public string Title { get; set; }
    public Color Color { get; set; }
    public object? Tag { get; set; }

    /// <summary>このタブに view に出しているペインがあるか。名前の前に小さな印を出す。</summary>
    public bool HasViewPane { get; set; }
}

/// <summary>自前で描くタブ列。並べ替えなどを自由にできるよう TabControl は使わない。</summary>
internal sealed class TabBar : Control
{
    private readonly List<TabHeader> _items = new();
    private readonly List<Rectangle> _rects = new();
    private readonly List<Rectangle> _closeRects = new();
    private int _selected = -1;
    private int _hot = -1;
    private int _dragFrom = -1;
    private Point _dragStart;
    private bool _dragging;
    private int _dropTarget = -1;

    public TabBar()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = 32;
        Font = Theme.UiFont(9.5f);
        BackColor = Theme.Back;
    }

    public event EventHandler? SelectedIndexChanged;

    /// <summary>タブをドラッグで動かした(元の位置, 新しい位置)。</summary>
    public event Action<int, int>? TabMoveRequested;

    /// <summary>タブの × か中クリックで閉じようとした。</summary>
    public event Action<int>? TabCloseRequested;

    /// <summary>タブをダブルクリックした(名前の変更)。</summary>
    public event Action<int>? TabRenameRequested;

    /// <summary>タブを右クリックした(タブの位置, 画面上の点)。</summary>
    public event Action<int, Point>? TabContextRequested;

    /// <summary>タブの無い所をダブルクリックした。</summary>
    public event EventHandler? EmptyAreaDoubleClicked;

    public IReadOnlyList<TabHeader> Items => _items;

    public int SelectedIndex
    {
        get => _selected;
        set
        {
            var v = _items.Count == 0 ? -1 : Math.Clamp(value, 0, _items.Count - 1);
            if (v == _selected) return;
            _selected = v;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Add(TabHeader item)
    {
        _items.Add(item);
        Invalidate();
    }

    public void Insert(int index, TabHeader item)
    {
        _items.Insert(index, item);
        if (_selected >= index) _selected++;
        Invalidate();
    }

    public void RemoveAt(int index)
    {
        _items.RemoveAt(index);
        if (_items.Count == 0) _selected = -1;
        else if (_selected >= _items.Count || _selected > index) _selected = Math.Max(0, _selected - 1);
        Invalidate();
        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>見出しの位置を入れ替える。選択中のタブは選択されたまま。</summary>
    public void MoveTab(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= _items.Count || to >= _items.Count) return;
        var current = _selected >= 0 ? _items[_selected] : null;
        var item = _items[from];
        _items.RemoveAt(from);
        _items.Insert(to, item);
        if (current != null) _selected = _items.IndexOf(current);
        Invalidate();
    }


    /// <summary>画面上の点がどのタブの上かを返す。無ければ -1。</summary>
    public int HitTest(Point p)
    {
        for (var i = 0; i < _rects.Count; i++)
            if (_rects[i].Contains(p)) return i;
        return -1;
    }

    public Rectangle GetTabRect(int index) => index >= 0 && index < _rects.Count ? _rects[index] : Rectangle.Empty;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var i = HitTest(e.Location);
        if (i < 0) return;
        if (e.Button == MouseButtons.Middle)
        {
            TabCloseRequested?.Invoke(i);
            return;
        }
        if (e.Button == MouseButtons.Left && i < _closeRects.Count && _closeRects[i].Contains(e.Location))
        {
            TabCloseRequested?.Invoke(i);
            return;
        }
        if (e.Button is MouseButtons.Left or MouseButtons.Right) SelectedIndex = i;
        if (e.Button == MouseButtons.Left)
        {
            _dragFrom = i;
            _dragStart = e.Location;
            _dragging = false;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right)
        {
            var i = HitTest(e.Location);
            if (i >= 0) TabContextRequested?.Invoke(i, PointToScreen(e.Location));
        }
        if (_dragging && _dropTarget >= 0 && _dropTarget != _dragFrom)
            TabMoveRequested?.Invoke(_dragFrom, _dropTarget);
        _dragFrom = -1;
        _dragging = false;
        _dropTarget = -1;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button != MouseButtons.Left) return;
        var i = HitTest(e.Location);
        if (i >= 0) TabRenameRequested?.Invoke(i);
        else EmptyAreaDoubleClicked?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var i = HitTest(e.Location);
        if (_dragFrom >= 0 && e.Button == MouseButtons.Left)
        {
            var d = SystemInformation.DragSize;
            if (!_dragging && (Math.Abs(e.X - _dragStart.X) > d.Width || Math.Abs(e.Y - _dragStart.Y) > d.Height))
            {
                _dragging = true;
                Cursor = Cursors.SizeWE;
            }
            if (_dragging && i != _dropTarget)
            {
                _dropTarget = i;
                Invalidate();
            }
        }
        if (i != _hot)
        {
            _hot = i;
            Invalidate();
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        _rects.Clear();
        _closeRects.Clear();
        var x = 6;
        var closeSize = LogicalToDeviceUnits(14);
        for (var i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            var label = $"{i + 1}  {it.Title}";
            var size = TextRenderer.MeasureText(g, label, Font);
            var r = new Rectangle(x, 4, size.Width + 28 + closeSize, Height - 4);
            _rects.Add(r);
            var selected = i == _selected;
            using (var back = new SolidBrush(selected ? Theme.Panel : (i == _hot ? Color.FromArgb(0xEA, 0xEC, 0xF0) : BackColor)))
                g.FillRectangle(back, r);
            if (selected)
            {
                using var pen = new Pen(Theme.Line);
                g.DrawLine(pen, r.Left, r.Top, r.Left, r.Bottom);
                g.DrawLine(pen, r.Right, r.Top, r.Right, r.Bottom);
            }
            using (var bar = new SolidBrush(it.Color))
                g.FillRectangle(bar, r.Left, r.Top, r.Width, selected ? 3 : 2);
            if (it.HasViewPane)
            {
                var d = LogicalToDeviceUnits(6);
                using var dot = new SolidBrush(Color.FromArgb(0x23, 0x87, 0x5A));
                g.FillEllipse(dot, r.Left + 4, r.Top + (r.Height - d) / 2, d, d);
            }
            var tr = new Rectangle(r.Left + 12, r.Top, r.Width - 16 - closeSize, r.Height);
            TextRenderer.DrawText(g, label, Font, tr, selected ? Theme.Text : Theme.SubText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
            var cr = new Rectangle(r.Right - closeSize - 6, r.Top + (r.Height - closeSize) / 2, closeSize, closeSize);
            _closeRects.Add(cr);
            if (selected || i == _hot)
                TextRenderer.DrawText(g, "×", Font, cr, Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (_dragging && i == _dropTarget && i != _dragFrom)
            {
                using var mark = new SolidBrush(Theme.Accent);
                var left = _dropTarget < _dragFrom;
                g.FillRectangle(mark, left ? r.Left - 2 : r.Right - 1, r.Top, 3, r.Height);
            }
            x = r.Right + 2;
        }
        using var linePen = new Pen(Theme.Line);
        g.DrawLine(linePen, 0, Height - 1, Width, Height - 1);
    }
}
