using System.Diagnostics;
using Ttmux.Core.Input;
using Ttmux.Core.Layout;
using Ttmux.Native;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>トリガー(既定は Ctrl+G を 2 回)とキー操作。</summary>
internal sealed partial class MainForm
{
    private KeyboardHook? _keyboardHook;
    private PrefixMachine _prefix = new("G", 500, new KeyMap());
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private void SetupKeys()
    {
        RebuildPrefixMachine();
        _keyboardHook = new KeyboardHook
        {
            OnKeyDown = (key, ctrl, shift, alt) =>
            {
                if (_locked) return false; // ロック中はトリガーも効かない
                if (!_prefix.IsActive && HandleNumberKey(key)) return true;
                var r = _prefix.KeyDown(key.ToString(), ctrl, shift, alt, _clock.ElapsedMilliseconds);
                if (r.PrefixChanged || r.Action != PrefixAction.None)
                {
                    var action = r.Action;
                    BeginInvoke(() => OnPrefixResult(action));
                }
                return r.Decision == KeyDecision.Swallow;
            },
            OnKeyUp = key => !_locked && _prefix.KeyUp(key.ToString()) == KeyDecision.Swallow,
        };
        if (!_keyboardHook.Installed)
            SetHint("キーボードのフックを入れられませんでした。トリガーキーは使えません。ツールバーから操作してください。");
    }

    private void RebuildPrefixMachine()
    {
        _prefix = new PrefixMachine(_settings.TriggerKey, _settings.TriggerIntervalMs, new KeyMap(_settings.KeyBindings));
        UpdateTriggerLabel();
    }

    private void TeardownKeys() => _keyboardHook?.Dispose();

    /// <summary>ツールバーのボタンからトリガー待ちにする / やめる。</summary>
    private void TogglePrefixByMouse()
    {
        _prefix.SetActive(!_prefix.IsActive);
        UpdateTriggerLabel();
        // キーを受け取れるよう、ペインではなく ttmux 自身にフォーカスを置く
        if (_prefix.IsActive) _paneArea.Focus();
        else CurrentTab?.FocusedPane?.FocusTerminal();
    }

    private void OnPrefixResult(PrefixAction action)
    {
        UpdateTriggerLabel();
        if (action != PrefixAction.None && action != PrefixAction.Cancel) RunAction(action);
    }

    /// <summary>操作を実行する。キーからも、右クリックメニューやボタンからも呼ぶ。</summary>
    internal void RunAction(PrefixAction action)
    {
        var tab = CurrentTab;
        switch (action)
        {
            case PrefixAction.FocusLeft: MoveFocus(-1, 0); break;
            case PrefixAction.FocusRight: MoveFocus(1, 0); break;
            case PrefixAction.FocusUp: MoveFocus(0, -1); break;
            case PrefixAction.FocusDown: MoveFocus(0, 1); break;
            case PrefixAction.SwapLeft: SwapPane(-1, 0); break;
            case PrefixAction.SwapRight: SwapPane(1, 0); break;
            case PrefixAction.SwapUp: SwapPane(0, -1); break;
            case PrefixAction.SwapDown: SwapPane(0, 1); break;
            case PrefixAction.Zoom: ToggleZoom(); break;
            case PrefixAction.NextLayout: CycleLayout(); break;
            case PrefixAction.Launcher: OpenLauncher(); break;
            case PrefixAction.EmptyTab: AddEmptyTab(); break;
            case PrefixAction.Close:
                if (tab?.FocusedPane is { } p)
                {
                    SetHint($"{p.PaneName} を閉じます。");
                    p.Host.CloseChild();
                }
                break;
            case >= PrefixAction.Tab1 and <= PrefixAction.Tab9:
                var index = action - PrefixAction.Tab1;
                if (index < _tabs.Count) _tabBar.SelectedIndex = index;
                break;
            default:
                if (!RunMoreActions(action)) SetHint("この操作はまだ使えません。");
                break;
        }
        // 操作のあとは、選択中の Tera Term へキーボードを戻す
        if (action is not (PrefixAction.Launcher or PrefixAction.Close or PrefixAction.FindWindow or PrefixAction.ShowNumbers))
            CurrentTab?.FocusedPane?.FocusTerminal();
    }

    /// <summary>あとから足す操作の受け口。扱ったら true。</summary>
    private partial bool RunMoreActions(PrefixAction action);

    private void MoveFocus(int dx, int dy)
    {
        var tab = CurrentTab;
        if (tab == null || tab.Panes.Count < 2) return;
        // 浮かせたペインも含めて、いま見えている場所で隣を探す
        var boxes = tab.Panes.Select(p => new Box(p.Left, p.Top, p.Width, p.Height)).ToList();
        var next = PaneTiler.Neighbor(boxes, tab.FocusIndex, dx, dy);
        if (next >= 0) FocusPane(tab.Panes[next]);
    }

    private void SwapPane(int dx, int dy)
    {
        var tab = CurrentTab;
        if (tab?.LastLayout == null || tab.FocusedPane == null) return;
        if (tab.FocusedPane.IsFloating)
        {
            SetHint("浮かせたペインは入れ替えられません。見出しをドラッグして動かしてください。");
            return;
        }
        // タイルに並んでいるペインどうしで入れ替える
        var tiled = tab.Panes.Select((p, index) => (p, index)).Where(x => !x.p.IsFloating).Select(x => x.index).ToList();
        if (tiled.Count < 2) return;
        var i = tab.FocusIndex;
        var k = PaneTiler.Neighbor(tab.LastLayout.Panes, tiled.IndexOf(i), dx, dy);
        if (k < 0 || tiled[k] == i) return;
        var j = tiled[k];
        (tab.Panes[i], tab.Panes[j]) = (tab.Panes[j], tab.Panes[i]);
        tab.FocusIndex = j;
        RelayoutPanes();
        UpdatePaneDecorations();
    }

    private void UpdateTriggerLabel()
    {
        if (_prefix.IsActive)
        {
            _triggerLabel.Text = "トリガー待ち: 次のキーで操作(Esc で取り消し)";
            _triggerLabel.BackColor = Theme.Prefix;
            _triggerLabel.ForeColor = Color.White;
            _prefixButton.Checked = true;
        }
        else
        {
            _triggerLabel.Text = $"トリガー: Ctrl+{_settings.TriggerKey} を {_settings.TriggerIntervalMs}ms 以内に 2 回";
            _triggerLabel.BackColor = SystemColors.Control;
            _triggerLabel.ForeColor = Theme.Text;
            _prefixButton.Checked = false;
        }
    }

    /// <summary>ttmux 自身にフォーカスがあるとき(メモタブなど)のキー。フックが無いときの代わりにもなる。</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_keyboardHook is { Installed: true }) return base.ProcessCmdKey(ref msg, keyData);
        if (_prefix.IsActive)
        {
            var key = keyData & Keys.KeyCode;
            var r = _prefix.KeyDown(key.ToString(), (keyData & Keys.Control) != 0, (keyData & Keys.Shift) != 0, (keyData & Keys.Alt) != 0, _clock.ElapsedMilliseconds);
            _prefix.KeyUp(key.ToString());
            OnPrefixResult(r.Action);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
