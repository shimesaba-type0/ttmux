using Ttmux.Core.Memo;
using Ttmux.Ui;

namespace Ttmux.Memo;

/// <summary>絞り込みの 1 段を表すチップ。色の点、語、除外 / 正規表現 / 大小区別の切り替え、消すボタン。</summary>
internal sealed class FilterChip : FlowLayoutPanel
{
    private readonly Label _label = new() { AutoSize = true, Margin = new Padding(2, 5, 4, 0) };
    private readonly CheckBox _exclude = Toggle("除外", "この語を含む行を外す");
    private readonly CheckBox _regex = Toggle(".*", "正規表現として扱う");
    private readonly CheckBox _case = Toggle("Aa", "大文字と小文字を区別する");
    private readonly ToolTip _tip = new();

    public FilterChip(FilterStage stage, Color color)
    {
        Stage = stage;
        StageColor = color;
        AutoSize = true;
        WrapContents = false;
        Margin = new Padding(0, 2, 6, 2);
        Padding = new Padding(6, 1, 2, 1);
        BackColor = Theme.Panel;

        _label.Text = stage.Text;
        _exclude.Checked = stage.Exclude;
        _regex.Checked = stage.Regex;
        _case.Checked = stage.CaseSensitive;
        var remove = new Button { Text = "×", Width = 22, Height = 22, FlatStyle = FlatStyle.Flat, Margin = new Padding(2, 1, 0, 0), TabStop = false };
        remove.FlatAppearance.BorderSize = 0;
        remove.Click += (_, _) => RemoveRequested?.Invoke(this, EventArgs.Empty);
        _tip.SetToolTip(remove, "この段を消す");

        _exclude.CheckedChanged += (_, _) => { Stage.Exclude = _exclude.Checked; Changed?.Invoke(this, EventArgs.Empty); Invalidate(); };
        _regex.CheckedChanged += (_, _) => { Stage.Regex = _regex.Checked; Changed?.Invoke(this, EventArgs.Empty); };
        _case.CheckedChanged += (_, _) => { Stage.CaseSensitive = _case.Checked; Changed?.Invoke(this, EventArgs.Empty); };
        foreach (var c in new[] { _exclude, _regex, _case }) _tip.SetToolTip(c, (string)c.Tag!);

        Controls.Add(new Panel { Width = 10, Height = 10, Margin = new Padding(0, 8, 2, 0), BackColor = color });
        Controls.Add(_label);
        Controls.Add(_exclude);
        Controls.Add(_regex);
        Controls.Add(_case);
        Controls.Add(remove);
    }

    public FilterStage Stage { get; }

    public Color StageColor { get; }

    public event EventHandler? Changed;

    public event EventHandler? RemoveRequested;

    /// <summary>段に誤りがあれば赤い枠と説明を出す。</summary>
    public void SetError(string? error)
    {
        _tip.SetToolTip(_label, error ?? "");
        _label.ForeColor = error != null ? Color.Firebrick : Stage.Exclude ? Theme.SubText : Theme.Text;
        _label.Font = new Font(Font, Stage.Exclude ? FontStyle.Strikeout : FontStyle.Regular);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(StageColor, 2);
        e.Graphics.DrawRectangle(pen, 1, 1, Width - 2, Height - 2);
    }

    private static CheckBox Toggle(string text, string tip) => new()
    {
        Text = text,
        Tag = tip,
        Appearance = Appearance.Button,
        AutoSize = true,
        FlatStyle = FlatStyle.Flat,
        Margin = new Padding(1, 1, 0, 0),
        Padding = new Padding(0),
        MinimumSize = new Size(26, 22),
        TabStop = false,
    };
}
