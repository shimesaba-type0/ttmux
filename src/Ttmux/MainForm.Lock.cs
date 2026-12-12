using System.Runtime.InteropServices;
using Ttmux.Core.Config;
using Ttmux.Core.Hosts;
using Ttmux.Core.Security;
using Ttmux.Lock;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>
/// 起動時のロック。lock.json があれば、起動したときと、しばらく操作しなかったときにロックする。
/// ロック中は一覧・タブ・ペイン・ほかの窓を隠し、トリガーキーも効かない。登録のファイルは暗号化する。
/// </summary>
internal sealed partial class MainForm
{
    private readonly IHelloSigner _hello = new WindowsHelloSigner();
    private readonly Panel _lockCover = new() { Dock = DockStyle.Fill, BackColor = Theme.Back, Visible = false };
    private readonly System.Windows.Forms.Timer _idleTimer = new() { Interval = 15_000 };
    private readonly List<Control> _hiddenByLock = new();
    private readonly List<Form> _formsHiddenByLock = new();
    private LockFile? _lockFile;
    private LockKey? _lockKey;
    private UnlockPanel? _unlockPanel;
    private bool _locked;
    private readonly List<Panes.PaneView> _viewPanesBeforeLock = new();

    /// <summary>ロック中か。ロック中はペインの中身をどこにも出さない。</summary>
    internal bool IsLocked => _locked;

    /// <summary>コンストラクターの最初で呼ぶ。lock.json を読み、あれば一覧を読む前にロックする。</summary>
    private void SetupLock()
    {
        Controls.Add(_lockCover);
        _idleTimer.Tick += (_, _) => CheckIdle();
        try
        {
            _lockFile = AppLock.LoadLockFile(_paths.LockFile);
        }
        catch (UnlockException ex)
        {
            _lockFile = null;
            SetHint(ex.Message + "ロックせずに起動しました。");
        }
        if (_lockFile != null) _locked = true; // 画面ができたら EnterLock で隠す(OnLoad)
    }

    /// <summary>OnLoad で呼ぶ。</summary>
    private void StartLock()
    {
        if (_lockFile == null) return;
        EnterLock(startup: true);
        if (_lockFile.HasHello) BeginInvoke(async () => { if (_unlockPanel != null) await _unlockPanel.UnlockWithHelloAsync(); });
    }

    /// <summary>ロックする。鍵をメモリから消し、中身を隠す。</summary>
    private void LockNow()
    {
        if (_lockFile == null)
        {
            SetHint("ロックは使っていません。「ロック」→「ロックの設定…」でオンにできます。");
            return;
        }
        if (_locked && _lockCover.Visible) return;
        EnterLock(startup: false);
    }

    private void EnterLock(bool startup)
    {
        _locked = true;
        _idleTimer.Stop();
        _lockKey?.Dispose();
        _lockKey = null;
        HideNumbers();
        PauseViewForLock();
        if (_prefix.IsActive)
        {
            _prefix.SetActive(false);
            UpdateTriggerLabel();
        }

        // ほかの窓(切り離したペイン、ビューア、ダイアログ)も隠す。ダイアログは閉じる
        foreach (var f in Application.OpenForms.Cast<Form>().Where(f => f != this && f.Visible).ToList())
        {
            if (f.Modal) f.DialogResult = DialogResult.Cancel;
            else
            {
                f.Hide();
                _formsHiddenByLock.Add(f);
            }
        }
        foreach (Control c in Controls)
        {
            if (c == _lockCover || !c.Visible) continue;
            c.Visible = false;
            _hiddenByLock.Add(c);
        }
        _hostTree.Nodes.Clear();

        _unlockPanel?.Dispose();
        _unlockPanel = new UnlockPanel(_lockFile!, _hello,
            "ttmux はロックされています",
            startup ? "登録したホストとマクロを開くには、ロックを開いてください。" : "しばらく操作がなかったか、手でロックしました。開くと元の画面に戻ります。");
        _unlockPanel.Unlocked += OnUnlocked;
        _lockCover.Controls.Clear();
        _lockCover.Controls.Add(_unlockPanel);
        _lockCover.Resize -= CenterUnlockPanel;
        _lockCover.Resize += CenterUnlockPanel;
        _lockCover.Visible = true;
        _lockCover.BringToFront();
        CenterUnlockPanel(null, EventArgs.Empty);
        _unlockPanel.FocusInput();
        Text = "ttmux(ロック中)";
    }

    private void CenterUnlockPanel(object? sender, EventArgs e)
    {
        if (_unlockPanel == null) return;
        _unlockPanel.Location = new Point(
            Math.Max(0, (_lockCover.ClientSize.Width - _unlockPanel.Width) / 2),
            Math.Max(0, (_lockCover.ClientSize.Height - _unlockPanel.Height) / 3));
    }

    private void OnUnlocked(LockKey key)
    {
        _lockKey = key;
        _locked = false;
        _lockCover.Visible = false;
        _lockCover.Controls.Clear();
        _unlockPanel?.Dispose();
        _unlockPanel = null;
        foreach (var c in _hiddenByLock) c.Visible = true;
        _hiddenByLock.Clear();
        foreach (var f in _formsHiddenByLock.Where(f => !f.IsDisposed)) f.Show();
        _formsHiddenByLock.Clear();
        Text = "ttmux";
        ResumeViewAfterLock();
        RefreshSidebar();
        ShowCurrentTab();
        CurrentTab?.FocusedPane?.FocusTerminal();
        StartIdleTimer();
        SetHint("ロックを開きました。");
    }

