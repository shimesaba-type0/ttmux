using Ttmux.Core.Input;
using Ttmux.Panes;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>ペインを別ウィンドウへ切り離す・タブへ戻す(トリガーのあと d)。</summary>
internal sealed partial class MainForm
{
    private readonly Dictionary<PaneView, DetachedForm> _detached = new();

    /// <summary>タブにあるペインも、切り離したペインもすべて。</summary>
    private IEnumerable<PaneView> AllPanes() => _tabs.SelectMany(t => t.Panes).Concat(_detached.Keys);

    private bool IsDetached(PaneView pane) => _detached.ContainsKey(pane);

    /// <summary>ペインを小さな別ウィンドウへ移す。Tera Term の接続はそのまま。</summary>
    internal void DetachPane(PaneView pane)
    {
        var tab = _tabs.FirstOrDefault(t => t.Panes.Contains(pane));
        if (tab == null) return;
        var screen = pane.RectangleToScreen(pane.ClientRectangle);
        var size = new Size(Math.Max(480, Math.Min(screen.Width, 900)), Math.Max(320, Math.Min(screen.Height, 640)));

        pane.IsFloating = false;
        var i = tab.Panes.IndexOf(pane);
        tab.Panes.RemoveAt(i);
        if (tab.FocusIndex >= tab.Panes.Count) tab.FocusIndex = Math.Max(0, tab.Panes.Count - 1);
        if (tab.Panes.Count <= 1) tab.Zoomed = false;
        _paneArea.Controls.Remove(pane);

        var form = new DetachedForm(pane, size) { Location = new Point(screen.X + 24, screen.Y + 24), Owner = this };
        form.ReturnRequested += (_, _) => ReturnPane(pane, null);
        _detached[pane] = form;
        pane.Visible = true;
        form.Show();
        ShowCurrentTab();
        SetHint($"{pane.PaneName} を別ウィンドウにしました。×で閉じるとタブへ戻ります。");
    }

    /// <summary>切り離したペインをタブへ戻す。target が null なら、いま開いているタブ(メモのタブなら別のタブ)。</summary>
    internal void ReturnPane(PaneView pane, WorkspaceTab? target)
    {
        if (!_detached.Remove(pane, out var form)) return;
        form.TakeOutAndClose();
        form.Dispose();
        target ??= CurrentTab is { Memo: null } current ? current : _tabs.LastOrDefault(t => t.Memo == null) ?? AddTab("メイン", Theme.Accent);
        target.Panes.Add(pane);
        target.FocusIndex = target.Panes.Count - 1;
        target.Zoomed = false;
        _paneArea.Controls.Add(pane);
        _tabBar.SelectedIndex = _tabs.IndexOf(target);
        ShowCurrentTab();
        FocusPane(pane);
        SetHint($"{pane.PaneName} をタブ「{target.Title}」へ戻しました。");
    }

    /// <summary>Tera Term が終わったペインが切り離し中なら、そのウィンドウも閉じる。</summary>
    private void ForgetDetached(PaneView pane)
    {
        if (!_detached.Remove(pane, out var form)) return;
        form.TakeOutAndClose();
        form.Dispose();
    }

    private void ShowDetachedMenu(PaneView pane, Point screen)
    {
        var m = NewMenu();
        m.Items.Add(new ToolStripLabel(pane.PaneName) { Font = Theme.UiFont(9f, FontStyle.Bold) });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(Item("タブへ戻す", PrefixAction.Detach, () => ReturnPane(pane, null)));
        var toTab = new ToolStripMenuItem("戻すタブを選ぶ");
        for (var i = 0; i < _tabs.Count; i++)
        {
            var t = _tabs[i];
            if (t.Memo != null) continue;
            toTab.DropDownItems.Add(new ToolStripMenuItem($"{i + 1}  {t.Title}", null, (_, _) => ReturnPane(pane, t)));
        }
        toTab.DropDownItems.Add(new ToolStripMenuItem("新しいタブ", null, (_, _) => ReturnPane(pane, AddTab(pane.PaneName, pane.HeaderColor))));
        m.Items.Add(toTab);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(new ToolStripMenuItem("色を変える…", null, (_, _) => OpenColorPanel(pane)));
        m.Items.Add(new ToolStripMenuItem("Tera Term のメニュー", null, (_, _) =>
        {
            var at = Cursor.Position;
            BeginInvoke(() => ShowTeraTermMenu(pane, at));
        }) { Enabled = pane.Host.Menu != IntPtr.Zero });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(Item("閉じる", PrefixAction.Close, () => pane.Host.CloseChild()));
        m.Show(screen);
    }

    partial void AddMorePaneMoveItems(ContextMenuStrip menu, PaneView pane)
    {
        menu.Items.Add(Item("別ウィンドウへ切り離す", PrefixAction.Detach, () => DetachPane(pane)));
    }

    partial void AddMoreFindTargets(List<FindTarget> targets)
    {
        foreach (var (pane, form) in _detached)
        {
            targets.Add(new FindTarget(pane.PaneName, "別ウィンドウ", pane.HeaderColor, () =>
            {
                if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
                form.Activate();
                pane.Flash();
                SetHint($"{pane.PaneName}: 別ウィンドウ");
            }));
        }
    }

    /// <summary>トリガーのあと d。切り離したウィンドウの中ならタブへ戻し、そうでなければ選択中のペインを切り離す。</summary>
    private void ToggleDetach()
    {
        if (ActiveForm is DetachedForm f) ReturnPane(f.Pane, null);
        else if (CurrentTab?.FocusedPane is { } pane) DetachPane(pane);
    }
}
