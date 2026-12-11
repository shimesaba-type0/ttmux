using Ttmux.Core.Memo;
using Ttmux.Ui;

namespace Ttmux.Memo;

/// <summary>
/// 右端のミニマップ。全体の縮図に、今見ている範囲と、各行が何段目まで通ったかを出す。全段を通った行は濃く太く。
/// クリック(またはドラッグ)でその行へ移る。
/// </summary>
internal sealed class MiniMap : Control
{
    private FilterResult? _result;
    private int _lineCount;
    private IReadOnlyList<Color> _colors = Array.Empty<Color>();
    private int _viewFirst;
    private int _viewCount;

    public MiniMap()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Width = 72;
        Dock = DockStyle.Right;
        BackColor = Theme.Back;
        Cursor = Cursors.Hand;
    }

    /// <summary>行が選ばれたとき(元の行番号、0 から)。</summary>
    public event Action<int>? LineClicked;

    public void SetData(int lineCount, FilterResult? result, IReadOnlyList<Color> stageColors)
    {
        _lineCount = lineCount;
        _result = result;
        _colors = stageColors;
        Invalidate();
    }

    /// <summary>今見ている範囲(元の行番号)。</summary>
    public void SetView(int first, int count)
    {
        if (first == _viewFirst && count == _viewCount) return;
        _viewFirst = first;
        _viewCount = count;
        Invalidate();
    }

    private float RowHeight => _lineCount == 0 ? 0 : Math.Min(4f, (float)(Height - 4) / _lineCount);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        using (var line = new Pen(Theme.Line)) g.DrawLine(line, 0, 0, 0, Height);
        if (_lineCount == 0) return;
        var rh = RowHeight;
        var stages = _result?.ActiveStages ?? 0;
        if (_result != null && stages > 0)
        {
            for (var i = 0; i < _result.Lines.Count; i++)
            {
                var r = _result.Lines[i];
                if (r.Passed == 0) continue;
                var y = 2 + i * rh;
                var h = Math.Max(1f, rh);
                var w = (Width - 8) * r.Passed / (float)stages;
                var color = r.PassedAll ? Color.FromArgb(0x1F, 0x23, 0x28) : StageColor(r.Passed - 1);
                if (r.PassedAll) h = Math.Max(2f, rh);
                using var b = new SolidBrush(r.PassedAll ? color : Color.FromArgb(170, color));
                g.FillRectangle(b, 4, y, w, h);
            }
        }
        if (_viewCount > 0)
        {
            var y = 2 + _viewFirst * rh;
            var h = Math.Max(6f, _viewCount * rh);
            using var view = new SolidBrush(Color.FromArgb(40, Theme.Accent));
            using var pen = new Pen(Theme.Accent);
            g.FillRectangle(view, 1, y, Width - 2, h);
            g.DrawRectangle(pen, 1, y, Width - 3, h);
        }
    }

    /// <summary>何段目の色か。stage は 0 から。</summary>
    private Color StageColor(int stage)
    {
        if (_result == null || _colors.Count == 0) return Theme.Neutral;
        // 効いている段だけを数えた番号を、元の段の色に戻す
        var active = -1;
        for (var s = 0; s < _result.Errors.Count && s < _colors.Count; s++)
        {
            if (!IsActive(s)) continue;
            if (++active == stage) return _colors[s];
        }
        return Theme.Neutral;
    }

    /// <summary>MemoView から段が効いているかを教えてもらう。</summary>
    public Func<int, bool> IsActive { get; set; } = _ => true;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) Jump(e.Y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left) Jump(e.Y);
    }

    private void Jump(int y)
    {
        if (_lineCount == 0 || RowHeight <= 0) return;
        var line = Math.Clamp((int)((y - 2) / RowHeight), 0, _lineCount - 1);
        LineClicked?.Invoke(line);
    }
}
