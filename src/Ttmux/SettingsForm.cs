using System.Net;
using Ttmux.Core.Config;
using Ttmux.Core.TeraTerm;
using Ttmux.Core.Text;
using Ttmux.Core.View;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>設定ダイアログ。Tera Term の場所、マクロのフォルダー、エディタ、トリガー、view との通信を変える。</summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;
    private readonly TextBox _teraTerm = new() { Width = 360 };
    private readonly TextBox _macroFolder = new() { Width = 360 };
    private readonly TextBox _ini = new() { Width = 360, PlaceholderText = "空なら自動で探す" };
    private readonly TextBox _editor = new() { Width = 360 };
    private readonly ComboBox _triggerKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly NumericUpDown _interval = new() { Minimum = 150, Maximum = 2000, Increment = 50, Width = 80 };
    private readonly CheckBox _menuBar = new() { Text = "ペインの中に Tera Term のメニューバーを出す", AutoSize = true };
    private readonly RadioButton _viewAuto = new() { Text = "自動(127.0.0.1 の空いているポート)", AutoSize = true };
    private readonly RadioButton _viewManual = new() { Text = "IP とポートを指定する", AutoSize = true };
    private readonly TextBox _viewAddress = new() { Width = 160 };
    private readonly NumericUpDown _viewPort = new() { Minimum = 1, Maximum = 65535, Width = 80 };
    private readonly Label _viewWarning = new() { AutoSize = true, ForeColor = Color.Firebrick, MaximumSize = new Size(560, 0) };
    private readonly Label _keysNote = new() { AutoSize = true, ForeColor = Theme.SubText, Anchor = AnchorStyles.Left };
    private readonly Label _fontLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 8, 3) };
    private readonly Panel _colorSample = new() { Size = new Size(120, 26), Margin = new Padding(3, 3, 6, 3) };
    private readonly CheckBox _lineNumbers = new() { Text = "メモの左に行番号を出す", AutoSize = true };
    private readonly CheckBox _wordWrap = new() { Text = "メモを右端で折り返す(折り返さないときは Shift + ホイールで左右に動く)", AutoSize = true };
    private readonly Panel _activeSample = new() { Size = new Size(120, 26), Margin = new Padding(3, 3, 6, 3) };
    private readonly NumericUpDown _activeBorder = new()
    {
        Minimum = AppSettings.MinActivePaneBorder,
        Maximum = AppSettings.MaxActivePaneBorder,
        Width = 60,
        Margin = new Padding(3, 4, 3, 3),
    };
    private RgbColor _activeColor;
    private Dictionary<string, string> _bindings;
    private string _textFont;
    private float _textFontSize;
    private ColorPair _textColors;

    public SettingsForm(AppSettings settings)
    {
        _settings = settings;
        _bindings = new Dictionary<string, string>(settings.KeyBindings);
        _textFont = settings.TextFont;
        _textFontSize = settings.TextFontSize;
        if (!ColorPair.TryParse(settings.TextColors, out _textColors)) ColorPair.TryParse(AppSettings.DefaultTextColors, out _textColors);
        if (!RgbColor.TryParse(settings.ActivePaneColor, out _activeColor)) RgbColor.TryParse(AppSettings.DefaultActivePaneColor, out _activeColor);
        Text = "設定";
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        AppIcon.ApplyTo(this); // タスクバーにボタンが出るのでアイコンを揃える
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        foreach (var k in new[] { "G", "Q", "T", "B", "A", "Y", "J" }) _triggerKey.Items.Add($"Ctrl+{k}");

        var grid = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill };
        AddRow(grid, "Tera Term の場所", _teraTerm, Browse(_teraTerm, file: true, "ttermpro.exe|ttermpro.exe|実行ファイル (*.exe)|*.exe"));
        AddRow(grid, "Tera Term の設定ファイル", _ini, Browse(_ini, file: true, "TERATERM.INI|*.ini|すべてのファイル (*.*)|*.*"));
        AddRow(grid, "マクロのフォルダー", _macroFolder, Browse(_macroFolder, file: false, ""));
        AddRow(grid, "マクロ編集に使うエディタ", _editor, Browse(_editor, file: true, "実行ファイル (*.exe)|*.exe"));
        AddRow(grid, "トリガーキー(2 回押し)", _triggerKey, null);
        AddRow(grid, "2 回押しの間隔(ミリ秒)", _interval, null);
        var keysButton = new Button { Text = "キーの一覧と変更…", AutoSize = true };
        keysButton.Click += (_, _) => EditKeys();
        var keysRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        keysRow.Controls.Add(keysButton);
        keysRow.Controls.Add(_keysNote);
        AddRow(grid, "トリガーのあとのキー", keysRow, null);
        AddRow(grid, "メニューバー", _menuBar, null);
        AddRow(grid, "選択中のペイン", BuildActivePaneRow(), null);
        AddRow(grid, "view との通信", BuildViewRow(), null);
        AddRow(grid, "メモとビューワーの文字", BuildTextRow(), null);
        AddRow(grid, "メモ", BuildMemoRow(), null);
        UpdateKeysNote();
        var note = new Label
        {
            Text = "トリガーキーを 1 回だけ押したときは、ふつうに端末へ届きます。\r\n既定のエディタはメモ帳です。\r\n色を付けるときは、Tera Term の設定ファイルを写して色だけ変えたものを使います(元のファイルは変えません)。",
            AutoSize = true,
            ForeColor = Theme.SubText,
            Margin = new Padding(3, 8, 3, 8),
        };
        grid.Controls.Add(note, 0, grid.RowCount);
        grid.SetColumnSpan(note, 3);
        grid.RowCount++;

        var ok = new Button { Text = "保存", DialogResult = DialogResult.OK, AutoSize = true };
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

        _teraTerm.Text = settings.TeraTermPath;
        _macroFolder.Text = settings.MacroFolder;
        _ini.Text = settings.TeraTermIniPath;
        _editor.Text = settings.EditorPath;
        var idx = _triggerKey.Items.IndexOf($"Ctrl+{settings.TriggerKey}");
        _triggerKey.SelectedIndex = idx >= 0 ? idx : 0;
        _interval.Value = Math.Clamp(settings.TriggerIntervalMs, 150, 2000);
        _menuBar.Checked = settings.ShowTeraTermMenuBar;
        _activeBorder.Value = Math.Clamp(settings.ActivePaneBorder, AppSettings.MinActivePaneBorder, AppSettings.MaxActivePaneBorder);
        _viewManual.Checked = settings.ViewListenMode == ViewEndpoints.ManualMode;
        _viewAuto.Checked = !_viewManual.Checked;
        _viewAddress.Text = settings.ViewAddress;
        _viewPort.Value = Math.Clamp(settings.ViewPort, 1, 65535);
        _lineNumbers.Checked = settings.MemoLineNumbers;
        _wordWrap.Checked = settings.MemoWordWrap;
        UpdateTextRow();
        UpdateViewWarning();

        ok.Click += (_, _) => Apply();
        FormClosing += (_, e) =>
        {
            if (DialogResult != DialogResult.OK || !_viewManual.Checked) return;
            if (ViewEndpoints.TryParseManual(_viewAddress.Text, (int)_viewPort.Value, out IPEndPoint checkedEndpoint, out var error) && checkedEndpoint.Port > 0) return;
            MessageBox.Show(this, error, "view との通信", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            e.Cancel = true;
        };
    }

    private Control BuildViewRow()
    {
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        var manualRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        manualRow.Controls.Add(_viewManual);
        manualRow.Controls.Add(new Label { Text = "IP", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(8, 6, 3, 3) });
        manualRow.Controls.Add(_viewAddress);
        manualRow.Controls.Add(new Label { Text = "ポート", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(8, 6, 3, 3) });
        manualRow.Controls.Add(_viewPort);
        panel.Controls.Add(_viewAuto);
        panel.Controls.Add(manualRow);
        panel.Controls.Add(_viewWarning);
        _viewAuto.CheckedChanged += (_, _) => UpdateViewWarning();
        _viewManual.CheckedChanged += (_, _) => UpdateViewWarning();
        _viewAddress.TextChanged += (_, _) => UpdateViewWarning();
        _viewPort.ValueChanged += (_, _) => UpdateViewWarning();
        return panel;
    }

    /// <summary>手で指定したアドレスが自分の PC の外から届くなら、そのことを出す。</summary>
    private void UpdateViewWarning()
    {
        _viewAddress.Enabled = _viewPort.Enabled = _viewManual.Checked;
        if (!_viewManual.Checked)
        {
            _viewWarning.Text = "";
            _viewWarning.Visible = false;
            return;
        }
        if (!ViewEndpoints.TryParseManual(_viewAddress.Text, (int)_viewPort.Value, out var ep, out var error))
            _viewWarning.Text = error;
        else if (ViewEndpoints.IsReachableFromOthers(ep.Address))
            _viewWarning.Text = $"{ep.Address} で待つと、同じネットワークの他の PC からもつなげます。通信は暗号化されません(合言葉は必要です)。";
        else
            _viewWarning.Text = "";
        _viewWarning.Visible = _viewWarning.Text.Length > 0;
    }

    private void Apply()
    {
        _settings.TeraTermPath = _teraTerm.Text.Trim().Trim('"');
        _settings.MacroFolder = _macroFolder.Text.Trim().Trim('"');
        _settings.TeraTermIniPath = _ini.Text.Trim().Trim('"');
        _settings.EditorPath = _editor.Text.Trim().Trim('"');
        _settings.TriggerKey = ((string)_triggerKey.SelectedItem!).Replace("Ctrl+", "");
        _settings.TriggerIntervalMs = (int)_interval.Value;
        _settings.KeyBindings = _bindings;
        _settings.ShowTeraTermMenuBar = _menuBar.Checked;
        _settings.ActivePaneColor = _activeColor.ToString();
        _settings.ActivePaneBorder = (int)_activeBorder.Value;
        _settings.ViewListenMode = _viewManual.Checked ? ViewEndpoints.ManualMode : ViewEndpoints.AutoMode;
        _settings.ViewAddress = _viewAddress.Text.Trim();
        _settings.ViewPort = (int)_viewPort.Value;
        _settings.TextFont = _textFont;
        _settings.TextFontSize = _textFontSize;
        _settings.TextColors = _textColors.ToString();
        _settings.MemoLineNumbers = _lineNumbers.Checked;
        _settings.MemoWordWrap = _wordWrap.Checked;
        _settings.Normalize();
    }

    /// <summary>フォント・大きさ・色。Tera Term のペインの文字は Tera Term の設定のまま。</summary>
    private Control BuildTextRow()
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        var font = new Button { Text = "フォント…", AutoSize = true };
        font.Click += (_, _) => PickFont();
        var auto = new Button { Text = "自動に戻す", AutoSize = true };
        auto.Click += (_, _) =>
        {
            _textFont = "";
            _textFontSize = TextFonts.DefaultSize;
            ColorPair.TryParse(AppSettings.DefaultTextColors, out _textColors);
            UpdateTextRow();
        };
        var colors = new Button { Text = "色…", AutoSize = true };
        colors.Click += (_, _) => PickColors(colors);
        _colorSample.Paint += (_, e) =>
        {
            var r = _colorSample.ClientRectangle;
            using (var bg = new SolidBrush(ToColor(_textColors.Bg))) e.Graphics.FillRectangle(bg, r);
            using var f = new Font(TextFonts.Pick(_textFont, IsInstalled), 9f);
            TextRenderer.DrawText(e.Graphics, "Aa あア 123", f, r, ToColor(_textColors.Fg), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            using var pen = new Pen(Theme.Line);
            e.Graphics.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
        };
        row.Controls.Add(_fontLabel);
        row.Controls.Add(font);
        row.Controls.Add(_colorSample);
        row.Controls.Add(colors);
        row.Controls.Add(auto);
        return row;
    }

    /// <summary>キー入力先のペインの枠と見出しの色、枠の太さ。</summary>
    private Control BuildActivePaneRow()
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _activeSample.Paint += (_, e) =>
        {
            var r = _activeSample.ClientRectangle;
            var c = ToColor(_activeColor);
            var w = (int)_activeBorder.Value;
            e.Graphics.Clear(c);
            using (var inner = new SolidBrush(Color.Black))
                e.Graphics.FillRectangle(inner, w, 10, Math.Max(1, r.Width - w * 2), Math.Max(1, r.Height - 10 - w));
            TextRenderer.DrawText(e.Graphics, "▶ #1", Font, new Rectangle(4, 0, r.Width, 11), _activeColor.IsLight ? Theme.Text : Color.White,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };
        var color = new Button { Text = "色…", AutoSize = true };
        color.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { Color = ToColor(_activeColor), FullOpen = true };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            _activeColor = new RgbColor(dlg.Color.R, dlg.Color.G, dlg.Color.B);
            _activeSample.Invalidate();
        };
        var reset = new Button { Text = "既定に戻す", AutoSize = true };
        reset.Click += (_, _) =>
        {
            RgbColor.TryParse(AppSettings.DefaultActivePaneColor, out _activeColor);
            _activeBorder.Value = AppSettings.DefaultActivePaneBorder;
            _activeSample.Invalidate();
        };
        _activeBorder.ValueChanged += (_, _) => _activeSample.Invalidate();
        row.Controls.Add(_activeSample);
        row.Controls.Add(color);
        row.Controls.Add(new Label { Text = "枠の太さ", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(8, 8, 3, 3) });
        row.Controls.Add(_activeBorder);
        row.Controls.Add(reset);
        return row;
    }

    private Control BuildMemoRow()
    {
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        panel.Controls.Add(_lineNumbers);
        panel.Controls.Add(_wordWrap);
        return panel;
    }

    private void UpdateTextRow()
    {
        var name = string.IsNullOrWhiteSpace(_textFont) ? $"自動({TextFonts.Pick("", IsInstalled)})" : _textFont;
        _fontLabel.Text = $"{name}  {_textFontSize:0.#} pt";
        _colorSample.Invalidate();
    }

    private void PickFont()
    {
        var current = string.IsNullOrWhiteSpace(_textFont) || !IsInstalled(_textFont) ? TextFonts.Pick("", IsInstalled) : _textFont;
        using var start = new Font(current, _textFontSize);
        using var dlg = new FontDialog { Font = start, ShowEffects = false, ShowColor = false, AllowVerticalFonts = false, MinSize = (int)TextFonts.MinSize, MaxSize = (int)TextFonts.MaxSize };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _textFont = dlg.Font.Name;
        _textFontSize = Math.Clamp(dlg.Font.SizeInPoints, TextFonts.MinSize, TextFonts.MaxSize);
        UpdateTextRow();
    }

    /// <summary>ペインと同じ色のパネルで選ぶ。外をクリックするか Esc で決まる。</summary>
    private void PickColors(Control near)
    {
        var panel = new ColorPanelForm("メモとビューワー", _textColors, Array.Empty<ColorPair>(), _settings.MyColors, teraTermSetup: false);
        panel.ColorChanged += c =>
        {
            _textColors = c;
            _colorSample.Invalidate();
        };
        panel.FormClosed += (_, _) =>
        {
            _textColors = panel.Current;
            _colorSample.Invalidate();
            panel.Dispose();
        };
        var at = near.PointToScreen(new Point(0, near.Height));
        var area = Screen.FromControl(this).WorkingArea;
        panel.Location = new Point(Math.Clamp(at.X, area.Left, Math.Max(area.Left, area.Right - LogicalToDeviceUnits(420))), Math.Clamp(at.Y, area.Top, Math.Max(area.Top, area.Bottom - LogicalToDeviceUnits(520))));
        panel.Show(this);
    }

    private static Color ToColor(RgbColor c) => Color.FromArgb(c.R, c.G, c.B);

    private static bool IsInstalled(string name)
    {
        try
        {
            using var family = new FontFamily(name);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private void EditKeys()
    {
        var trigger = ((string?)_triggerKey.SelectedItem ?? "Ctrl+G").Replace("Ctrl+", "");
        using var dlg = new KeyBindingsForm(_bindings, trigger);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _bindings = dlg.Result;
        UpdateKeysNote();
    }

    private void UpdateKeysNote() =>
        _keysNote.Text = _bindings.Count == 0 ? "既定のまま" : $"{_bindings.Count} 個の操作を既定から変えています";

    private static void AddRow(TableLayoutPanel grid, string label, Control input, Control? extra)
    {
        var row = grid.RowCount++;
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 8, 3) }, 0, row);
        grid.Controls.Add(input, 1, row);
        if (extra != null) grid.Controls.Add(extra, 2, row);
    }

    private static Button Browse(TextBox target, bool file, string filter)
    {
        var b = new Button { Text = "参照…", AutoSize = true };
        b.Click += (_, _) =>
        {
            if (file)
            {
                using var dlg = new OpenFileDialog { Filter = filter, CheckFileExists = true };
                if (File.Exists(target.Text)) dlg.FileName = target.Text;
                if (dlg.ShowDialog() == DialogResult.OK) target.Text = dlg.FileName;
            }
            else
            {
                using var dlg = new FolderBrowserDialog { UseDescriptionForTitle = true, Description = "マクロのフォルダー" };
                if (Directory.Exists(target.Text)) dlg.SelectedPath = target.Text;
                if (dlg.ShowDialog() == DialogResult.OK) target.Text = dlg.SelectedPath;
            }
        };
        return b;
    }
}
