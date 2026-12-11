using Ttmux.Core.Input;
using Ttmux.Core.Layout;
using Ttmux.Panes;

namespace Ttmux;

/// <summary>同じタブの中で、ペインをタイルから外して浮かせ、重ねて置く(トリガーのあと o)。</summary>
internal sealed partial class MainForm
{
    /// <summary>浮かせたペインの前後を決める通し番号。</summary>
    private long _floatCounter;

    private Box PaneAreaBox
    {
        get
        {
            var a = _paneArea.ClientRectangle;
            return new Box(a.X, a.Y, a.Width, a.Height);
        }
    }

    private static Box ToBox(Rectangle r) => new(r.X, r.Y, r.Width, r.Height);

    /// <summary>浮かせたペインをエリアの中に収めて、前後の順に重ねる。</summary>
    private void PlaceFloatingPanes(WorkspaceTab tab, Box area)
    {
        var minW = LogicalToDeviceUnits(PaneView.MinFloatWidth);
        var minH = LogicalToDeviceUnits(PaneView.MinFloatHeight);
        foreach (var p in tab.Panes.Where(p => p.IsFloating).OrderBy(p => p.FloatOrder))
        {
            var b = FloatGeometry.Clamp(ToBox(p.FloatBounds), area, minW, minH);
            p.FloatBounds = ToRect(b);
            p.Visible = true;
            if (p.Bounds != p.FloatBounds) p.Bounds = p.FloatBounds;
            p.BringToFront();
        }
    }

    /// <summary>浮かせたペインをいちばん前へ。</summary>
    private void RaiseFloating(PaneView pane)
    {
        var tab = CurrentTab;
        if (tab == null || !pane.IsFloating) return;
        var top = tab.Panes.Where(p => p.IsFloating).Max(p => p.FloatOrder);
        if (pane.FloatOrder < top) pane.FloatOrder = ++_floatCounter;
        pane.BringToFront();
    }

    private void OnFloatMoved(PaneView pane) => pane.FocusTerminal();

    /// <summary>ペインを浮かせる / タイルへ戻す。</summary>
    internal void ToggleFloat(PaneView pane)
    {
        var tab = _tabs.FirstOrDefault(t => t.Panes.Contains(pane));
        if (tab == null || tab != CurrentTab) return;
        tab.Zoomed = false;
        if (pane.IsFloating)
        {
            pane.IsFloating = false;
            RelayoutPanes();
            FocusPane(pane);
            SetHint($"{pane.PaneName} をタイルへ戻しました。");
            return;
        }
        var b = FloatGeometry.Initial(ToBox(pane.Bounds), PaneAreaBox, LogicalToDeviceUnits(24),
            LogicalToDeviceUnits(PaneView.MinFloatWidth), LogicalToDeviceUnits(PaneView.MinFloatHeight));
        pane.FloatBounds = ToRect(b);
        pane.FloatOrder = ++_floatCounter;
        pane.IsFloating = true;
        RelayoutPanes();
        FocusPane(pane);
        SetHint($"{pane.PaneName} を浮かせました。見出しをドラッグで移動、縁で大きさを変えられます。{Shortcut(PrefixAction.Float)} でタイルへ戻ります。");
    }

    /// <summary>浮かせたペインを 1 つ前へ(step = 1)/ 後ろへ(step = -1)。</summary>
    internal void MoveFloatOrder(PaneView pane, int step)
    {
        var tab = CurrentTab;
        if (tab == null || !tab.Panes.Contains(pane)) return;
        if (!pane.IsFloating)
        {
            SetHint("前へ・後ろへは、浮かせたペインで使えます。");
            return;
        }
        var order = tab.Panes.Where(p => p.IsFloating).OrderBy(p => p.FloatOrder).ToList();
        var i = order.IndexOf(pane);
        var j = i + step;
        if (j < 0 || j >= order.Count)
        {
            SetHint(step > 0 ? $"{pane.PaneName} はいちばん前です。" : $"{pane.PaneName} はいちばん後ろです。");
            return;
        }
        (order[i].FloatOrder, order[j].FloatOrder) = (order[j].FloatOrder, order[i].FloatOrder);
        foreach (var p in tab.Panes.Where(p => p.IsFloating).OrderBy(p => p.FloatOrder)) p.BringToFront();
        SetHint(step > 0 ? $"{pane.PaneName} を前へ出しました。" : $"{pane.PaneName} を後ろへ下げました。");
    }

    /// <summary>ペインの右クリックに足す、浮かせる系の項目。</summary>
    private void AddFloatItems(ContextMenuStrip menu, PaneView pane, WorkspaceTab tab)
    {
        menu.Items.Add(Item(pane.IsFloating ? "タイルへ戻す" : "浮かせる(重ねて置く)", PrefixAction.Float, () => ToggleFloat(pane)));
        if (!pane.IsFloating) return;
        var floats = tab.Panes.Count(p => p.IsFloating);
        menu.Items.Add(Item("前へ", PrefixAction.BringForward, () => MoveFloatOrder(pane, 1), enabled: floats > 1));
        menu.Items.Add(Item("後ろへ", PrefixAction.SendBackward, () => MoveFloatOrder(pane, -1), enabled: floats > 1));
    }
}
