using Ttmux.Core.Config;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>設定ダイアログ。Tera Term の場所、マクロのフォルダー、エディタ、トリガーを変える。</summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly TextBox _teraTerm = new() { Width = 360 };
    private readonly TextBox _macroFolder = new() { Width = 360 };
    private readonly TextBox _ini = new() { Width = 360, PlaceholderText = "空なら自動で探す" };
    private readonly TextBox _editor = new() { Width = 360 };
    private readonly ComboBox _triggerKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly NumericUpDown _interval = new() { Minimum = 150, Maximum = 2000, Increment = 50, Width = 80 };
    private readonly CheckBox _menuBar = new() { Text = "ペインの中に Tera Term のメニューバーを出す", AutoSize = true };
    private readonly Label _keysNote = new() { AutoSize = true, ForeColor = Theme.SubText, Anchor = AnchorStyles.Left };
    private Dictionary<string, string> _bindings;

    public SettingsForm(AppSettings settings)
    {
        _settings = settings;
        _bindings = new Dictionary<string, string>(settings.KeyBindings);
        Text = "設定";
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        foreach (var k in new[] { "G", "Q", "T", "B", "A", "Y", "J" }) _triggerKey.Items.Add($"Ctrl+{k}");

        var grid = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill };
        AddRow(grid, "Tera Term の場所", _teraTerm, Browse(_teraTerm, file: true, "ttermpro.exe|ttermpro.exe|実行ファイル (*.exe)|*.exe"));
        AddRow(grid, "Tera Term の設定ファイル", _ini, Browse(_ini, file: true, "TERATERM.INI|*.ini|すべてのファイル (*.*)|*.*"));
        AddRow(grid, "マクロのフォルダー", _macroFolder, Browse(_macroFolder, file: false, ""));
        AddRow(grid, "マクロ編集に使うエディタ", _editor, Browse(_editor, file: true, "実行ファイル (*.exe)|*.exe"));
        AddRow(grid, "トリガーキー(2 回押し)", _triggerKey, null);
        AddRow(grid, "2 回押しの間隔(ミリ秒)", _interval, null);
        var keysButton = new Button { Text = "キーの一覧と変更…", AutoSize = true };
        keysButton.Click += (_, _) => EditKeys();
        var keysRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        keysRow.Controls.Add(keysButton);
        keysRow.Controls.Add(_keysNote);
        AddRow(grid, "トリガーのあとのキー", keysRow, null);
        AddRow(grid, "メニューバー", _menuBar, null);
        UpdateKeysNote();
        var note = new Label
        {
            Text = "トリガーキーを 1 回だけ押したときは、ふつうに端末へ届きます。\r\n既定のエディタはメモ帳です。\r\n色を付けるときは、Tera Term の設定ファイルを写して色だけ変えたものを使います(元のファイルは変えません)。",
            AutoSize = true,
            ForeColor = Theme.SubText,
            Margin = new Padding(3, 8, 3, 8),
        };
        grid.Controls.Add(note, 0, grid.RowCount);
        grid.SetColumnSpan(note, 3);
        grid.RowCount++;

        var ok = new Button { Text = "保存", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "やめる", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        root.Controls.Add(grid);
        root.Controls.Add(buttons);
        Controls.Add(root);

        _teraTerm.Text = settings.TeraTermPath;
        _macroFolder.Text = settings.MacroFolder;
        _ini.Text = settings.TeraTermIniPath;
        _editor.Text = settings.EditorPath;
        var idx = _triggerKey.Items.IndexOf($"Ctrl+{settings.TriggerKey}");
        _triggerKey.SelectedIndex = idx >= 0 ? idx : 0;
        _interval.Value = Math.Clamp(settings.TriggerIntervalMs, 150, 2000);
        _menuBar.Checked = settings.ShowTeraTermMenuBar;

        ok.Click += (_, _) => Apply();
    }

    private void Apply()
    {
        _settings.TeraTermPath = _teraTerm.Text.Trim().Trim('"');
        _settings.MacroFolder = _macroFolder.Text.Trim().Trim('"');
        _settings.TeraTermIniPath = _ini.Text.Trim().Trim('"');
        _settings.EditorPath = _editor.Text.Trim().Trim('"');
        _settings.TriggerKey = ((string)_triggerKey.SelectedItem!).Replace("Ctrl+", "");
        _settings.TriggerIntervalMs = (int)_interval.Value;
        _settings.KeyBindings = _bindings;
        _settings.ShowTeraTermMenuBar = _menuBar.Checked;
        _settings.Normalize();
    }

    private void EditKeys()
    {
        var trigger = ((string?)_triggerKey.SelectedItem ?? "Ctrl+G").Replace("Ctrl+", "");
        using var dlg = new KeyBindingsForm(_bindings, trigger);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _bindings = dlg.Result;
        UpdateKeysNote();
    }

    private void UpdateKeysNote() =>
        _keysNote.Text = _bindings.Count == 0 ? "既定のまま" : $"{_bindings.Count} 個の操作を既定から変えています";

    private static void AddRow(TableLayoutPanel grid, string label, Control input, Control? extra)
    {
        var row = grid.RowCount++;
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 8, 3) }, 0, row);
        grid.Controls.Add(input, 1, row);
        if (extra != null) grid.Controls.Add(extra, 2, row);
    }

    private static Button Browse(TextBox target, bool file, string filter)
    {
        var b = new Button { Text = "参照…", AutoSize = true };
        b.Click += (_, _) =>
        {
            if (file)
            {
                using var dlg = new OpenFileDialog { Filter = filter, CheckFileExists = true };
                if (File.Exists(target.Text)) dlg.FileName = target.Text;
                if (dlg.ShowDialog() == DialogResult.OK) target.Text = dlg.FileName;
            }
            else
            {
                using var dlg = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "マクロのフォルダー" };
                if (Directory.Exists(target.Text)) dlg.SelectedPath = target.Text;
                if (dlg.ShowDialog() == DialogResult.OK) target.Text = dlg.SelectedPath;
            }
        };
        return b;
    }
}
