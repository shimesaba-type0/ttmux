using Ttmux.Core.Security;
using Ttmux.Ui;

namespace Ttmux.Lock;

/// <summary>マスターパスワードか Windows Hello で開く欄。ロックの画面と、設定を変える前の確かめで使う。</summary>
internal sealed class UnlockPanel : UserControl
{
    private readonly LockFile _file;
    private readonly IHelloSigner _hello;
    private readonly TextBox _password = new() { UseSystemPasswordChar = true, Width = 260 };
    private readonly Button _open = new() { Text = "開く", AutoSize = true };
    private readonly Button _helloButton = new() { Text = "Windows Hello で開く", AutoSize = true };
    private readonly Label _error = new() { AutoSize = true, ForeColor = Color.Firebrick, MaximumSize = new Size(420, 0), Margin = new Padding(3, 8, 3, 0) };
    private bool _busy;

    public UnlockPanel(LockFile file, IHelloSigner hello, string title, string note)
    {
        _file = file;
        _hello = hello;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = Theme.UiFont();

        var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        root.Controls.Add(new Label { Text = title, AutoSize = true, Font = Theme.UiFont(14f, FontStyle.Bold), Margin = new Padding(3, 0, 3, 6) });
        root.Controls.Add(new Label { Text = note, AutoSize = true, ForeColor = Theme.SubText, MaximumSize = new Size(420, 0), Margin = new Padding(3, 0, 3, 12) });
        if (file.HasPassword)
        {
            root.Controls.Add(new Label { Text = "マスターパスワード", AutoSize = true });
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            row.Controls.Add(_password);
            row.Controls.Add(_open);
            root.Controls.Add(row);
            _open.Click += async (_, _) => await UnlockWithPasswordAsync();
            _password.KeyDown += async (_, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                await UnlockWithPasswordAsync();
            };
        }
        if (file.HasHello)
        {
            _helloButton.Margin = new Padding(3, file.HasPassword ? 10 : 3, 3, 3);
            _helloButton.Click += async (_, _) => await UnlockWithHelloAsync();
            root.Controls.Add(_helloButton);
        }
        root.Controls.Add(_error);
        Controls.Add(root);
    }

    /// <summary>開けたとき。受け取った鍵は受け取った側が持つ(要らなければ Dispose する)。</summary>
    public event Action<LockKey>? Unlocked;

    public void FocusInput()
    {
        if (_file.HasPassword) _password.Focus();
        else _helloButton.Focus();
    }

    public void Clear()
    {
        _password.Clear();
        _error.Text = "";
    }

    public async Task UnlockWithHelloAsync()
    {
        if (_busy || !_file.HasHello) return;
        SetBusy(true, "Windows Hello で確かめています…");
        try
        {
            var key = await AppLock.UnlockWithHelloAsync(_file, _hello);
            SetBusy(false, "");
            Unlocked?.Invoke(key);
        }
        catch (UnlockException ex)
        {
            SetBusy(false, ex.Message);
            FocusInput();
        }
    }

    private async Task UnlockWithPasswordAsync()
    {
        if (_busy) return;
        var password = _password.Text;
        if (password.Length == 0)
        {
            _error.Text = "マスターパスワードを入れてください。";
            return;
        }
        SetBusy(true, "確かめています…");
        try
        {
            // PBKDF2 は少し時間がかかるので、画面を止めないよう別のスレッドで
            var key = await Task.Run(() => AppLock.UnlockWithPassword(_file, password));
            _password.Clear();
            SetBusy(false, "");
            Unlocked?.Invoke(key);
        }
        catch (UnlockException ex)
        {
            _password.SelectAll();
            SetBusy(false, ex.Message);
            _password.Focus();
        }
    }

    private void SetBusy(bool busy, string message)
    {
        _busy = busy;
        _open.Enabled = !busy;
        _helloButton.Enabled = !busy;
        _password.Enabled = !busy;
        _error.ForeColor = busy ? Theme.SubText : Color.Firebrick;
        _error.Text = message;
        UseWaitCursor = busy;
    }
}
