using Ttmux.Core.Config;
using Ttmux.Core.Layout;
using Ttmux.Native;
using Ttmux.Panes;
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
    private readonly List<WorkspaceTab> _tabs = new();
    private readonly ToolStripButton _prefixButton = new("トリガー") { ToolTipText = "マウスでトリガー待ちにする(キーなら Ctrl+G を 2 回)" };
    private readonly ToolStripDropDownButton _layoutButton = new("並べ方");
    private readonly ToolStripButton _zoomButton = new("一時最大化") { CheckOnClick = false, ToolTipText = "トリガーのあと z" };
    private FocusWatcher? _focusWatcher;
    private MouseDownWatcher? _mouseWatcher;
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
        AppIcon.ApplyTo(this);
        TextLook.Apply(_settings);
        TextLook.Update = change =>
        {
            change(_settings);
            _settings.Normalize();
            JsonStore.Save(_paths.SettingsFile, _settings);
            TextLook.Apply(_settings);
        };

        Text = "ttmux";
        Font = Theme.UiFont();
        BackColor = Theme.Back;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1280, 800);
        MinimumSize = new Size(640, 400);
        KeyPreview = true;

        SetupLock();
        BuildToolbar();
        _paneArea.TabStop = true;
        _status.Items.Add(_triggerLabel);
        _status.Items.Add(_hintLabel);

        _split.Panel1.Controls.Add(_sidebar);
        _split.Panel2.Controls.Add(_paneArea);
        _paneArea.Controls.Add(_emptyLabel);

        Controls.Add(_split);
        Controls.Add(_tabBar);
        Controls.Add(_tool);
        Controls.Add(_status);

        _tabBar.SelectedIndexChanged += (_, _) =>
        {
            HideNumbers();
            ShowCurrentTab();
        };
        SetupTabs();
        SetupSplitters();
        SetupFind();
        SetupSidebar();
        SetupMemo();
        SetupView();
        _paneArea.Resize += (_, _) => RelayoutPanes();
        AddTab("メイン", Theme.Accent);

        SetHint("");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _split.SplitterDistance = LogicalToDeviceUnits(220);
        if (string.IsNullOrEmpty(_settings.TeraTermPath) || !File.Exists(_settings.TeraTermPath))
            SetHint("Tera Term の場所が見つかりません。設定で ttermpro.exe を指定してください。");
        SetupKeys();
        _focusWatcher = new FocusWatcher();
        _focusWatcher.FocusChanged += OnForeignFocus;
        _mouseWatcher = new MouseDownWatcher(this);
        _mouseWatcher.MouseDown += OnForeignMouseDown;
        StartLock();
        StartIdleTimer();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel) return;
        SaveMemos();
        var panes = AllPanes().Where(p => p.Host.HasChild).ToList();
        if (panes.Count == 0) return;
        var r = MessageBox.Show(this,
            $"Tera Term が {panes.Count} 個開いています。\r\n\r\nはい: Tera Term も閉じる\r\nいいえ: Tera Term はデスクトップに戻して ttmux だけ閉じる",
            "ttmux を閉じる", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (r == DialogResult.Cancel)
        {
            e.Cancel = true;
            return;
        }
        foreach (var p in panes)
        {
            if (r == DialogResult.Yes) p.Host.CloseChild();
            else p.Host.Release(restore: true);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _focusWatcher?.Dispose();
        _mouseWatcher?.Dispose();
        TeardownKeys();
        base.OnFormClosed(e);
    }

    private void BuildToolbar()
    {
        _prefixButton.Click += (_, _) => TogglePrefixByMouse();
        _tool.Items.Add(_prefixButton);
        _tool.Items.Add(new ToolStripButton("ランチャー", null, (_, _) => OpenLauncher()) { ToolTipText = "トリガーのあと f" });
        _tool.Items.Add(new ToolStripButton("マクロから開く…", null, (_, _) => OpenMacroFile()) { ToolTipText = "マクロ(.ttl)を選んで Tera Term を開く" });
        _tool.Items.Add(new ToolStripButton("＋ 空のタブ", null, (_, _) => AddEmptyTab()) { ToolTipText = "トリガーのあと c" });
        _tool.Items.Add(new ToolStripButton("＋ メモ", null, (_, _) => AddMemoTab()) { ToolTipText = "トリガーのあと m" });
        var register = new ToolStripDropDownButton("登録") { ToolTipText = "ホストやマクロを登録する(左の一覧の ＋ と同じ)" };
        register.DropDownItems.Add("ホストを登録…", null, (_, _) => OpenEntryForm(Core.Hosts.LaunchKind.Host, null, null, null));
        register.DropDownItems.Add("マクロを登録…", null, (_, _) => OpenEntryForm(Core.Hosts.LaunchKind.Automation, null, null, null));
        register.DropDownItems.Add("グループを作る…", null, (_, _) => OpenGroupForm(null));
        register.DropDownItems.Add(new ToolStripSeparator());
        register.DropDownItems.Add("hosts.json を直接開く(上級者向け)", null, (_, _) => EditHostsFile());
        _tool.Items.Add(register);
        _tool.Items.Add(new ToolStripSeparator());
        _layoutButton.DropDownItems.Clear();
        foreach (var kind in Enum.GetValues<LayoutKind>())
        {
            var k = kind;
            _layoutButton.DropDownItems.Add(new ToolStripMenuItem(LayoutState.DisplayName(k), null, (_, _) => SetLayout(k)) { Tag = k });
        }
        _layoutButton.ToolTipText = "トリガーのあと Space で順に切り替え";
        _tool.Items.Add(_layoutButton);
        _tool.Items.Add(new ToolStripButton("番号", null, (_, _) => ShowNumbers()) { ToolTipText = "ペインに大きな番号を出す(トリガーのあと q)。出ている間に数字でそのペインへ" });
        _tool.Items.Add(new ToolStripButton("探す", null, (_, _) => FindWindow()) { ToolTipText = "ウィンドウを名前で探す(トリガーのあと w)" });
        _tool.Items.Add(_zoomButton);
        _zoomButton.Click += (_, _) => ToggleZoom();
        _tool.Items.Add(new ToolStripSeparator());
        _tool.Items.Add(new ToolStripButton("設定", null, (_, _) => OpenSettings()) { Alignment = ToolStripItemAlignment.Right });
        var lockButton = new ToolStripDropDownButton("ロック") { Alignment = ToolStripItemAlignment.Right, ToolTipText = "起動時のロック(マスターパスワード / Windows Hello)" };
        var lockNow = new ToolStripMenuItem("今すぐロックする", null, (_, _) => LockNow());
        lockButton.DropDownItems.Add(lockNow);
        lockButton.DropDownItems.Add("ロックの設定…", null, (_, _) => OpenLockSettings());
        lockButton.DropDownOpening += (_, _) => lockNow.Enabled = _lockFile != null;
        _tool.Items.Add(lockButton);
    }

    private void AddEmptyTab() => AddTab("新しいタブ", Theme.Neutral);

    private void OpenSettings()
    {
        using var dlg = new SettingsForm(_settings);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        JsonStore.Save(_paths.SettingsFile, _settings);
        RebuildPrefixMachine();
        RefreshSidebar();
        ApplyMenuBarSetting();
        ApplyActivePaneLook();
        TextLook.Apply(_settings);
        SetHint("設定を保存しました。");
    }

    private void UpdateLayoutButtons()
    {
        var tab = CurrentTab;
        if (tab == null) return;
        _layoutButton.Text = $"並べ方: {LayoutState.DisplayName(tab.Layout.Kind)}";
        foreach (ToolStripMenuItem item in _layoutButton.DropDownItems)
            item.Checked = item.Tag is LayoutKind k && k == tab.Layout.Kind;
        _zoomButton.Checked = tab.Zoomed;
    }

    internal void SetHint(string text) => _hintLabel.Text = text;
}
