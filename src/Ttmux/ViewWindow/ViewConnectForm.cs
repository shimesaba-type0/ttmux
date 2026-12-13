using Ttmux.Ui;

namespace Ttmux.ViewWindow;

/// <summary>つなぎ先と合言葉を手で入れる画面。IP とポートを自分で決めているときに使う。</summary>
internal sealed class ViewConnectForm : Form
{
    private readonly TextBox _host = new() { Width = 200 };
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Width = 90 };
    private readonly TextBox _token = new() { Width = 320, UseSystemPasswordChar = true };

    public ViewConnectForm(string? host, int? port, string? token)
    {
        Text = "ttmux view: つなぎ先";
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AppIcon.ApplyTo(this); // タスクバーにボタンが出るのでアイコンを揃える
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        _host.Text = host ?? "127.0.0.1";
        _port.Value = port ?? 47210;
        _token.Text = token ?? "";

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        AddRow(grid, "ttmux のアドレス", _host);
        AddRow(grid, "ポート", _port);
        AddRow(grid, "合言葉", _token);
        var note = new Label
        {
            Text = "アドレス、ポート、合言葉は ttmux 本体のツールバーの「view」→「view の接続先と合言葉…」で確かめられます。",
            AutoSize = true,
            ForeColor = Theme.SubText,
            Margin = new Padding(3, 8, 3, 8),
        };
        grid.Controls.Add(note, 0, grid.RowCount);
        grid.SetColumnSpan(note, 2);
        grid.RowCount++;

        var ok = new Button { Text = "つなぐ", DialogResult = DialogResult.OK, AutoSize = true };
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

        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK) return;
            if (Host.Length > 0 && Token.Length > 0) return;
            MessageBox.Show(this, "アドレスと合言葉を入れてください。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            e.Cancel = true;
        };
    }

    public string Host => _host.Text.Trim().Trim('[', ']');
    public int Port => (int)_port.Value;
    public string Token => _token.Text.Trim();

    private static void AddRow(TableLayoutPanel grid, string label, Control input)
    {
        var row = grid.RowCount++;
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 8, 3) }, 0, row);
        grid.Controls.Add(input, 1, row);
    }
}
