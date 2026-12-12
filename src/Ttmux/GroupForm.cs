using Ttmux.Core.Hosts;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>グループ(場所や用途のまとまり)を作る・直す。名前、色、サブグループ。</summary>
internal sealed class GroupForm : Form
{
    private readonly HostsFile _file;
    private readonly HostGroup? _existing;
    private readonly TextBox _name = new() { Width = 240, PlaceholderText = "例: 本社" };
    private readonly Button _color = new() { Width = 64, Height = 26, FlatStyle = FlatStyle.Flat, Text = "" };
    private readonly ListBox _subs = new() { Width = 240, Height = 120, IntegralHeight = false };
    private readonly Label _error = new() { AutoSize = true, ForeColor = Color.Firebrick, Visible = false, Margin = new Padding(3, 6, 3, 0) };
    private readonly Dictionary<string, string> _renames = new(StringComparer.CurrentCultureIgnoreCase);
    private Color _picked;

    public GroupForm(HostsFile file, HostGroup? existing)
    {
        _file = file;
        _existing = existing;
        Text = existing == null ? "グループを作る" : "グループを編集";
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        _picked = ColorText.Parse(existing?.Color ?? HostsEdit.NextColor(file), Theme.Neutral);
        _name.Text = existing?.Name ?? "";
        if (existing != null) foreach (var s in existing.Subs) _subs.Items.Add(s);
        _color.Click += (_, _) => PickColor();
        PaintColor();

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        AddRow(grid, "名前", _name);
        AddRow(grid, "色", _color);
        var subButtons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        var add = new Button { Text = "追加…", AutoSize = true };
        var rename = new Button { Text = "名前を変える…", AutoSize = true };
        var remove = new Button { Text = "外す", AutoSize = true };
        add.Click += (_, _) => AddSub();
        rename.Click += (_, _) => RenameSub();
        remove.Click += (_, _) => { if (_subs.SelectedIndex >= 0) _subs.Items.RemoveAt(_subs.SelectedIndex); };
        _subs.DoubleClick += (_, _) => RenameSub();
        subButtons.Controls.Add(add);
        subButtons.Controls.Add(rename);
        subButtons.Controls.Add(remove);
        var subRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        subRow.Controls.Add(_subs);
        subRow.Controls.Add(subButtons);
        AddRow(grid, "サブグループ", subRow);
        var note = new Label
        {
            Text = "サブグループを外すと、そこにいたホストとマクロはグループの直下へ移ります。",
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

        var ok = new Button { Text = existing == null ? "作る" : "保存", DialogResult = DialogResult.OK, AutoSize = true };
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
    }

    /// <summary>作った、または直したグループ(OK のあと)。</summary>
    public HostGroup? Result { get; private set; }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult == DialogResult.OK && !Apply()) e.Cancel = true;
        base.OnFormClosing(e);
    }

    private static void AddRow(TableLayoutPanel grid, string caption, Control control)
    {
        grid.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 12, 3) }, 0, grid.RowCount);
        grid.Controls.Add(control, 1, grid.RowCount);
        grid.RowCount++;
    }

    private void PaintColor()
    {
        _color.BackColor = _picked;
        _color.FlatAppearance.BorderColor = Theme.Line;
    }

    private void PickColor()
    {
        using var dlg = new ColorDialog { Color = _picked, FullOpen = true, AnyColor = true };
        dlg.CustomColors = HostsEdit.Palette.Select(p => ColorText.Parse(p, Theme.Neutral)).Select(c => c.R | (c.G << 8) | (c.B << 16)).ToArray();
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _picked = dlg.Color;
        PaintColor();
    }

    private bool HasSub(string name, int except = -1) =>
        _subs.Items.Cast<string>().Where((_, i) => i != except).Any(s => string.Equals(s, name, StringComparison.CurrentCultureIgnoreCase));

    private void AddSub()
    {
        var name = TextPrompt.Ask(this, "サブグループを追加", "名前", "")?.Trim();
        if (string.IsNullOrEmpty(name) || HasSub(name)) return;
        _subs.Items.Add(name);
    }

    private void RenameSub()
    {
        if (_subs.SelectedItem is not string old) return;
        var name = TextPrompt.Ask(this, "サブグループの名前を変える", "新しい名前", old)?.Trim();
        if (string.IsNullOrEmpty(name) || name == old || HasSub(name, _subs.SelectedIndex)) return;
        _subs.Items[_subs.SelectedIndex] = name;
        // 最初の名前から付け替えられるように、元の名前で覚える
        var original = _renames.FirstOrDefault(r => r.Value == old).Key ?? old;
        _renames[original] = name;
    }

    private bool Apply()
    {
        var name = _name.Text.Trim();
        if (name.Length == 0)
        {
            ShowError("名前を入れてください。");
            return false;
        }
        var clash = HostsEdit.FindGroup(_file, name);
        if (clash != null && !ReferenceEquals(clash, _existing))
        {
            ShowError($"「{clash.Name}」というグループがもうあります。");
            return false;
        }
        var group = _existing;
        if (group == null)
        {
            group = new HostGroup { Name = name };
            _file.Groups.Add(group);
        }
        HostsEdit.UpdateGroup(_file, group, name, ColorText.ToText(_picked), _subs.Items.Cast<string>().ToList(), _renames);
        Result = group;
        return true;
    }

    private void ShowError(string message)
    {
        _error.Text = message;
        _error.Visible = true;
        _name.Focus();
    }
}
