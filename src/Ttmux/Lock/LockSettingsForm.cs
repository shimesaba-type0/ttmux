using Ttmux.Core.Security;
using Ttmux.Ui;

namespace Ttmux.Lock;

/// <summary>起動時のロックの設定。オン・オフ、開け方(マスターパスワード / Windows Hello)、自動でロックするまでの時間。</summary>
internal sealed class LockSettingsForm : Form
{
    private readonly LockFile? _current;
    private readonly IHelloSigner _hello;
    private readonly CheckBox _enabled = new() { Text = "起動したときにロックする(登録のファイルを暗号化する)", AutoSize = true };
    private readonly CheckBox _usePassword = new() { Text = "マスターパスワードで開く", AutoSize = true };
    private readonly TextBox _password = new() { UseSystemPasswordChar = true, Width = 240 };
    private readonly TextBox _confirm = new() { UseSystemPasswordChar = true, Width = 240 };
    private readonly CheckBox _useHello = new() { Text = "Windows Hello(顔・指紋・PIN)で開く", AutoSize = true };
    private readonly Label _helloNote = new() { AutoSize = true, ForeColor = Theme.SubText, MaximumSize = new Size(440, 0), Margin = new Padding(22, 0, 3, 6) };
    private readonly NumericUpDown _idle = new() { Minimum = 0, Maximum = 1440, Width = 70 };
    private readonly Label _error = new() { AutoSize = true, ForeColor = Color.Firebrick, MaximumSize = new Size(440, 0), Margin = new Padding(3, 8, 3, 0) };
    private readonly List<Control> _detail = new();

    public LockSettingsForm(LockFile? current, int idleMinutes, IHelloSigner hello)
    {
        _current = current;
        _hello = hello;
        Text = "ロックの設定";
        Font = Theme.UiFont();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        _enabled.Checked = current != null;
        _usePassword.Checked = current == null || current.HasPassword;
        _useHello.Checked = current?.HasHello ?? false;
        _idle.Value = Math.Clamp(idleMinutes, 0, 1440);
        _password.PlaceholderText = current?.HasPassword == true ? "変えるときだけ入れる" : $"{AppLock.MinPasswordLength} 文字以上";
        _confirm.PlaceholderText = "もう一度";
        _helloNote.Text = "Windows Hello が使えるか確かめています…";
        _useHello.Enabled = false;

        var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        root.Controls.Add(_enabled);
        root.Controls.Add(new Label
        {
            Text = "ロック中は、登録したホストとマクロの一覧と、開いているペインの中身を隠します。登録のファイル(hosts.json)は暗号化して保存します。",
            AutoSize = true,
            ForeColor = Theme.SubText,
            MaximumSize = new Size(440, 0),
            Margin = new Padding(22, 0, 3, 10),
        });

        _detail.Add(_usePassword);
        root.Controls.Add(_usePassword);
        var pw = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(22, 0, 3, 6) };
        pw.Controls.Add(new Label { Text = "マスターパスワード", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 3) }, 0, 0);
        pw.Controls.Add(_password, 1, 0);
        pw.Controls.Add(new Label { Text = "確かめ", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 3) }, 0, 1);
        pw.Controls.Add(_confirm, 1, 1);
        _detail.Add(pw);
        root.Controls.Add(pw);
        _detail.Add(_useHello);
        root.Controls.Add(_useHello);
        root.Controls.Add(_helloNote);

        var idleRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(3, 8, 3, 0) };
        idleRow.Controls.Add(new Label { Text = "操作しないで", AutoSize = true, Margin = new Padding(3, 6, 3, 0) });
        idleRow.Controls.Add(_idle);
        idleRow.Controls.Add(new Label { Text = "分たったらロックする(0 なら自動ではロックしない)", AutoSize = true, Margin = new Padding(3, 6, 3, 0) });
        _detail.Add(idleRow);
        root.Controls.Add(idleRow);
        root.Controls.Add(_error);

        var ok = new Button { Text = "保存", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "やめる", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        root.Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;
        Controls.Add(root);

        _enabled.CheckedChanged += (_, _) => UpdateEnabled();
        _usePassword.CheckedChanged += (_, _) => UpdateEnabled();
        _useHello.CheckedChanged += (_, _) => UpdateEnabled();
        UpdateEnabled();
    }

    public bool LockEnabled => _enabled.Checked;
    public bool UsePassword => _usePassword.Checked;

    /// <summary>新しいマスターパスワード。今のを使い続けるなら null。</summary>
    public string? NewPassword => _usePassword.Checked && _password.Text.Length > 0 ? _password.Text : null;

    public bool UseHello => _useHello.Checked;
    public int IdleMinutes => (int)_idle.Value;

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        var available = await _hello.IsAvailableAsync();
        if (IsDisposed) return;
        _helloAvailable = available;
        _helloNote.Text = available
            ? "はじめて使うときは Windows Hello の確認が出ます。この PC だけで使えます(ほかの PC ではマスターパスワードで開きます)。"
            : "この PC では Windows Hello が使えません。Windows の設定の「サインイン オプション」で PIN や顔・指紋を設定すると使えます。";
        if (!available) _useHello.Checked = false;
        UpdateEnabled();
    }

    private bool _helloAvailable;

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult == DialogResult.OK && Validate() is { } message)
        {
            _error.Text = message;
            e.Cancel = true;
        }
        base.OnFormClosing(e);
    }

    private new string? Validate()
    {
        if (!_enabled.Checked) return null;
        if (!_usePassword.Checked && !_useHello.Checked) return "マスターパスワードか Windows Hello の、少なくとも片方を選んでください。";
        if (_usePassword.Checked)
        {
            var needNew = _current?.HasPassword != true || _password.Text.Length > 0 || _confirm.Text.Length > 0;
            if (needNew)
            {
                if (AppLock.ValidatePassword(_password.Text) is { } bad) return bad;
                if (_password.Text != _confirm.Text) return "確かめのマスターパスワードが合いません。";
            }
        }
        return null;
    }

    private void UpdateEnabled()
    {
        foreach (var c in _detail) c.Enabled = _enabled.Checked;
        _password.Enabled = _confirm.Enabled = _enabled.Checked && _usePassword.Checked;
        _useHello.Enabled = _enabled.Checked && _helloAvailable;
        if (_enabled.Checked && _useHello.Checked && !_usePassword.Checked)
            _error.Text = "Windows Hello だけにすると、この PC 以外や、Windows Hello の PIN を作り直したあとは開けなくなります。マスターパスワードも付けておくのがおすすめです。";
        else if (_error.Text.StartsWith("Windows Hello だけ", StringComparison.Ordinal))
            _error.Text = "";
    }
}
