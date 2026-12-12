using Ttmux.Core.Input;

namespace Ttmux;

/// <summary>issue ごとに足していく操作。</summary>
internal sealed partial class MainForm
{
    private partial bool RunMoreActions(PrefixAction action)
    {
        var pane = CurrentTab?.FocusedPane;
        if (RunViewAction(action, pane)) return true;
        switch (action)
        {
            case PrefixAction.TabMoveLeft: MoveCurrentTab(-1); return true;
            case PrefixAction.TabMoveRight: MoveCurrentTab(1); return true;
            case PrefixAction.ShowNumbers: ShowNumbers(); return true;
            case PrefixAction.FindWindow: FindWindow(); return true;
            case PrefixAction.ToNewTab:
                if (pane != null) MovePaneToNewTab(pane);
                return true;
            case PrefixAction.Detach: ToggleDetach(); return true;
            case PrefixAction.Memo: AddMemoTab(); return true;
            case PrefixAction.EditMacro: EditMacro(pane); return true;
            case PrefixAction.Viewer: ViewMacro(pane); return true;
            case PrefixAction.Colors:
                if (pane != null) OpenColorPanel(pane);
                return true;
            case PrefixAction.Float:
                if (pane != null) ToggleFloat(pane);
                return true;
            case PrefixAction.BringForward:
                if (pane != null) MoveFloatOrder(pane, 1);
                return true;
            case PrefixAction.SendBackward:
                if (pane != null) MoveFloatOrder(pane, -1);
                return true;
            case PrefixAction.TeraTermMenu:
                if (pane != null) ShowTeraTermMenu(pane, pane.PointToScreen(new Point(8, 8)));
                return true;
        }
        return false;
    }
}
