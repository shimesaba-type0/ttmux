using Ttmux.Core.Config;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>ttmux のメインウィンドウ。上にタブ、左にサイドバー、中央にペイン、下にステータス。</summary>
internal sealed partial class MainForm : Form
{
    private readonly AppPaths _paths;
    private readonly AppSettings _settings;

    private readonly ToolStrip _tool = new() { GripStyle = ToolStripGripStyle.Hidden, RenderMode = ToolStripRenderMode.System };
    private readonly TabBar _tabBar = new() { Dock = DockStyle.Top };
    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, BorderStyle = BorderStyle.None };
    private readonly Panel _sidebar = new() { Dock = DockStyle.Fill, BackColor = Theme.Back };
    private readonly Panel _paneArea = new() { Dock = DockStyle.Fill, BackColor = Theme.Back };
    private readonly StatusStrip _status = new() { SizingGrip = true };
    private readonly ToolStripStatusLabel _triggerLabel = new();
    private readonly ToolStripStatusLabel _hintLabel = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _emptyLabel = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Theme.SubText,
        Text = "ここに Tera Term のペインが並びます。\r\nランチャーから開いてください。",
    };

    public MainForm(AppPaths paths, AppSettings settings)
    {
        _paths = paths;
        _settings = settings;

        Text = "ttmux";
        Font = Theme.UiFont();
        BackColor = Theme.Back;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1280, 800);
        MinimumSize = new Size(640, 400);
        KeyPreview = true;

        BuildToolbar();
        _status.Items.Add(_triggerLabel);
        _status.Items.Add(_hintLabel);

        _sidebar.Controls.Add(new Label { Text = "ホスト", Dock = DockStyle.Top, Height = 24, ForeColor = Theme.SubText, Padding = new Padding(6, 6, 0, 0) });
        _split.Panel1.Controls.Add(_sidebar);
        _split.Panel2.Controls.Add(_paneArea);
        _paneArea.Controls.Add(_emptyLabel);

        Controls.Add(_split);
        Controls.Add(_tabBar);
        Controls.Add(_tool);
        Controls.Add(_status);

        _tabBar.Add(new TabHeader("メイン", Theme.Accent));
        _tabBar.SelectedIndex = 0;

        UpdateTriggerLabel();
        SetHint("");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _split.SplitterDistance = LogicalToDeviceUnits(220);
        if (string.IsNullOrEmpty(_settings.TeraTermPath) || !File.Exists(_settings.TeraTermPath))
            SetHint("Tera Term の場所が見つかりません。設定で ttermpro.exe を指定してください。");
    }

    private void BuildToolbar()
    {
        _tool.Items.Add(new ToolStripButton("ランチャー", null, (_, _) => OpenLauncher()) { ToolTipText = "トリガーのあと f" });
        _tool.Items.Add(new ToolStripButton("＋ 空のタブ", null, (_, _) => AddEmptyTab()) { ToolTipText = "トリガーのあと c" });
        _tool.Items.Add(new ToolStripSeparator());
        _tool.Items.Add(new ToolStripButton("設定", null, (_, _) => OpenSettings()) { Alignment = ToolStripItemAlignment.Right });
    }

    private void OpenLauncher()
    {
        SetHint("ランチャーはこのあと実装します。");
    }

    private void AddEmptyTab()
    {
        _tabBar.Add(new TabHeader("新しいタブ", Theme.Neutral));
        _tabBar.SelectedIndex = _tabBar.Items.Count - 1;
    }

    private void OpenSettings()
    {
        using var dlg = new SettingsForm(_settings);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        JsonStore.Save(_paths.SettingsFile, _settings);
        UpdateTriggerLabel();
        SetHint("設定を保存しました。");
    }

    private void UpdateTriggerLabel()
    {
        _triggerLabel.Text = $"トリガー: Ctrl+{_settings.TriggerKey} を 2 回";
    }

    internal void SetHint(string text) => _hintLabel.Text = text;
}
