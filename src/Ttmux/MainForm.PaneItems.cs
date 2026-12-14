using Ttmux.Core.Config;
using Ttmux.Core.Input;
using Ttmux.Core.TeraTerm;
using Ttmux.Panes;

namespace Ttmux;

/// <summary>ペインの右クリックに、機能ごとに足していく項目。</summary>
internal sealed partial class MainForm
{
    partial void AddMorePaneItems(ContextMenuStrip menu, PaneView pane)
    {
        menu.Items.Add(new ToolStripSeparator());
        var macro = new ToolStripMenuItem("マクロ") { Enabled = pane.MacroPath != null };
        macro.DropDownItems.Add(Item("エディタで開く", PrefixAction.EditMacro, () => EditMacro(pane)));
        macro.DropDownItems.Add(Item("ビューワーで見る", PrefixAction.Viewer, () => ViewMacro(pane)));
        macro.DropDownItems.Add(new ToolStripMenuItem("マクロのヘルプ", null, (_, _) => OpenMacroHelp()));
        menu.Items.Add(macro);
        AddLogMenu(menu, pane);
        menu.Items.Add(Item("色を変える…", PrefixAction.Colors, () => OpenColorPanel(pane)));
        menu.Items.Add(Item("Tera Term のメニュー", PrefixAction.TeraTermMenu,
            () => { var at = Cursor.Position; BeginInvoke(() => ShowTeraTermMenu(pane, at)); }, enabled: pane.Host.Menu != IntPtr.Zero));
        menu.Items.Add(new ToolStripMenuItem("Tera Term のメニューバーを出す", null, (_, _) => ToggleMenuBar())
        {
            Checked = _settings.ShowTeraTermMenuBar,
        });
    }

    /// <summary>すべてのペインで、Tera Term のメニューバーを出す / 隠すを切り替えて保存する。</summary>
    private void ToggleMenuBar()
    {
        _settings.ShowTeraTermMenuBar = !_settings.ShowTeraTermMenuBar;
        JsonStore.Save(_paths.SettingsFile, _settings);
        ApplyMenuBarSetting();
        SetHint(_settings.ShowTeraTermMenuBar ? "Tera Term のメニューバーを出しました。" : "Tera Term のメニューバーを隠しました。右クリックからいつでも出せます。");
    }

    private void ApplyMenuBarSetting()
    {
        foreach (var p in AllPanes()) p.ShowMenuBar = _settings.ShowTeraTermMenuBar;
    }

    /// <summary>選択中のペインの枠の色と太さを設定に合わせる。</summary>
    private void ApplyActivePaneLook()
    {
        foreach (var p in AllPanes()) ApplyActivePaneLook(p);
    }

    private void ApplyActivePaneLook(PaneView p)
    {
        if (RgbColor.TryParse(_settings.ActivePaneColor, out var c)) p.ActiveColor = Color.FromArgb(c.R, c.G, c.B);
        p.ActiveBorderWidth = _settings.ActivePaneBorder;
    }

    /// <summary>埋め込むと消える Tera Term のメニューバーの中身を、ポップアップで出す。</summary>
    private void ShowTeraTermMenu(PaneView pane, Point screen)
    {
        if (!TeraTermMenu.ShowPopup(pane.Host, this, screen))
            SetHint("Tera Term のメニューを取り出せませんでした。");
    }
}
