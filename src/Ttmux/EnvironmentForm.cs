using Ttmux.Core.Hosts;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>環境(本番・検証・開発など)の一覧。追加・編集・削除する。OK で hosts.json に書く。</summary>
internal sealed class EnvironmentForm : Form
{
    private readonly HostsFile _file;
    private readonly ListBox _list = new() { Width = 300, Height = 180, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed };

    public EnvironmentForm(HostsFile file, string? select)
    {
        _file = file;
        Text = "環境を編集";
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        _list.ItemHeight = Font.Height + 10;
        _list.DrawItem += DrawEnvironment;
        _list.DoubleClick += (_, _) => EditSelected();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete) DeleteSelected();
            else if (e.KeyCode == Keys.F2) EditSelected();
        };

        var add = new Button { Text = "追加…", AutoSize = true };
        var edit = new Button { Text = "編集…", AutoSize = true };
        var delete = new Button { Text = "削除…", AutoSize = true };
        add.Click += (_, _) => Add();
        edit.Click += (_, _) => EditSelected();
        delete.Click += (_, _) => DeleteSelected();
        var side = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        side.Controls.Add(add);
        side.Controls.Add(edit);
        side.Controls.Add(delete);

        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row.Controls.Add(_list);
        row.Controls.Add(side);

        var note = new Label
        {
            Text = "ホストを開くときの Tera Term の文字色と背景色を、環境ごとに決めます。\r\n削除しても、使っていたホストは消えません(環境なしになります)。",
            AutoSize = true,
            ForeColor = Theme.SubText,
            Margin = new Padding(3, 8, 3, 0),
        };

        var ok = new Button { Text = "保存", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "やめる", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;

        var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        root.Controls.Add(row);
        root.Controls.Add(note);
        root.Controls.Add(buttons);
        Controls.Add(root);

        Reload(HostsEdit.FindEnvironment(file, select));
    }

    private HostEnvironment? Selected => _list.SelectedItem as HostEnvironment;

    private void Reload(HostEnvironment? select)
    {
        _list.Items.Clear();
        foreach (var e in _file.Environments) _list.Items.Add(e);
        if (select != null) _list.SelectedItem = select;
        else if (_list.Items.Count > 0) _list.SelectedIndex = 0;
    }

    private void DrawEnvironment(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || _list.Items[e.Index] is not HostEnvironment env) return;
        var swatch = new Rectangle(e.Bounds.Left + 4, e.Bounds.Top + 3, 64, e.Bounds.Height - 6);
        using (var bg = new SolidBrush(ColorText.Parse(env.Bg, Color.Black))) e.Graphics.FillRectangle(bg, swatch);
        TextRenderer.DrawText(e.Graphics, "Aa", Font, swatch, ColorText.Parse(env.Fg, Color.White), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        var count = HostsEdit.CountEnvironment(_file, env.Name);
        var text = count > 0 ? $"{env.Name}({count} 台)" : env.Name;
        var area = new Rectangle(swatch.Right + 8, e.Bounds.Top, e.Bounds.Right - swatch.Right - 8, e.Bounds.Height);
        TextRenderer.DrawText(e.Graphics, text, Font, area, e.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }

    private void Add()
    {
        using var dlg = new EnvironmentEditForm(_file, null);
        if (dlg.ShowDialog(this) == DialogResult.OK) Reload(dlg.Result);
    }

    private void EditSelected()
    {
        if (Selected is not { } env) return;
        using var dlg = new EnvironmentEditForm(_file, env);
        if (dlg.ShowDialog(this) == DialogResult.OK) Reload(env);
    }

    private void DeleteSelected()
    {
        if (Selected is not { } env) return;
        var count = HostsEdit.CountEnvironment(_file, env.Name);
        var text = count == 0
            ? $"環境「{env.Name}」を削除します。"
            : $"環境「{env.Name}」は {count} 台のホストが使っています。\r\n削除すると、そのホストは環境なしになり、環境の色が付かなくなります(ホストは消えません)。\r\n\r\n削除しますか?";
        if (MessageBox.Show(this, text, "環境を削除", MessageBoxButtons.OKCancel, count == 0 ? MessageBoxIcon.Question : MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        var index = _list.SelectedIndex;
        HostsEdit.DeleteEnvironment(_file, env);
        Reload(null);
        if (_list.Items.Count > 0) _list.SelectedIndex = Math.Min(index, _list.Items.Count - 1);
    }
}

/// <summary>環境 1 つの名前と色。</summary>
internal sealed class EnvironmentEditForm : Form
{
    private readonly HostsFile _file;
    private readonly HostEnvironment? _existing;
    private readonly TextBox _name = new() { Width = 200, PlaceholderText = "例: 本番" };
    private readonly Button _fg = new() { Text = "文字色…", AutoSize = true };
    private readonly Button _bg = new() { Text = "背景色…", AutoSize = true };
    private readonly Label _preview = new() { Size = new Size(200, 40), TextAlign = ContentAlignment.MiddleCenter, Text = "user@host:~$ ls", Margin = new Padding(3, 6, 3, 3) };
    private readonly Label _error = new() { AutoSize = true, ForeColor = Color.Firebrick, Visible = false, Margin = new Padding(3, 6, 3, 0) };
    private Color _fgColor;
    private Color _bgColor;

    public EnvironmentEditForm(HostsFile file, HostEnvironment? existing)
    {
        _file = file;
        _existing = existing;
        Text = existing == null ? "環境を追加" : "環境を編集";
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        _name.Text = existing?.Name ?? "";
        _fgColor = ColorText.Parse(existing?.Fg ?? "#FFFFFF", Color.White);
        _bgColor = ColorText.Parse(existing?.Bg ?? "#202020", Color.Black);
        _preview.Font = new Font(FontFamily.GenericMonospace, Font.SizeInPoints);
        _fg.Click += (_, _) => Pick(true);
        _bg.Click += (_, _) => Pick(false);
        PaintPreview();

        var colors = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        colors.Controls.Add(_fg);
        colors.Controls.Add(_bg);

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        AddRow(grid, "名前", _name);
        AddRow(grid, "色", colors);
        AddRow(grid, "見本", _preview);
        grid.Controls.Add(_error, 0, grid.RowCount);
        grid.SetColumnSpan(_error, 2);
        grid.RowCount++;

        var ok = new Button { Text = existing == null ? "追加" : "保存", DialogResult = DialogResult.OK, AutoSize = true };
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

    /// <summary>追加した、または直した環境(OK のあと)。</summary>
    public HostEnvironment? Result { get; private set; }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult == DialogResult.OK && !Apply()) e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _preview.Font?.Dispose();
        base.Dispose(disposing);
    }

    private static void AddRow(TableLayoutPanel grid, string caption, Control control)
    {
        grid.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 12, 3) }, 0, grid.RowCount);
        grid.Controls.Add(control, 1, grid.RowCount);
        grid.RowCount++;
    }

    private void PaintPreview()
    {
        _preview.ForeColor = _fgColor;
        _preview.BackColor = _bgColor;
    }

    private void Pick(bool fg)
    {
        using var dlg = new ColorDialog { Color = fg ? _fgColor : _bgColor, FullOpen = true, AnyColor = true };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (fg) _fgColor = dlg.Color;
        else _bgColor = dlg.Color;
        PaintPreview();
    }

    private bool Apply()
    {
        var name = _name.Text.Trim();
        var error = HostsEdit.SaveEnvironment(_file, _existing, name, ColorText.ToText(_fgColor), ColorText.ToText(_bgColor));
        if (error != null)
        {
            _error.Text = error;
            _error.Visible = true;
            _name.Focus();
            return false;
        }
        Result = _existing ?? HostsEdit.FindEnvironment(_file, name);
        return true;
    }
}
