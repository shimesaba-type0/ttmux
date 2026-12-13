using System.Net;
using Ttmux.Core.View;
using Ttmux.Ui;

namespace Ttmux.ViewWindow;

/// <summary>view を手でつなぐとき用に、本体が待っているアドレス・ポートと合言葉を見せる。</summary>
internal sealed class ViewInfoForm : Form
{
    public ViewInfoForm(IPEndPoint endpoint, string token)
    {
        Text = "view の接続先と合言葉";
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AppIcon.ApplyTo(this); // タスクバーにボタンが出るのでアイコンを揃える
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var grid = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill };
        var address = ViewEndpoints.ConnectAddressFor(endpoint.Address).ToString();
        AddRow(grid, "アドレス", address);
        AddRow(grid, "ポート", endpoint.Port.ToString());
        AddRow(grid, "合言葉", token);
        var warn = ViewEndpoints.IsReachableFromOthers(endpoint.Address)
            ? $"\r\n{endpoint.Address} で待っているので、同じネットワークの他の PC からもつなげます。通信は暗号化されません。"
            : "";
        var note = new Label
        {
            Text = "別のウィンドウで ttmux.exe --view を起動し、この 3 つを入れるとつながります。\r\n合言葉は ttmux を起動するたびに変わります。人に見せないでください。" + warn,
            AutoSize = true,
            ForeColor = warn.Length > 0 ? Color.Firebrick : Theme.SubText,
            Margin = new Padding(3, 8, 3, 8),
        };
        grid.Controls.Add(note, 0, grid.RowCount);
        grid.SetColumnSpan(note, 3);
        grid.RowCount++;

        var close = new Button { Text = "閉じる", DialogResult = DialogResult.OK, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true };
        buttons.Controls.Add(close);
        AcceptButton = close;
        CancelButton = close;

        var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        root.Controls.Add(grid);
        root.Controls.Add(buttons);
        Controls.Add(root);
    }

    private static void AddRow(TableLayoutPanel grid, string label, string value)
    {
        var row = grid.RowCount++;
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 8, 3) }, 0, row);
        var box = new TextBox { Text = value, ReadOnly = true, Width = 340 };
        grid.Controls.Add(box, 1, row);
        var copy = new Button { Text = "コピー", AutoSize = true };
        copy.Click += (_, _) => Clipboard.SetText(value);
        grid.Controls.Add(copy, 2, row);
    }
}
