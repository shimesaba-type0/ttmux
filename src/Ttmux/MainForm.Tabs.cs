using Ttmux.Panes;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>タブの操作: 名前の変更、閉じる、並べ替え、ペインの移動。</summary>
internal sealed partial class MainForm
{
    private void SetupTabs()
    {
        _tabBar.TabMoveRequested += MoveTab;
        _tabBar.TabCloseRequested += i => CloseTab(i);
        _tabBar.TabRenameRequested += RenameTab;
        _tabBar.EmptyAreaDoubleClicked += (_, _) => AddEmptyTab();
        _tabBar.TabContextRequested += ShowTabMenu;
    }

    /// <summary>タブの位置を変える。選択中のタブは選択されたまま。</summary>
    internal void MoveTab(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= _tabs.Count || to >= _tabs.Count) return;
        var t = _tabs[from];
        _tabs.RemoveAt(from);
        _tabs.Insert(to, t);
        _tabBar.MoveTab(from, to);
        SetHint($"タブ「{t.Title}」を {to + 1} 番目へ移しました。");
    }

    /// <summary>選択中のタブを左右へ動かす(トリガーのあと &lt; &gt;)。</summary>
    internal void MoveCurrentTab(int delta)
    {
        var i = _tabBar.SelectedIndex;
        var j = i + delta;
        if (i < 0 || j < 0 || j >= _tabs.Count) return;
        MoveTab(i, j);
    }

    internal void RenameTab(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        var tab = _tabs[index];
        var name = TextPrompt.Ask(this, "タブの名前", "新しい名前", tab.Title);
        if (string.IsNullOrEmpty(name)) return;
        tab.Title = name;
        _tabBar.Items[index].Title = name;
        _tabBar.Invalidate();
    }

    /// <summary>タブを閉じる。Tera Term があれば、閉じてよいか聞く。最後の 1 つは空にして残す。</summary>
    internal void CloseTab(int index)
    {
        if (index < 0 || index >= _tabs.Count) return;
        var tab = _tabs[index];
        if (tab.Memo != null)
        {
            CloseMemoTab(index);
            return;
        }
        var live = tab.Panes.Where(p => p.Host.HasChild).ToList();
        if (live.Count > 0)
        {
            var r = MessageBox.Show(this, $"タブ「{tab.Title}」の Tera Term {live.Count} 個も閉じます。よろしいですか?", "タブを閉じる",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.OK) return;
        }
        foreach (var p in tab.Panes.ToList())
        {
            if (p.Host.HasChild) p.Host.CloseChild();
            else RemovePane(p);
        }
        // Tera Term が閉じきるまでは、ペインを別の場所に置いておく
        _tabs.RemoveAt(index);
        _tabBar.RemoveAt(index);
        foreach (var p in tab.Panes) p.Visible = false;
        _closingPanes.AddRange(tab.Panes);
        if (_tabs.Count == 0) AddTab("メイン", Theme.Accent);
        ShowCurrentTab();
    }

    /// <summary>ペインをほかのタブへ移す。Tera Term の接続はそのまま。</summary>
    internal void MovePaneToTab(PaneView pane, WorkspaceTab target)
    {
        var from = _tabs.FirstOrDefault(t => t.Panes.Contains(pane));
        if (from == null || from == target || target.Memo != null) return;
        var i = from.Panes.IndexOf(pane);
        from.Panes.RemoveAt(i);
        if (from.FocusIndex >= from.Panes.Count) from.FocusIndex = Math.Max(0, from.Panes.Count - 1);
        if (from.Panes.Count <= 1) from.Zoomed = false;
        target.Panes.Add(pane);
        target.FocusIndex = target.Panes.Count - 1;
        target.Zoomed = false;
        _tabBar.SelectedIndex = _tabs.IndexOf(target);
        ShowCurrentTab();
        pane.FocusTerminal();
        SetHint($"{pane.PaneName} を「{target.Title}」へ移しました。");
    }

    /// <summary>ペインを新しいタブへ移す(トリガーのあと n)。</summary>
    internal void MovePaneToNewTab(PaneView pane)
    {
        var tab = new WorkspaceTab("新しいタブ", pane.HeaderColor);
        _tabs.Add(tab);
        _tabBar.Add(new TabHeader(tab.Title, tab.Color) { Tag = tab });
        MovePaneToTab(pane, tab);
    }
}
