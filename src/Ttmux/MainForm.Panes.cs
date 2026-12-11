using Ttmux.Native;
using Ttmux.Panes;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>タブとペインの操作。</summary>
internal sealed partial class MainForm
{
    private WorkspaceTab? CurrentTab => _tabBar.SelectedIndex >= 0 && _tabBar.SelectedIndex < _tabs.Count ? _tabs[_tabBar.SelectedIndex] : null;

    private WorkspaceTab AddTab(string title, Color color)
    {
        var tab = new WorkspaceTab(title, color);
        _tabs.Add(tab);
        _tabBar.Add(new TabHeader(title, color) { Tag = tab });
        _tabBar.SelectedIndex = _tabs.Count - 1;
        return tab;
    }

    /// <summary>マクロのファイルを選んで開く。</summary>
    private void OpenMacroFile()
    {
        using var dlg = new OpenFileDialog
        {
            Filter = "Tera Term マクロ (*.ttl)|*.ttl|すべてのファイル (*.*)|*.*",
            InitialDirectory = Directory.Exists(_settings.MacroFolder) ? _settings.MacroFolder : "",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _ = OpenPaneAsync(Path.GetFileNameWithoutExtension(dlg.FileName), dlg.FileName, null, null, null, Theme.Neutral);
    }

    /// <summary>Tera Term を起動して、今のタブに新しいペインとして入れる。</summary>
    internal async Task<PaneView?> OpenPaneAsync(string name, string? macroPath, string? host, string? extraArgs, string? iniPath, Color headerColor, WorkspaceTab? tab = null)
    {
        tab ??= CurrentTab ?? AddTab("メイン", Theme.Accent);
        System.Diagnostics.Process process;
        try
        {
            process = TeraTermLauncher.Start(_settings.TeraTermPath, macroPath, host, extraArgs, iniPath);
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, ex.Message, "Tera Term を開けません", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }

        var pane = new PaneView(name) { HeaderColor = headerColor, MacroPath = macroPath };
        pane.Activated += (_, _) => FocusPane(pane);
        pane.Exited += (_, _) => RemovePane(pane);
        tab.Panes.Add(pane);
        tab.FocusIndex = tab.Panes.Count - 1;
        _paneArea.Controls.Add(pane);
        ShowCurrentTab();
        await pane.AttachProcessAsync(process);
        if (tab == CurrentTab && tab.FocusedPane == pane) pane.FocusTerminal();
        SetHint($"{name} を開きました。");
        return pane;
    }

    private void RemovePane(PaneView pane)
    {
        foreach (var tab in _tabs)
        {
            var i = tab.Panes.IndexOf(pane);
            if (i < 0) continue;
            tab.Panes.RemoveAt(i);
            if (tab.FocusIndex >= tab.Panes.Count) tab.FocusIndex = Math.Max(0, tab.Panes.Count - 1);
        }
        _paneArea.Controls.Remove(pane);
        pane.Dispose();
        ShowCurrentTab();
        CurrentTab?.FocusedPane?.FocusTerminal();
    }

    /// <summary>ペインを選ぶ。キーボードも中の Tera Term へ移す。</summary>
    internal void FocusPane(PaneView pane, bool moveKeyboard = true)
    {
        var tab = CurrentTab;
        if (tab == null) return;
        var i = tab.Panes.IndexOf(pane);
        if (i < 0) return;
        tab.FocusIndex = i;
        UpdatePaneDecorations();
        if (moveKeyboard) pane.FocusTerminal();
    }

    /// <summary>埋め込んだ Tera Term が直接クリックされたら、そのペインを選択中にする。</summary>
    private void OnForeignFocus(IntPtr hwnd)
    {
        var tab = CurrentTab;
        if (tab == null) return;
        for (var i = 0; i < tab.Panes.Count; i++)
        {
            var child = tab.Panes[i].Host.Child;
            if (child != IntPtr.Zero && (child == hwnd || Win32.IsChild(child, hwnd)))
            {
                if (tab.FocusIndex != i)
                {
                    tab.FocusIndex = i;
                    UpdatePaneDecorations();
                }
                return;
            }
        }
    }

    private void ShowCurrentTab()
    {
        var current = CurrentTab;
        _paneArea.SuspendLayout();
        foreach (var tab in _tabs)
            foreach (var p in tab.Panes)
                p.Visible = tab == current;
        _emptyLabel.Visible = current == null || current.Panes.Count == 0;
        _paneArea.ResumeLayout();
        RelayoutPanes();
        UpdatePaneDecorations();
    }

    private void UpdatePaneDecorations()
    {
        var tab = CurrentTab;
        if (tab == null) return;
        for (var i = 0; i < tab.Panes.Count; i++)
        {
            tab.Panes[i].Number = i + 1;
            tab.Panes[i].IsFocusedPane = i == tab.FocusIndex;
        }
    }

    /// <summary>今のタブのペインを並べ直す。</summary>
    private void RelayoutPanes()
    {
        var tab = CurrentTab;
        if (tab == null || tab.Panes.Count == 0) return;
        var area = _paneArea.ClientRectangle;
        var gap = LogicalToDeviceUnits(4);
        var n = tab.Panes.Count;
        var w = (area.Width - gap * (n + 1)) / n;
        for (var i = 0; i < n; i++)
            tab.Panes[i].Bounds = new Rectangle(gap + i * (w + gap), gap, Math.Max(1, w), Math.Max(1, area.Height - gap * 2));
    }
}
