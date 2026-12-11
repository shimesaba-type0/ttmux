namespace Ttmux.Ui;

/// <summary>1 行の文字を入れてもらう小さなダイアログ。</summary>
internal static class TextPrompt
{
    public static string? Ask(IWin32Window owner, string title, string label, string initial)
    {
        using var f = new Form
        {
            Text = title,
            Font = Theme.UiFont(),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ShowInTaskbar = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12),
        };
        var box = new TextBox { Text = initial, Width = 320 };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "やめる", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        root.Controls.Add(new Label { Text = label, AutoSize = true });
        root.Controls.Add(box);
        root.Controls.Add(buttons);
        f.Controls.Add(root);
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        f.Shown += (_, _) => box.SelectAll();
        return f.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
    }
}
