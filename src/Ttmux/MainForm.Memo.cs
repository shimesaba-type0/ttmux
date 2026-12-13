using Ttmux.Memo;
using Ttmux.Panes;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>メモのタブ。</summary>
internal sealed partial class MainForm
{
    private static readonly Color MemoTabColor = Color.FromArgb(0xC9, 0xA2, 0x27);

    private void SetupMemo()
    {
        _tabBar.SelectedIndexChanged += (_, _) => CurrentTab?.Memo?.FocusEditor();
    }

    /// <summary>メモのタブを作る(トリガーのあと m)。file を渡すと、保存してあるメモを開く。</summary>
    internal WorkspaceTab AddMemoTab(string? file = null, string? title = null)
    {
        var number = _tabs.Count(t => t.Memo != null) + 1;
        title ??= file != null && File.Exists(file) ? Path.GetFileNameWithoutExtension(file) : number == 1 ? "メモ" : $"メモ {number}";
        var path = file ?? NewMemoPath();
        var memo = new MemoView(path) { Dock = DockStyle.Fill, Visible = false };
        _paneArea.Controls.Add(memo);
        memo.BringToFront();
        var tab = AddTab(title, MemoTabColor);
        tab.Memo = memo;
        ShowCurrentTab();
        memo.FocusEditor();
        SetHint("メモに貼って、上の欄に語を入れて Enter で絞り込めます。内容は自動で保存します。");
        return tab;
    }

    private string NewMemoPath()
    {
        var stem = Path.Combine(_paths.MemoDir, $"memo-{DateTime.Now:yyyyMMdd-HHmmss}");
        var path = stem + ".txt";
        for (var i = 2; File.Exists(path) || _tabs.Any(t => t.Memo?.FilePath == path); i++) path = $"{stem}-{i}.txt";
        return path;
    }

    private void CloseMemoTab(int index)
    {
        var tab = _tabs[index];
        var memo = tab.Memo!;
        memo.Save();
        _tabs.RemoveAt(index);
        _tabBar.RemoveAt(index);
        _paneArea.Controls.Remove(memo);
        var file = memo.FilePath;
        memo.Dispose();
        if (_tabs.Count == 0) AddTab("メイン", Theme.Accent);
        ShowCurrentTab();
        SetHint(file != null && File.Exists(file) ? $"メモは保存してあります: {file}" : "");
    }

    private void SaveMemos()
    {
        foreach (var t in _tabs) t.Memo?.Save();
    }

    private void OpenSavedMemo()
    {
        Directory.CreateDirectory(_paths.MemoDir);
        using var dlg = new OpenFileDialog
        {
            Title = "保存したメモを開く",
            Filter = "メモ (*.txt;*.md)|*.txt;*.md|すべてのファイル (*.*)|*.*",
            InitialDirectory = _paths.MemoDir,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var open = _tabs.FindIndex(t => t.Memo?.FilePath != null && string.Equals(t.Memo.FilePath, dlg.FileName, StringComparison.OrdinalIgnoreCase));
        if (open >= 0) _tabBar.SelectedIndex = open;
        else AddMemoTab(dlg.FileName);
    }

    partial void AddMoreTabItems(ContextMenuStrip menu, int index)
    {
        menu.Items.Add(Item("メモのタブを作る", Core.Input.PrefixAction.Memo, () => AddMemoTab()));
        menu.Items.Add(new ToolStripMenuItem("保存したメモを開く…", null, (_, _) => OpenSavedMemo()));
    }
}
