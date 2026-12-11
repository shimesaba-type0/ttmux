using Ttmux.Core.Layout;

namespace Ttmux;

/// <summary>ペインの境界線をマウスで動かす。隣のペインが合わせて伸び縮みする。</summary>
internal sealed partial class MainForm
{
    private const int MinPaneSize = 80;
    private PaneSplitter? _dragSplitter;
    private Point _dragStartPoint;
    private List<double>? _dragStartWeights;

    private void SetupSplitters()
    {
        _paneArea.MouseMove += OnPaneAreaMouseMove;
        _paneArea.MouseDown += OnPaneAreaMouseDown;
        _paneArea.MouseUp += (_, _) => EndSplitterDrag();
        _paneArea.MouseCaptureChanged += (_, _) => EndSplitterDrag();
        _paneArea.MouseDoubleClick += OnPaneAreaDoubleClick;
    }

    private PaneSplitter? HitSplitter(Point p)
    {
        var layout = CurrentTab?.LastLayout;
        if (layout == null) return null;
        var slack = LogicalToDeviceUnits(2);
        foreach (var s in layout.Splitters)
        {
            var b = s.Bounds;
            var r = new Rectangle(b.X - slack, b.Y - slack, b.Width + slack * 2, b.Height + slack * 2);
            if (r.Contains(p)) return s;
        }
        return null;
    }

    private void OnPaneAreaMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var tab = CurrentTab;
        var s = HitSplitter(e.Location);
        if (tab == null || s == null) return;
        _dragSplitter = s;
        _dragStartPoint = e.Location;
        _dragStartWeights = new List<double>(tab.Layout.Weights[s.Value.Group]);
        _paneArea.Capture = true;
    }

    private void OnPaneAreaMouseMove(object? sender, MouseEventArgs e)
    {
        var tab = CurrentTab;
        if (_dragSplitter is { } s && _dragStartWeights != null && tab != null)
        {
            var delta = s.Axis == SplitAxis.Vertical ? e.X - _dragStartPoint.X : e.Y - _dragStartPoint.Y;
            var weights = new List<double>(_dragStartWeights);
            var gap = LogicalToDeviceUnits(4);
            var total = s.SpanLength - gap * (weights.Count - 1);
            PaneTiler.ApplyDrag(weights, s.Index, delta, total, LogicalToDeviceUnits(MinPaneSize));
            tab.Layout.Weights[s.Group] = weights;
            RelayoutPanes();
            return;
        }
        var hit = HitSplitter(e.Location);
        _paneArea.Cursor = hit == null ? Cursors.Default : hit.Value.Axis == SplitAxis.Vertical ? Cursors.VSplit : Cursors.HSplit;
    }

    private void EndSplitterDrag()
    {
        if (_dragSplitter == null) return;
        _dragSplitter = null;
        _dragStartWeights = null;
        _paneArea.Capture = false;
        CurrentTab?.FocusedPane?.FocusTerminal();
    }

    /// <summary>境界線のダブルクリックで、その並びを均等に戻す。</summary>
    private void OnPaneAreaDoubleClick(object? sender, MouseEventArgs e)
    {
        var tab = CurrentTab;
        var s = HitSplitter(e.Location);
        if (tab == null || s == null) return;
        tab.Layout.Weights.Remove(s.Value.Group);
        RelayoutPanes();
        SetHint("境界線を均等に戻しました。");
    }
}
