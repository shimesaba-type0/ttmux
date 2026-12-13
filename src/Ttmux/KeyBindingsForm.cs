using Ttmux.Core.Input;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>トリガーのあとのキーの一覧と変更。押したキーをそのまま割り当てる。</summary>
internal sealed class KeyBindingsForm : Form
{
    private readonly Dictionary<PrefixAction, List<string>> _keys = new();
    private readonly ListView _list = new()
    {
        View = View.Details,
        FullRowSelect = true,
        MultiSelect = false,
        HideSelection = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
        Width = 460,
        Height = 420,
    };
    private readonly Label _status = new() { AutoSize = true, ForeColor = Theme.SubText, Margin = new Padding(3, 8, 3, 3) };
    private readonly string _trigger;
    private Font? _bold;
    private PrefixAction _capturing = PrefixAction.None;
    private bool _captureAdds;

    /// <summary>保存するときの形(既定と違う操作だけ)。</summary>
    public Dictionary<string, string> Result => KeyMap.ToOverrides(_keys.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value));

    public KeyBindingsForm(IReadOnlyDictionary<string, string> current, string triggerKey)
    {
        _trigger = triggerKey;
        Text = "トリガーのあとのキー";
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AppIcon.ApplyTo(this); // タスクバーにボタンが出るのでアイコンを揃える
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        _list.Columns.Add("操作", 270);
        _list.Columns.Add("キー", 170);
        var map = new KeyMap(current);
        foreach (var a in KeyMap.Editable)
        {
            _keys[a] = map.ChordsOf(a).ToList();
            _list.Items.Add(new ListViewItem(new[] { KeyMap.Label(a), "" }) { Tag = a });
        }
        RefreshRows();
        _list.DoubleClick += (_, _) => StartCapture(add: false);

        var change = Btn("キーを変える…", () => StartCapture(add: false));
        var add = Btn("キーを足す…", () => StartCapture(add: true));
        var remove = Btn("キーを外す", RemoveKeys);
        var reset = Btn("既定に戻す", ResetSelected);
        var resetAll = Btn("すべて既定に戻す", ResetAll);
        var side = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        foreach (var b in new[] { change, add, remove, reset, resetAll })
        {
            b.Width = 150;
            side.Controls.Add(b);
        }

        var ok = new Button { Text = "決める", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "やめる", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        CancelButton = cancel;

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        grid.Controls.Add(_list, 0, 0);
        grid.Controls.Add(side, 1, 0);
        grid.Controls.Add(_status, 0, 1);
        grid.SetColumnSpan(_status, 2);
        grid.Controls.Add(buttons, 0, 2);
        grid.SetColumnSpan(buttons, 2);
        Controls.Add(grid);
        ShowIdleStatus();
        if (_list.Items.Count > 0) _list.Items[0].Selected = true;
    }

    private static Button Btn(string text, Action onClick)
    {
        var b = new Button { Text = text, AutoSize = false, Height = 28 };
        b.Click += (_, _) => onClick();
        return b;
    }

    private PrefixAction Selected => _list.SelectedItems.Count == 0 ? PrefixAction.None : (PrefixAction)_list.SelectedItems[0].Tag!;

    private void RefreshRows()
    {
        foreach (ListViewItem item in _list.Items)
        {
            var a = (PrefixAction)item.Tag!;
            var keys = _keys[a];
            item.SubItems[1].Text = keys.Count == 0 ? "(なし)" : string.Join("  /  ", keys.Select(KeyMap.Display));
            var isDefault = KeyMap.ToOverrides(new Dictionary<PrefixAction, IReadOnlyList<string>> { [a] = keys }).Count == 0;
            item.Font = isDefault ? _list.Font : (_bold ??= new Font(_list.Font, FontStyle.Bold));
        }
    }

    private void ShowIdleStatus()
    {
        _status.ForeColor = Theme.SubText;
        _status.Text = $"Ctrl+{_trigger} を 2 回押したあとに押すキーです。太字は既定から変えたものです。\r\n"
            + "行をダブルクリックするか「キーを変える…」を押して、割り当てたいキーを押してください。";
    }

    private void StartCapture(bool add)
    {
        var a = Selected;
        if (a == PrefixAction.None) return;
        _capturing = a;
        _captureAdds = add;
        _status.ForeColor = Theme.Prefix;
        _status.Text = $"「{KeyMap.Label(a)}」に{(add ? "足す" : "割り当てる")}キーを押してください。\r\n"
            + "Shift との組み合わせも使えます。Esc でやめます。";
        _list.Focus();
    }

    private void EndCapture(string? message = null)
    {
        _capturing = PrefixAction.None;
        ShowIdleStatus();
        if (message != null)
        {
            _status.ForeColor = Theme.Prefix;
            _status.Text = message;
        }
    }

    /// <summary>キーを待っているあいだは、矢印や Enter も含めてここで受け取る。</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_capturing == PrefixAction.None) return base.ProcessCmdKey(ref msg, keyData);
        var code = keyData & Keys.KeyCode;
        if (code is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LShiftKey or Keys.RShiftKey
            or Keys.LControlKey or Keys.RControlKey or Keys.LMenu or Keys.RMenu or Keys.LWin or Keys.RWin)
            return true;
        if (code == Keys.Escape && (keyData & Keys.Modifiers) == Keys.None)
        {
            EndCapture();
            return true;
        }
        if ((keyData & (Keys.Control | Keys.Alt)) != 0)
        {
            EndCapture("Ctrl や Alt との組み合わせは使えません。キーだけか、Shift との組み合わせにしてください。");
            return true;
        }
        var chord = KeyMap.Normalize(((keyData & Keys.Shift) != 0 ? "Shift+" : "") + code);
        Assign(_capturing, chord, _captureAdds);
        return true;
    }

    private void Assign(PrefixAction action, string chord, bool add)
    {
        var shown = KeyMap.Display(chord);
        var owner = _keys.FirstOrDefault(p => p.Key != action && p.Value.Contains(chord, StringComparer.OrdinalIgnoreCase)).Key;
        if (owner != PrefixAction.None)
        {
            var answer = MessageBox.Show(this,
                $"「{shown}」は「{KeyMap.Label(owner)}」で使っています。\r\n「{KeyMap.Label(action)}」に付け替えますか?",
                "キーが重なっています", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
            {
                EndCapture();
                return;
            }
            _keys[owner].RemoveAll(c => string.Equals(c, chord, StringComparison.OrdinalIgnoreCase));
        }
        var list = _keys[action];
        if (!add) list.Clear();
        if (!list.Contains(chord, StringComparer.OrdinalIgnoreCase)) list.Add(chord);
        RefreshRows();
        var moved = owner != PrefixAction.None ? $"「{KeyMap.Label(owner)}」からは外しました。" : "";
        EndCapture($"「{KeyMap.Label(action)}」を「{shown}」にしました。{moved}");
    }

    private void RemoveKeys()
    {
        var a = Selected;
        if (a == PrefixAction.None) return;
        _keys[a].Clear();
        RefreshRows();
    }

    private void ResetSelected()
    {
        var a = Selected;
        if (a == PrefixAction.None) return;
        var def = KeyMap.Defaults.TryGetValue(a, out var d) ? d.Split('|').Select(KeyMap.Normalize).ToList() : new List<string>();
        foreach (var chord in def)
            foreach (var (other, list) in _keys)
                if (other != a) list.RemoveAll(c => string.Equals(c, chord, StringComparison.OrdinalIgnoreCase));
        _keys[a] = def;
        RefreshRows();
    }

    private void ResetAll()
    {
        var map = new KeyMap();
        foreach (var a in KeyMap.Editable) _keys[a] = map.ChordsOf(a).ToList();
        RefreshRows();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _bold?.Dispose();
        base.Dispose(disposing);
    }
}
