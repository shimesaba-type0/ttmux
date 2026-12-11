using Ttmux.Ui;

namespace Ttmux;

/// <summary>ウィンドウを探す候補 1 件。</summary>
internal sealed record FindTarget(string Name, string Location, Color Color, Action Go);

/// <summary>
/// ウィンドウを探す(トリガーのあと w)。全タブと切り離したウィンドウを名前で検索し、選ぶとそこへ移って光らせる。
/// </summary>
internal sealed class FindWindowForm : Form
{
    private readonly List<FindTarget> _all;
    private readonly TextBox _query = new() { Dock = DockStyle.Top, BorderStyle = BorderStyle.FixedSingle };
    private readonly ListBox _list = new() { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, BorderStyle = BorderStyle.None, IntegralHeight = false };
    private List<FindTarget> _shown = new();

    public FindWindowForm(List<FindTarget> targets)
    {
        _all = targets;
        Text = "ウィンドウを探す";
        Font = Theme.UiFont(10f);
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        Size = new Size(LogicalToDeviceUnits(460), LogicalToDeviceUnits(360));
        Padding = new Padding(8);
        BackColor = Theme.Panel;
        _query.Font = Theme.UiFont(12f);
        _list.ItemHeight = LogicalToDeviceUnits(30);
        Controls.Add(_list);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
        Controls.Add(_query);
        Controls.Add(new Label { Dock = DockStyle.Bottom, Height = 22, ForeColor = Theme.SubText, Text = "↑↓ で選ぶ、Enter でそこへ移る、Esc で閉じる" });
        _query.TextChanged += (_, _) => Refilter();
        _list.DrawItem += DrawItem;
        _list.DoubleClick += (_, _) => Accept();
        Refilter();
    }

    public FindTarget? Selected { get; private set; }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _query.Focus();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (DialogResult == DialogResult.None) Close();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape:
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            case Keys.Enter:
                Accept();
                return true;
            case Keys.Down:
                if (_shown.Count > 0) _list.SelectedIndex = Math.Min(_shown.Count - 1, _list.SelectedIndex + 1);
                return true;
            case Keys.Up:
                if (_shown.Count > 0) _list.SelectedIndex = Math.Max(0, _list.SelectedIndex - 1);
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void Refilter()
    {
        var q = _query.Text.Trim();
        _shown = _all.Where(t => q.Length == 0 || t.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || t.Location.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var t in _shown) _list.Items.Add(t.Name);
        _list.EndUpdate();
        if (_shown.Count > 0) _list.SelectedIndex = 0;
    }

    private void Accept()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _shown.Count) return;
        Selected = _shown[_list.SelectedIndex];
        DialogResult = DialogResult.OK;
        Close();
    }

    private void DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _shown.Count) return;
        var t = _shown[e.Index];
        var selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? Color.FromArgb(0xE3, 0xEE, 0xFA) : Theme.Panel)) e.Graphics.FillRectangle(back, e.Bounds);
        using (var bar = new SolidBrush(t.Color)) e.Graphics.FillRectangle(bar, e.Bounds.X, e.Bounds.Y + 4, LogicalToDeviceUnits(4), e.Bounds.Height - 8);
        var x = e.Bounds.X + LogicalToDeviceUnits(12);
        using var bold = new Font(Font, FontStyle.Bold);
        var w = TextRenderer.MeasureText(t.Name, bold).Width;
        TextRenderer.DrawText(e.Graphics, t.Name, bold, new Rectangle(x, e.Bounds.Y, w + 4, e.Bounds.Height), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(e.Graphics, t.Location, Font, new Rectangle(x + w + 12, e.Bounds.Y, e.Bounds.Width - x - w - 12, e.Bounds.Height), Theme.SubText, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