    /// <summary>view に送っているペインは、ロックの間 view から外す(view にも中身を見せない)。開いたら送り直す。</summary>
    private void PauseViewForLock()
    {
        if (_viewServer == null || _viewShare.Count == 0) return;
        _viewPanesBeforeLock.AddRange(_viewShare.Panes);
        foreach (var p in _viewPanesBeforeLock) QueueViewMessages(_viewShare.Remove(p));
        UpdateViewMarks();
    }

    private void ResumeViewAfterLock()
    {
        if (_viewPanesBeforeLock.Count == 0) return;
        foreach (var p in _viewPanesBeforeLock.Where(p => !p.IsDisposed && !_viewShare.Contains(p)))
        {
            if (_viewShare.Add(p, LookOf(p)) is { } added) QueueViewMessages(new[] { added });
            OnViewPaneAdded(p);
        }
        _viewPanesBeforeLock.Clear();
        UpdateViewMarks();
    }

    private void StartIdleTimer()
    {
        if (_lockFile != null && !_locked && _settings.LockIdleMinutes > 0) _idleTimer.Start();
        else _idleTimer.Stop();
    }

    /// <summary>PC をしばらく操作していなければロックする(ほかのアプリの操作も含めて数える)。</summary>
    private void CheckIdle()
    {
        if (_lockFile == null || _locked || _settings.LockIdleMinutes <= 0) return;
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return;
        var idleMs = unchecked((uint)Environment.TickCount - info.dwTime);
        if (idleMs >= (ulong)_settings.LockIdleMinutes * 60_000) LockNow();
    }

    /// <summary>今の設定を確かめる(ロックしているときは、設定を変える前にもう一度開いてもらう)。</summary>
    private bool ConfirmIdentity()
    {
        if (_lockFile == null) return true;
        using var dlg = new Form
        {
            Text = "本人の確かめ",
            Font = Theme.UiFont(),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16),
        };
        var panel = new UnlockPanel(_lockFile, _hello, "ロックの設定を変えます", "今の開け方で、もう一度開いてください。");
        var ok = false;
        panel.Unlocked += key =>
        {
            key.Dispose();
            ok = true;
            dlg.DialogResult = DialogResult.OK;
        };
        var cancel = new Button { Text = "やめる", DialogResult = DialogResult.Cancel, AutoSize = true };
        var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        root.Controls.Add(panel);
        root.Controls.Add(cancel);
        dlg.Controls.Add(root);
        dlg.CancelButton = cancel;
        dlg.Shown += (_, _) => panel.FocusInput();
        dlg.ShowDialog(this);
        return ok;
    }

    /// <summary>ロックの設定を開き、オン・オフや開け方を変える。</summary>
    private async void OpenLockSettings()
    {
        if (_locked) return;
        if (!ConfirmIdentity()) return;
        using var dlg = new LockSettingsForm(_lockFile, _settings.LockIdleMinutes, _hello);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        _settings.LockIdleMinutes = dlg.IdleMinutes;
        JsonStore.Save(_paths.SettingsFile, _settings);

        HostsFile hosts;
        try
        {
            hosts = HostsStore.Load(_paths.HostsFile, _lockKey);
        }
        catch (Exception ex) when (ex is HostsLockedException or UnlockException or IOException)
        {
            MessageBox.Show(this, $"登録のファイルを読めないので、ロックの設定を変えられません。\r\n{ex.Message}", "ロック", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            if (!dlg.LockEnabled)
            {
                if (_lockFile == null) { StartIdleTimer(); SetHint("設定を保存しました。"); return; }
                HostsStore.Save(_paths.HostsFile, hosts, null);
                File.Delete(_paths.LockFile);
                if (_lockFile.HasHello) await _hello.DeleteAsync();
                _lockFile = null;
                _lockKey?.Dispose();
                _lockKey = null;
                StartIdleTimer();
                SetHint("ロックをやめました。登録のファイルは暗号化しない形に戻しました。");
                return;
            }

            var current = _lockKey;
            var keepPassword = dlg.UsePassword && dlg.NewPassword == null && _lockFile?.HasPassword == true;
            var keepHello = dlg.UseHello && _lockFile?.HasHello == true;
            UseWaitCursor = true;
            LockKey next;
            try
            {
                var password = dlg.UsePassword && !keepPassword ? dlg.NewPassword : null;
                next = await AppLock.CreateAsync(password, dlg.UseHello && !keepHello ? _hello : null, current, keepPassword, keepHello);
            }
            finally
            {
                UseWaitCursor = false;
            }
            HostsStore.SaveLockFile(_paths.LockFile, next.File);
            HostsStore.Save(_paths.HostsFile, hosts, next);
            if (_lockFile?.HasHello == true && !dlg.UseHello) await _hello.DeleteAsync();
            var wasOn = _lockFile != null;
            _lockFile = next.File;
            if (!ReferenceEquals(current, next)) current?.Dispose();
            _lockKey = next;
            StartIdleTimer();
            SetHint(wasOn ? "ロックの設定を保存しました。" : "ロックをオンにしました。登録のファイルを暗号化しました。次に起動したときからロックします。");
        }
        catch (Exception ex) when (ex is UnlockException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            MessageBox.Show(this, $"ロックの設定を変えられませんでした。\r\n{ex.Message}", "ロック", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    [StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
}
