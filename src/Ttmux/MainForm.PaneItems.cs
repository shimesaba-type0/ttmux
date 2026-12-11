using Ttmux.Core.Input;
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
    }

    /// <summary>埋め込むと消える Tera Term のメニューバーの中身を、ポップアップで出す。</summary>
    private void ShowTeraTermMenu(PaneView pane, Point screen)
    {
        if (!TeraTermMenu.ShowPopup(pane.Host, this, screen))
            SetHint("Tera Term のメニューを取り出せませんでした。");
    }
}
