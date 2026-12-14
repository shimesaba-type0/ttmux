using Ttmux.Core.Layout;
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
        tab ??= CurrentTab is { Memo: null } current ? current
            : _tabs.LastOrDefault(t => t.Memo == null) ?? AddTab("メイン", Theme.Accent);
        if (tab != CurrentTab) _tabBar.SelectedIndex = _tabs.IndexOf(tab);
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

        var pane = new PaneView(name) { HeaderColor = headerColor, MacroPath = macroPath, ShowMenuBar = _settings.ShowTeraTermMenuBar };
        ApplyActivePaneLook(pane);
        // ttmux に戻ってきたときなどは、入れ物ではなく選択中のペインの Tera Term へキー入力を渡す
        pane.Host.ForwardFocus = () =>
        {
            var current = CurrentTab;
            if (current != null && current.Panes.Contains(pane)) current.FocusedPane?.FocusTerminal();
            else pane.FocusTerminal();
        };
        pane.Activated += (_, _) => FocusPane(pane);
        pane.TerminalClicked += (_, _) => FocusClickedPane(pane);
        pane.Exited += (_, _) => RemovePane(pane);
        pane.ContextRequested += ShowPaneMenu;
        pane.FloatMoved += (_, _) => OnFloatMoved(pane);
        pane.ViewToggleRequested += (_, _) => ToggleViewSend(pane);
        tab.Panes.Add(pane);
        tab.FocusIndex = tab.Panes.Count - 1;
        tab.Zoomed = false;
        _paneArea.Controls.Add(pane);
        ShowCurrentTab();
        await pane.AttachProcessAsync(process);
        if (tab == CurrentTab && tab.FocusedPane == pane) pane.FocusTerminal();
        SetHint($"{name} を開きました。");
        return pane;
    }

    /// <summary>閉じたタブにあって、Tera Term が閉じきるのを待っているペイン。</summary>
    private readonly List<PaneView> _closingPanes = new();

    private void RemovePane(PaneView pane)
    {
        _closingPanes.Remove(pane);
        ForgetViewPane(pane);
        ForgetDetached(pane);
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
        if (pane.IsFloating) RaiseFloating(pane);
        if (moveKeyboard) pane.FocusTerminal();
    }

    /// <summary>埋め込んだ Tera Term にフォーカスが移ったら、そのペインを選択中にする。</summary>
    private void OnForeignFocus(IntPtr hwnd)
    {
        var pane = PaneOfWindow(hwnd);
        if (pane == null) return;
        var tab = CurrentTab!;
        var i = tab.Panes.IndexOf(pane);
        if (tab.FocusIndex != i)
        {
            tab.FocusIndex = i;
            UpdatePaneDecorations();
        }
        if (pane.IsFloating) RaiseFloating(pane);
    }

    /// <summary>
    /// 埋め込んだ Tera Term の端末の面がクリックされたら、そのペインを選択中にしてキー入力もそこへ移す。
    /// Tera Term は子ウィンドウにするとクリックだけではフォーカスを取りにいかないので、こちらで移す。
    /// </summary>
    private void OnForeignMouseDown(IntPtr hwnd)
    {
        var pane = PaneOfWindow(hwnd);
        if (pane != null) FocusClickedPane(pane);
    }

    /// <summary>
    /// 端末の面がクリックされたペインを選ぶ。クリックは複数の道筋から届くので、
    /// すでに選択中でキー入力もその Tera Term にあるなら何もしない。
    /// </summary>
    internal void FocusClickedPane(PaneView pane)
    {
        var hasKeys = pane.Host.HasChild && Win32.HasKeyboardFocus(pane.Host.Child);
        var tab = CurrentTab;
        if (tab == null || !tab.Panes.Contains(pane))
        {
            // 切り離した別ウィンドウのペインは、キー入力だけ移す
            if (!hasKeys) pane.FocusTerminal();
            return;
        }
        if (tab.FocusedPane == pane && hasKeys) return;
        FocusPane(pane);
    }

    /// <summary>今のタブで、そのウィンドウ(またはその子)を入れているペイン。</summary>
    private PaneView? PaneOfWindow(IntPtr hwnd)
    {
        var tab = CurrentTab;
        if (tab == null || hwnd == IntPtr.Zero) return null;
        foreach (var p in tab.Panes)
        {
            var child = p.Host.Child;
            if (child != IntPtr.Zero && p.Visible && (child == hwnd || Win32.IsChild(child, hwnd))) return p;
        }
        return null;
    }

    private void ShowCurrentTab()
    {
        var current = CurrentTab;
        _paneArea.SuspendLayout();
        foreach (var tab in _tabs)
        {
            foreach (var p in tab.Panes)
                p.Visible = tab == current;
            if (tab.Memo != null) tab.Memo.Visible = tab == current;
        }
        _emptyLabel.Visible = current == null || (current.Panes.Count == 0 && current.Memo == null);
        if (current != null && current.Panes.Count == 0) current.Zoomed = false;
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
        UpdateLayoutButtons();
        if (tab == null || tab.Panes.Count == 0) return;
        var area = _paneArea.ClientRectangle;
        var box = new Box(area.X, area.Y, area.Width, area.Height);
        var gap = LogicalToDeviceUnits(4);
        if (tab.Zoomed && tab.FocusedPane != null)
        {
            var only = PaneTiler.Compute(tab.Layout, 1, box, gap).Panes[0];
            foreach (var p in tab.Panes) p.Visible = p == tab.FocusedPane;
            tab.FocusedPane.Bounds = ToRect(only);
            tab.LastLayout = null;
            return;
        }
        // 浮かせたペインはタイルから外し、残りだけを並べる
        var tiled = tab.Panes.Where(p => !p.IsFloating).ToList();
        LayoutResult? result = tiled.Count > 0 ? PaneTiler.Compute(tab.Layout, tiled.Count, box, gap) : null;
        tab.LastLayout = result;
        for (var i = 0; i < tiled.Count; i++)
        {
            tiled[i].Visible = true;
            tiled[i].Bounds = ToRect(result!.Panes[i]);
        }
        PlaceFloatingPanes(tab, box);
    }

    private static Rectangle ToRect(Box b) => new(b.X, b.Y, b.Width, b.Height);

    /// <summary>並べ方を切り替える。</summary>
    internal void SetLayout(LayoutKind kind)
    {
        var tab = CurrentTab;
        if (tab == null) return;
        tab.Layout.Kind = kind;
        tab.Layout.ResetWeights();
        tab.Zoomed = false;
        RelayoutPanes();
        SetHint($"並べ方: {LayoutState.DisplayName(kind)}");
    }

    internal void CycleLayout()
    {
        var tab = CurrentTab;
        if (tab != null) SetLayout(LayoutState.Next(tab.Layout.Kind));
    }

    /// <summary>選択中のペインを一時的に最大化する / 戻す。</summary>
    internal void ToggleZoom()
    {
        var tab = CurrentTab;
        if (tab == null || tab.FocusedPane == null) return;
        tab.Zoomed = !tab.Zoomed;
        RelayoutPanes();
        tab.FocusedPane?.FocusTerminal();
        SetHint(tab.Zoomed ? $"{tab.FocusedPane?.PaneName} を最大化しています。もう一度 z で戻ります。" : "");
    }
}
