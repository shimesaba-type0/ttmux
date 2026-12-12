using Ttmux.Core.Input;
using Ttmux.Core.Layout;
using Ttmux.Panes;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>
/// 右クリックメニュー。ショートカットを覚えていなくても同じ操作ができるようにし、
/// 右側に対応するキー(トリガーのあとのキー)を出して、自然に覚えられるようにする。
/// </summary>
internal sealed partial class MainForm
{
    private string Shortcut(PrefixAction action)
    {
        var key = _prefix.KeyMap.DisplayOf(action);
        return key.Length == 0 ? "" : $"Ctrl+{_settings.TriggerKey}×2  {key}";
    }

    private ToolStripMenuItem Item(string text, PrefixAction action, Action? run = null, bool enabled = true)
    {
        var item = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = Shortcut(action), Enabled = enabled };
        item.Click += (_, _) =>
        {
            if (run != null) run();
            else RunAction(action);
        };
        return item;
    }

    private ContextMenuStrip NewMenu()
    {
        var m = new ContextMenuStrip { Font = Theme.UiFont(), ShowImageMargin = false };
        m.Closed += (_, _) => BeginInvoke(() => m.Dispose());
        return m;
    }

    /// <summary>ペインの見出しの右クリック。</summary>
    private void ShowPaneMenu(PaneView pane, Point screen)
    {
        if (IsDetached(pane))
        {
            ShowDetachedMenu(pane, screen);
            return;
        }
        FocusPane(pane, moveKeyboard: false);
        var tab = CurrentTab;
        if (tab == null) return;
        var many = tab.Panes.Count > 1;
        var m = NewMenu();
        m.Items.Add(new ToolStripLabel(pane.PaneName) { Font = Theme.UiFont(9f, FontStyle.Bold) });
        m.Items.Add(new ToolStripSeparator());

        m.Items.Add(Item("左のペインへ", PrefixAction.FocusLeft, enabled: many));
        m.Items.Add(Item("右のペインへ", PrefixAction.FocusRight, enabled: many));
        m.Items.Add(Item("上のペインへ", PrefixAction.FocusUp, enabled: many));
        m.Items.Add(Item("下のペインへ", PrefixAction.FocusDown, enabled: many));

        var swap = new ToolStripMenuItem("入れ替える") { Enabled = many && !pane.IsFloating };
        swap.DropDownItems.Add(Item("左と入れ替える", PrefixAction.SwapLeft));
        swap.DropDownItems.Add(Item("右と入れ替える", PrefixAction.SwapRight));
        swap.DropDownItems.Add(Item("上と入れ替える", PrefixAction.SwapUp));
        swap.DropDownItems.Add(Item("下と入れ替える", PrefixAction.SwapDown));
        m.Items.Add(swap);
        m.Items.Add(new ToolStripSeparator());

        var toTab = new ToolStripMenuItem("ほかのタブへ移す");
        for (var i = 0; i < _tabs.Count; i++)
        {
            var t = _tabs[i];
            if (t == tab || t.Memo != null) continue;
            toTab.DropDownItems.Add(new ToolStripMenuItem($"{i + 1}  {t.Title}", null, (_, _) => MovePaneToTab(pane, t)));
        }
        toTab.Enabled = toTab.DropDownItems.Count > 0;
        m.Items.Add(toTab);
        m.Items.Add(Item("新しいタブへ移す", PrefixAction.ToNewTab, () => MovePaneToNewTab(pane)));
        AddMorePaneMoveItems(m, pane);
        AddFloatItems(m, pane, tab);
        m.Items.Add(new ToolStripSeparator());

        m.Items.Add(Item(tab.Zoomed ? "最大化をやめる" : "一時最大化", PrefixAction.Zoom));
        var layout = new ToolStripMenuItem("並べ方") { ShortcutKeyDisplayString = Shortcut(PrefixAction.NextLayout) };
        foreach (var kind in Enum.GetValues<LayoutKind>())
        {
            var k = kind;
            layout.DropDownItems.Add(new ToolStripMenuItem(LayoutState.DisplayName(k), null, (_, _) => SetLayout(k)) { Checked = tab.Layout.Kind == k });
        }
        m.Items.Add(layout);
        m.Items.Add(Item("番号を出す", PrefixAction.ShowNumbers));
        m.Items.Add(Item("ウィンドウを探す", PrefixAction.FindWindow));
        m.Items.Add(new ToolStripSeparator());
        AddViewPaneItems(m, pane);
        AddMorePaneItems(m, pane);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(Item("閉じる", PrefixAction.Close, () => pane.Host.CloseChild()));
        m.Show(screen);
    }

    /// <summary>タブの右クリック。</summary>
    private void ShowTabMenu(int index, Point screen)
    {
        if (index < 0 || index >= _tabs.Count) return;
        var m = NewMenu();
        m.Items.Add(new ToolStripMenuItem("名前を変える", null, (_, _) => RenameTab(index)) { ShortcutKeyDisplayString = "ダブルクリック" });
        m.Items.Add(Item("左へ移動", PrefixAction.TabMoveLeft, () => MoveTab(index, index - 1), enabled: index > 0));
        m.Items.Add(Item("右へ移動", PrefixAction.TabMoveRight, () => MoveTab(index, index + 1), enabled: index < _tabs.Count - 1));
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(Item("空のタブを作る", PrefixAction.EmptyTab));
        AddMoreTabItems(m, index);
        m.Items.Add(new ToolStripSeparator());
        AddViewTabItems(m, index);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(new ToolStripMenuItem("タブを閉じる", null, (_, _) => CloseTab(index)) { ShortcutKeyDisplayString = "中クリック" });
        m.Show(screen);
    }

    /// <summary>あとから足すペインの移動系の項目(切り離すなど)。</summary>
    partial void AddMorePaneMoveItems(ContextMenuStrip menu, PaneView pane);

    /// <summary>あとから足すペインの項目(配色、ログ、マクロ編集など)。</summary>
    partial void AddMorePaneItems(ContextMenuStrip menu, PaneView pane);

    /// <summary>あとから足すタブの項目(メモタブなど)。</summary>
    partial void AddMoreTabItems(ContextMenuStrip menu, int index);
}
