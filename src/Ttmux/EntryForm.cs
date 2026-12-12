using Ttmux.Core.Hosts;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>
/// ホスト(接続するマクロ)と、マクロ(操作を自動化する)の登録・編集。
/// マクロのファイルを選び、名前・グループ・タグを付ける。OK で hosts.json の中身を書き換える(保存は呼び出し側)。
/// </summary>
internal sealed class EntryForm : Form
{
    private readonly HostsFile _file;
    private readonly string _macroFolder;
    private readonly object? _existing;
    private readonly RadioButton _kindHost = new() { Text = "ホスト(ssh などへ接続するマクロ)", AutoSize = true };
    private readonly RadioButton _kindMacro = new() { Text = "マクロ(つないだあとの操作を自動化する)", AutoSize = true };
    private readonly TextBox _path = new() { Width = 380, PlaceholderText = "接続や操作を書いた .ttl" };
    private readonly Button _browse = new() { Text = "参照…", AutoSize = true };
    private readonly CheckBox _useHost = new() { Text = "マクロを使わず、ホスト名でつなぐ", AutoSize = true };
    private readonly TextBox _host = new() { Width = 240, PlaceholderText = "例: 192.168.0.10" };
    private readonly TextBox _args = new() { Width = 380, PlaceholderText = "例: /ssh2 /auth=publickey /user=admin" };
    private readonly TextBox _name = new() { Width = 240 };
    private readonly ComboBox _group = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 180 };
    private readonly ComboBox _sub = new() { DropDownStyle = ComboBoxStyle.DropDown, Width = 180 };
    private readonly TextBox _tags = new() { Width = 380, PlaceholderText = "例: cisco, コア, 本社(「,」か空白で区切る)" };
    private readonly ComboBox _env = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
    private readonly Label _error = new() { AutoSize = true, ForeColor = Color.Firebrick, Visible = false, Margin = new Padding(3, 6, 3, 0) };
    private readonly List<Control> _hostOnly = new();
    private readonly List<Control> _macroPathRow = new();
    private readonly List<Control> _hostNameRows = new();
    private bool _nameTouched;
    private bool _askedForFile;

    /// <summary>新しく登録するとき。kind と、置きたいグループ・サブグループ・マクロを渡す。</summary>
    public EntryForm(HostsFile file, string macroFolder, LaunchKind kind, string? group, string? sub, string? macroPath)
        : this(file, macroFolder, null)
    {
        (kind == LaunchKind.Automation ? _kindMacro : _kindHost).Checked = true;
        _group.Text = group ?? "";
        FillSubs();
        _sub.Text = sub ?? "";
        if (macroPath != null)
        {
            _path.Text = macroPath;
            _name.Text = Path.GetFileNameWithoutExtension(macroPath);
        }
        _env.SelectedIndex = 0;
        Text = kind == LaunchKind.Automation ? "マクロを登録" : "ホストを登録";
        UpdateKind();
    }

    /// <summary>登録を編集するとき。existing は HostEntry か MacroEntry。</summary>
    public EntryForm(HostsFile file, string macroFolder, object? existing)
    {
        _file = file;
        _macroFolder = macroFolder;
        _existing = existing;
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        foreach (var g in file.Groups) _group.Items.Add(g.Name);
        _env.Items.Add("(なし)");
        foreach (var e in file.Environments) _env.Items.Add(e.Name);

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        var kindBox = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        kindBox.Controls.Add(_kindHost);
        kindBox.Controls.Add(_kindMacro);
        AddRow(grid, "種類", kindBox);

        var pathRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        pathRow.Controls.Add(_path);
        pathRow.Controls.Add(_browse);
        _macroPathRow.AddRange(AddRow(grid, "マクロのファイル", pathRow));
        _hostOnly.AddRange(AddRow(grid, "", _useHost));
        var hostRows = AddRow(grid, "ホスト名", _host).Concat(AddRow(grid, "Tera Term に渡す引数", _args)).ToList();
        _hostNameRows.AddRange(hostRows);
        _hostOnly.AddRange(hostRows);
        AddRow(grid, "名前", _name);
        var groupRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        groupRow.Controls.Add(_group);
        groupRow.Controls.Add(new Label { Text = "›", AutoSize = true, Margin = new Padding(4, 6, 4, 0), ForeColor = Theme.SubText });
        groupRow.Controls.Add(_sub);
        AddRow(grid, "グループ › サブグループ", groupRow);
        AddRow(grid, "タグ", _tags);
        _hostOnly.AddRange(AddRow(grid, "環境(Tera Term の色)", _env));
        var note = new Label
        {
            Text = "グループは一覧から選ぶか、新しい名前を打てばその場で作ります(サブグループは空でもかまいません)。\r\n" +
                   "マクロのフォルダーの中のファイルは、フォルダーからの位置で覚えます。",
            AutoSize = true,
            ForeColor = Theme.SubText,
            Margin = new Padding(3, 8, 3, 0),
        };
        grid.Controls.Add(note, 0, grid.RowCount);
        grid.SetColumnSpan(note, 2);
        grid.RowCount++;
        grid.Controls.Add(_error, 0, grid.RowCount);
        grid.SetColumnSpan(_error, 2);
        grid.RowCount++;

        var ok = new Button { Text = "登録", DialogResult = DialogResult.OK, AutoSize = true };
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

        _kindHost.CheckedChanged += (_, _) => UpdateKind();
        _useHost.CheckedChanged += (_, _) => UpdateKind();
        _browse.Click += (_, _) => BrowseMacro();
        _name.TextChanged += (_, _) => { if (_name.Focused) _nameTouched = true; };
        _path.TextChanged += (_, _) =>
        {
            if (!_nameTouched && _path.Text.Trim().Length > 0) _name.Text = Path.GetFileNameWithoutExtension(_path.Text.Trim().Trim('"'));
        };
        _group.TextChanged += (_, _) => FillSubs();

        switch (existing)
        {
            case HostEntry h:
                Text = "ホストの登録を編集";
                _kindHost.Checked = true;
                _name.Text = h.Name;
                _path.Text = HostCatalog.ResolveMacro(h.Macro, macroFolder) ?? "";
                _useHost.Checked = string.IsNullOrWhiteSpace(h.Macro) && !string.IsNullOrWhiteSpace(h.Host);
                _host.Text = h.Host ?? "";
                _args.Text = h.Args ?? "";
                _group.Text = h.Group ?? "";
                FillSubs();
                _sub.Text = h.Sub ?? "";
                _tags.Text = HostsEdit.FormatTags(h.Tags);
                _env.SelectedIndex = Math.Max(0, _env.Items.IndexOf(h.Env ?? ""));
                _nameTouched = true;
                break;
            case MacroEntry m:
                Text = "マクロの登録を編集";
                _kindMacro.Checked = true;
                _name.Text = m.Name;
                _path.Text = HostCatalog.ResolveMacro(m.Macro, macroFolder) ?? "";
                _group.Text = m.Group ?? "";
                FillSubs();
                _sub.Text = m.Sub ?? "";
                _tags.Text = HostsEdit.FormatTags(m.Tags);
                _env.SelectedIndex = 0;
                _nameTouched = true;
                break;
        }
        UpdateKind();
    }

    /// <summary>登録したホストかマクロ(OK のあと)。</summary>
    public object? Result { get; private set; }

    /// <summary>新しく登録するときは、開いたらすぐマクロのファイルを選ぶ画面を出す。</summary>
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_existing == null && !_askedForFile && _path.Text.Length == 0 && !_useHost.Checked)
        {
            _askedForFile = true;
            BeginInvoke(BrowseMacro);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult == DialogResult.OK && !Apply()) e.Cancel = true;
        base.OnFormClosing(e);
    }

    private static Control[] AddRow(TableLayoutPanel grid, string caption, Control control)
    {
        var label = new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 12, 3) };
        grid.Controls.Add(label, 0, grid.RowCount);
        grid.Controls.Add(control, 1, grid.RowCount);
        grid.RowCount++;
        return new[] { label, control };
    }

    private bool IsHost => _kindHost.Checked;

    private void UpdateKind()
    {
        foreach (var c in _hostOnly) c.Visible = IsHost;
        foreach (var c in _hostNameRows) c.Visible = IsHost && _useHost.Checked;
        foreach (var c in _macroPathRow) c.Visible = !(IsHost && _useHost.Checked);
    }

    private void FillSubs()
    {
        var keep = _sub.Text;
        _sub.Items.Clear();
        if (HostsEdit.FindGroup(_file, _group.Text) is { } g)
            foreach (var s in g.Subs) _sub.Items.Add(s);
        _sub.Text = keep;
    }

    private void BrowseMacro()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "マクロのファイルを選ぶ",
            Filter = "Tera Term マクロ (*.ttl)|*.ttl|すべてのファイル (*.*)|*.*",
        };
        var current = _path.Text.Trim().Trim('"');
        if (current.Length > 0 && Directory.Exists(Path.GetDirectoryName(current))) dlg.InitialDirectory = Path.GetDirectoryName(current);
        else if (Directory.Exists(_macroFolder)) dlg.InitialDirectory = _macroFolder;
        if (dlg.ShowDialog(this) == DialogResult.OK) _path.Text = dlg.FileName;
    }

    private void ShowError(string message, Control focus)
    {
        _error.Text = message;
        _error.Visible = true;
        focus.Focus();
    }

    /// <summary>入力を確かめて、hosts.json の中身へ書き込む。</summary>
    private bool Apply()
    {
        var name = _name.Text.Trim();
        var useHost = IsHost && _useHost.Checked;
        var path = _path.Text.Trim().Trim('"');
        if (!useHost)
        {
            if (path.Length == 0) { ShowError("マクロのファイルを選んでください。", _path); return false; }
            if (!File.Exists(path)) { ShowError("そのマクロのファイルが見つかりません。", _path); return false; }
        }
        else if (_host.Text.Trim().Length == 0)
        {
            ShowError("ホスト名を入れてください。", _host);
            return false;
        }
        if (name.Length == 0) { ShowError("名前を入れてください。", _name); return false; }
        if (HostsEdit.NameConflict(_file, name, _existing) is { } conflict) { ShowError(conflict + "別の名前にしてください。", _name); return false; }

        var group = _group.Text.Trim();
        var sub = group.Length == 0 ? "" : _sub.Text.Trim();
        HostsEdit.EnsureGroup(_file, group, sub);
        group = HostsEdit.FindGroup(_file, group)?.Name ?? "";
        if (sub.Length > 0) sub = HostsEdit.FindGroup(_file, group)!.Subs.First(s => string.Equals(s, sub, StringComparison.CurrentCultureIgnoreCase));
        var stored = useHost ? null : HostsEdit.StoreMacroPath(path, _macroFolder);
        var tags = HostsEdit.ParseTags(_tags.Text);

        // 種類を変えたら、前のほうから外す
        if (_existing is HostEntry oldHost && !IsHost) _file.Hosts.Remove(oldHost);
        if (_existing is MacroEntry oldMacro && IsHost) _file.Macros.Remove(oldMacro);

        if (IsHost)
        {
            var h = _existing as HostEntry ?? new HostEntry();
            var hadMacro = !string.IsNullOrWhiteSpace(h.Macro);
            h.Name = name;
            h.Macro = stored;
            if (useHost)
            {
                h.Host = _host.Text.Trim();
                h.Args = _args.Text.Trim().Length > 0 ? _args.Text.Trim() : null;
            }
            else if (!hadMacro)
            {
                // ホスト名でつないでいたのをマクロに変えたときだけ消す(マクロと併せて書いてあった値は残す)
                h.Host = null;
                h.Args = null;
            }
            h.Group = group.Length == 0 ? null : group;
            h.Sub = sub.Length == 0 ? null : sub;
            h.Tags = tags;
            h.Env = _env.SelectedIndex > 0 ? (string)_env.SelectedItem! : null;
            if (!_file.Hosts.Contains(h)) _file.Hosts.Add(h);
            Result = h;
        }
        else
        {
            var m = _existing as MacroEntry ?? new MacroEntry();
            m.Name = name;
            m.Macro = stored!;
            m.Group = group.Length == 0 ? null : group;
            m.Sub = sub.Length == 0 ? null : sub;
            m.Tags = tags;
            if (!_file.Macros.Contains(m)) _file.Macros.Add(m);
            Result = m;
        }
        return true;
    }
}
