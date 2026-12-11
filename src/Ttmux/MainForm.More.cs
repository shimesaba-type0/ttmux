using Ttmux.Core.Input;

namespace Ttmux;

/// <summary>issue ごとに足していく操作。</summary>
internal sealed partial class MainForm
{
    private partial bool RunMoreActions(PrefixAction action)
    {
        var pane = CurrentTab?.FocusedPane;
        switch (action)
        {
            case PrefixAction.TabMoveLeft: MoveCurrentTab(-1); return true;
            case PrefixAction.TabMoveRight: MoveCurrentTab(1); return true;
            case PrefixAction.ShowNumbers: ShowNumbers(); return true;
            case PrefixAction.FindWindow: FindWindow(); return true;
            case PrefixAction.ToNewTab:
                if (pane != null) MovePaneToNewTab(pane);
                return true;
        }
        return false;
    }
}
