using Ttmux.Core.Hosts;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>
/// ランチャー。名前を打つと候補が絞り込まれ、矢印で選んで Enter で接続する。
/// Shift+Enter で新しいタブに開く。#タグ で絞れる。
/// </summary>
internal sealed class LauncherForm : Form
{
    private readonly List<LaunchItem> _all;
    private readonly IReadOnlyDictionary<string, Color> _groupColors;
    private readonly IReadOnlyDictionary<string, Color> _envColors;
    private readonly TextBox _query = new() { Dock = DockStyle.Top, BorderStyle = BorderStyle.FixedSingle };
    private readonly ListBox _list = new()
    {
        Dock = DockStyle.Fill,
        DrawMode = DrawMode.OwnerDrawFixed,
        BorderStyle = BorderStyle.None,
        IntegralHeight = false,
    };
    private readonly Label _foot = new() { Dock = DockStyle.Bottom, ForeColor = Theme.SubText, Height = 22, TextAlign = ContentAlignment.MiddleLeft };
    private List<LaunchItem> _shown = new();

    public LauncherForm(List<LaunchItem> items, IReadOnlyDictionary<string, Color> groupColors, IReadOnlyDictionary<string, Color> envColors, string emptyHint)
    {
        _all = items;
        _groupColors = groupColors;
        _envColors = envColors;
        Text = "ランチャー";
        Font = Theme.UiFont(10f);
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        KeyPreview = true;
        Size = new Size(LogicalToDeviceUnits(560), LogicalToDeviceUnits(420));
        Padding = new Padding(8);
        BackColor = Theme.Panel;
        _query.Font = Theme.UiFont(12f);
        _list.ItemHeight = LogicalToDeviceUnits(40);
        _foot.Text = items.Count == 0 ? emptyHint : "↑↓ で選ぶ、Enter で接続、Shift+Enter で新しいタブに、Esc で閉じる。#タグ で絞れる";

        Controls.Add(_list);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
        Controls.Add(_query);
        Controls.Add(_foot);

        _query.TextChanged += (_, _) => Refilter();
        _list.DrawItem += DrawItem;
        _list.DoubleClick += (_, _) => Accept(newTab: false);
        Refilter();
    }

    /// <summary>選ばれた候補。</summary>
    public LaunchItem? Selected { get; private set; }

    /// <summary>新しいタブで開くか。</summary>
    public bool OpenInNewTab { get; private set; }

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
                Accept(newTab: false);
                return true;
            case Keys.Shift | Keys.Enter:
                Accept(newTab: true);
                return true;
            case Keys.Down:
                MoveSelection(1);
                return true;
            case Keys.Up:
                MoveSelection(-1);
                return true;
            case Keys.PageDown:
                MoveSelection(5);
                return true;
            case Keys.PageUp:
                MoveSelection(-5);
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void MoveSelection(int d)
    {
        if (_shown.Count == 0) return;
        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + d, 0, _shown.Count - 1);
    }

    private void Refilter()
    {
        _shown = LauncherFilter.Filter(_all, _query.Text);
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var i in _shown) _list.Items.Add(i.Name);
        _list.EndUpdate();
        if (_shown.Count > 0) _list.SelectedIndex = 0;
    }

    private void Accept(bool newTab)
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _shown.Count) return;
        Selected = _shown[_list.SelectedIndex];
        OpenInNewTab = newTab;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _shown.Count) return;
        var item = _shown[e.Index];
        var selected = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics;
        using (var back = new SolidBrush(selected ? Color.FromArgb(0xE3, 0xEE, 0xFA) : Theme.Panel))
            g.FillRectangle(back, e.Bounds);
        var groupColor = item.Group != null && _groupColors.TryGetValue(item.Group, out var gc) ? gc : Theme.Neutral;
        using (var bar = new SolidBrush(groupColor))
            g.FillRectangle(bar, e.Bounds.X, e.Bounds.Y + 4, LogicalToDeviceUnits(4), e.Bounds.Height - 8);

        var x = e.Bounds.X + LogicalToDeviceUnits(12);
        var half = e.Bounds.Height / 2;
        using var bold = new Font(Font, FontStyle.Bold);
        TextRenderer.DrawText(g, item.Name, bold, new Rectangle(x, e.Bounds.Y + 2, e.Bounds.Width - x, half), Theme.Text, TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.NoPrefix);

        var sub = new List<string>();
        if (!string.IsNullOrEmpty(item.GroupPath)) sub.Add(item.GroupPath);
        if (item.Tags.Count > 0) sub.Add(string.Join(" ", item.Tags.Select(t => "#" + t)));
        sub.Add(item.MacroPath != null ? Path.GetFileName(item.MacroPath) : item.Host ?? "");
        using var small = Theme.UiFont(8.5f);
        TextRenderer.DrawText(g, string.Join("   ", sub.Where(s => s.Length > 0)), small,
            new Rectangle(x, e.Bounds.Y + half, e.Bounds.Width - x - LogicalToDeviceUnits(60), half), Theme.SubText,
            TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (!string.IsNullOrEmpty(item.Env))
        {
            var envColor = _envColors.TryGetValue(item.Env, out var ec) ? ec : Theme.Neutral;
            var size = TextRenderer.MeasureText(item.Env, small);
            var r = new Rectangle(e.Bounds.Right - size.Width - LogicalToDeviceUnits(16), e.Bounds.Y + (e.Bounds.Height - size.Height - 4) / 2, size.Width + 8, size.Height + 4);
            using (var b = new SolidBrush(envColor)) g.FillRectangle(b, r);
            TextRenderer.DrawText(g, item.Env, small, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}
