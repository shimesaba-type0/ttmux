using System.Collections.Immutable;
using Ttmux.Core.Terminal;
using Ttmux.Core.TeraTerm;
using Ttmux.Core.View;
using Ttmux.Native;
using Ttmux.Panes;

namespace Ttmux;

/// <summary>
/// view に送っているペインのうち、Tera Term がログを取っているものは、ログの文字の流れ(vt/1)で送る。
/// ログを取っていないペインと、vt/1 を描けない view には、これまでどおり画面の絵(capture/1)を送る。
/// ログは読むだけ。どのログかは、Tera Term のプロセスが書き込み用に開いているファイルから探す。
/// </summary>
internal sealed partial class MainForm
{
    private readonly Dictionary<PaneView, VtPaneFeed> _vtFeeds = new();
    /// <summary>右クリックで手で指定したログ。指定したペインは自動では探さない。</summary>
    private readonly Dictionary<PaneView, string> _vtManualLogs = new();
    private readonly System.Windows.Forms.Timer _vtPumpTimer = new() { Interval = 100 };
    private readonly System.Windows.Forms.Timer _vtFindTimer = new() { Interval = 2000 };
    private volatile ImmutableHashSet<string> _vtIds = ImmutableHashSet<string>.Empty;
    private bool _vtFinding;
    private (string Font, uint Dpi, Size Cell)? _vtCell;

    private void SetupVt()
    {
        _vtPumpTimer.Tick += (_, _) => PumpVt();
        _vtFindTimer.Tick += (_, _) => FindVtLogs();
        _vtPumpTimer.Start();
        _vtFindTimer.Start();
        FormClosed += (_, _) =>
        {
            _vtPumpTimer.Stop();
            _vtFindTimer.Stop();
        };
    }

    /// <summary>この view に、このペインを文字の流れで送るか。</summary>
    private bool IsVtFor(ViewSession session, string paneId) =>
        session.Format == ViewFormats.Vt1 && _vtIds.Contains(paneId);

    /// <summary>このペインを絵で受け取る view が 1 つでもあるか(なければ取り込まない)。</summary>
    private bool AnyCaptureViewFor(string paneId) =>
        _viewServer is { } server && server.Sessions.Any(s => !IsVtFor(s, paneId));

    private bool AnyVtView => _viewServer is { } server && server.Sessions.Any(s => s.Format == ViewFormats.Vt1);

    /// <summary>ログの増えた分を読み、文字の流れを受け取る view に送る。一時停止中も画面の写しは進めておく。</summary>
    private void PumpVt()
    {
        if (_vtFeeds.Count == 0 || _viewServer is not { } server) return;
        foreach (var (pane, feed) in _vtFeeds.ToList())
        {
            if (_viewShare.IdOf(pane) is not { } id) continue;
            string text;
            try
            {
                text = feed.Pump();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                var manual = _vtManualLogs.Remove(pane);
                StopVt(pane, manual ? "指定したログを読めなくなったので、指定をやめました" : "ログを読めなくなりました");
                continue;
            }
            if (text.Length == 0 || _viewShare.Paused) continue;
            foreach (var (header, payload) in feed.Outputs(id, text))
                QueueView(() => server.BroadcastBinaryAsync(header, payload, s => IsVtFor(s, id)));
        }
    }

    /// <summary>
    /// 文字の流れを受け取る view があるとき、送っているペインのログを探す。見つかれば文字の流れに切り替え、
    /// ログが閉じられていれば絵に戻す。あわせて、ペインの桁数と行数を見積もり直す。
    /// </summary>
    private void FindVtLogs()
    {
        if (_vtFinding || _viewServer == null) return;
        foreach (var gone in _vtManualLogs.Keys.Where(p => p.IsDisposed).ToList()) _vtManualLogs.Remove(gone);
        ResizeVtFeeds();
        var panes = _viewShare.Panes.Where(p => !p.IsDisposed && p.Host.HasChild).ToList();
        if (panes.Count == 0 || (!AnyVtView && _vtFeeds.Count == 0)) return;

        var pids = new Dictionary<PaneView, uint>();
        foreach (var p in panes)
        {
            Win32.GetWindowThreadProcessId(p.Host.Child, out var pid);
            if (pid != 0) pids[p] = pid;
        }
        if (pids.Count == 0) return;
        var logFolder = LogFolders().FirstOrDefault();
        _vtFinding = true;
        var wanted = pids.Values.ToHashSet();
        Task.Run(() =>
        {
            try
            {
                return OpenFiles.WrittenBy(wanted);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return new Dictionary<uint, List<string>>();
            }
        }).ContinueWith(t => BeginInvokeSafe(() =>
        {
            _vtFinding = false;
            ApplyFoundLogs(pids, t.Result, logFolder);
        }), TaskScheduler.Default);
    }

    private void ApplyFoundLogs(Dictionary<PaneView, uint> pids, Dictionary<uint, List<string>> written, string? logFolder)
    {
        foreach (var (pane, pid) in pids)
        {
            if (pane.IsDisposed || !_viewShare.Contains(pane)) continue;
            _vtFeeds.TryGetValue(pane, out var current);
            if (_vtManualLogs.TryGetValue(pane, out var manual))
            {
                // 手で指定したログは、view から外して戻したとき(ロックのあとなど)にも使い直す。
                if (current != null && string.Equals(current.LogPath, manual, StringComparison.OrdinalIgnoreCase)) continue;
                if (StartVt(pane, manual)) continue;
                // 開けなければ指定をやめて自動で探すのに戻す(2 秒ごとに開き直し続けない)。
                _vtManualLogs.Remove(pane);
                SetHint($"{pane.PaneName}: 指定したログ({Path.GetFileName(manual)})を開けないので、指定をやめました。ログは自動で探します。");
            }
            written.TryGetValue(pid, out var files);
            var log = files == null ? null : TeraTermLogPick.Choose(files, logFolder, File.GetLastWriteTimeUtc);
            _vtFeeds.TryGetValue(pane, out var feed);
            if (feed != null && log != null && string.Equals(feed.LogPath, log, StringComparison.OrdinalIgnoreCase)) continue;
            if (feed != null && log == null)
            {
                StopVt(pane, "ログが閉じられました");
                continue;
            }
            if (log != null) StartVt(pane, log);
        }
    }

    /// <summary>このペインを文字の流れに切り替える(ログが変わったときは読み直す)。読めなければ false。</summary>
    private bool StartVt(PaneView pane, string log)
    {
        if (_viewShare.IdOf(pane) is not { } id || _viewServer is not { } server) return false;
        var (cols, rows) = GridOf(pane);
        VtPaneFeed feed;
        try
        {
            feed = new VtPaneFeed(log, cols, rows, AmbiguousWide());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        var wasVt = _vtFeeds.ContainsKey(pane);
        _vtFeeds[pane] = feed;
        _vtIds = _vtIds.Add(id);
        var format = new ViewMessage { Type = ViewMessageTypes.PaneFormat, Pane = id, Format = ViewFormats.Vt1 };
        var (header, payload) = feed.Snapshot(id);
        QueueView(async () =>
        {
            if (!wasVt) await server.BroadcastAsync(format, s => s.Format == ViewFormats.Vt1);
            await server.BroadcastBinaryAsync(header, payload, s => s.Format == ViewFormats.Vt1);
        });
        SetHint($"{pane.PaneName} は Tera Term のログ({Path.GetFileName(log)})から文字で view に送ります。");
        return true;
    }

    private bool HasManualVtLog(PaneView pane) => _vtManualLogs.ContainsKey(pane);

    /// <summary>
    /// 右クリックの「view に送るログを指定…」。自動で見つからないとき(Tera Term を管理者で動かしているなど)や、
    /// 違うログを選んでしまうときに、このペインのログを手で選ぶ。選んだあとは自動では探さない。
    /// </summary>
    private void PickVtLog(PaneView pane)
    {
        if (!_viewShare.Contains(pane))
        {
            SetHint("view に送っていないペインです。先に view に送ってください。");
            return;
        }
        var log = AskLogFile(pane, "view に送るログを選ぶ");
        if (log == null) return;
        _vtManualLogs[pane] = log;
        if (!StartVt(pane, log))
        {
            _vtManualLogs.Remove(pane);
            SetHint($"{Path.GetFileName(log)} を読めませんでした。別のログを選んでください。");
            return;
        }
        if (!AnyVtView) SetHint($"{pane.PaneName} のログを {Path.GetFileName(log)} にしました。文字で描ける view がつながると、文字で送ります。");
    }

    /// <summary>手で指定したログをやめて、自動で探すのに戻す。</summary>
    private void ClearVtLog(PaneView pane)
    {
        if (!_vtManualLogs.Remove(pane)) return;
        StopVt(pane, null);
        SetHint($"{pane.PaneName} のログの指定をやめました。ログは自動で探します。");
        FindVtLogs();
    }

    /// <summary>このペインを絵に戻す。</summary>
    private void StopVt(PaneView pane, string? reason)
    {
        if (!_vtFeeds.Remove(pane)) return;
        if (_viewShare.IdOf(pane) is not { } id) return;
        _vtIds = _vtIds.Remove(id);
        _viewFrames.Force(id);
        if (_viewServer is { } server)
        {
            var format = new ViewMessage { Type = ViewMessageTypes.PaneFormat, Pane = id, Format = ViewFormats.Capture1 };
            QueueView(() => server.BroadcastAsync(format, s => s.Format == ViewFormats.Vt1));
        }
        if (reason != null) SetHint($"{pane.PaneName}: {reason}。view には画面の絵で送ります。");
    }

    /// <summary>view から外したペインの文字の流れをやめる(view には pane.removed が行く)。</summary>
    private void ForgetVt(string id)
    {
        foreach (var pane in _vtFeeds.Keys.Where(p => _viewShare.IdOf(p) == id).ToList()) _vtFeeds.Remove(pane);
        _vtIds = _vtIds.Remove(id);
    }

    /// <summary>この view に、文字の流れで送っているペインの画面全体を送る。</summary>
    private void SendVtSnapshots(ViewSession session, IEnumerable<PaneView> panes)
    {
        if (session.Format != ViewFormats.Vt1) return;
        foreach (var pane in panes)
        {
            if (!_vtFeeds.TryGetValue(pane, out var feed) || _viewShare.IdOf(pane) is not { } id) continue;
            var (header, payload) = feed.Snapshot(id);
            QueueView(() => ViewServer.SendBinaryToAsync(session, header, payload));
        }
    }

    /// <summary>文字の流れを受け取るすべての view に、画面全体を送り直す(再開したとき)。</summary>
    private void ResendVtSnapshots()
    {
        if (_viewServer is not { } server) return;
        foreach (var (pane, feed) in _vtFeeds)
        {
            if (_viewShare.IdOf(pane) is not { } id) continue;
            var (header, payload) = feed.Snapshot(id);
            QueueView(() => server.BroadcastBinaryAsync(header, payload, s => IsVtFor(s, id)));
        }
    }

    /// <summary>つながったばかりの view へのあいさつに、ペインごとの形式を書き込む。</summary>
    private void MarkGreetingFormats(ViewSession session, IReadOnlyList<ViewMessage> greeting)
    {
        if (session.Format != ViewFormats.Vt1) return;
        foreach (var m in greeting)
            if (m.Type == ViewMessageTypes.PaneAdded && m.Pane != null)
                m.Format = _vtIds.Contains(m.Pane) ? ViewFormats.Vt1 : ViewFormats.Capture1;
    }

    /// <summary>ペインの大きさが変わっていたら、画面の写しの桁数と行数を合わせ、view に画面全体を送り直す。</summary>
    private void ResizeVtFeeds()
    {
        foreach (var (pane, feed) in _vtFeeds.ToList())
        {
            if (pane.IsDisposed || !pane.Host.HasChild) continue;
            var (cols, rows) = GridOf(pane);
            if (!feed.Resize(cols, rows) || _viewShare.IdOf(pane) is not { } id || _viewServer is not { } server) continue;
            var (header, payload) = feed.Snapshot(id);
            QueueView(() => server.BroadcastBinaryAsync(header, payload, s => IsVtFor(s, id)));
        }
    }

    /// <summary>Tera Term の画面の広さと文字の大きさから、桁数と行数を見積もる。</summary>
    private (int Cols, int Rows) GridOf(PaneView pane)
    {
        var hwnd = pane.Host.Child;
        if (hwnd == IntPtr.Zero || !Win32.GetClientRect(hwnd, out var rect)) return (80, 24);
        var cell = CellSize(hwnd);
        return TerminalGrid.Fit(rect.Right - rect.Left, rect.Bottom - rect.Top, cell.Width, cell.Height);
    }

    /// <summary>
    /// Tera Term の 1 文字の幅と高さ。設定ファイルの VTFont と画面の DPI から測る。
    /// 測れないときは 8 × 16 とみなす。
    /// </summary>
    private Size CellSize(IntPtr hwnd)
    {
        var fontValue = ReadBaseIniValue("VTFont") ?? "";
        uint dpi = 96;
        try
        {
            dpi = Win32.GetDpiForWindow(hwnd);
        }
        catch (EntryPointNotFoundException)
        {
        }
        if (dpi == 0) dpi = 96;
        if (_vtCell is { } c && c.Font == fontValue && c.Dpi == dpi) return c.Cell;

        var size = new Size(8, 16);
        if (TerminalGrid.TryParseVtFont(fontValue, out var font))
        {
            var height = (int)Math.Round(font.Height * (double)dpi / 96);
            var width = (int)Math.Round(font.Width * (double)dpi / 96);
            var hfont = Win32.CreateFontW(height, width, 0, 0, 400, 0, 0, 0, (uint)font.CharSet, 0, 0, 0, 0, font.Name);
            if (hfont != IntPtr.Zero)
            {
                var hdc = Win32.GetDC(IntPtr.Zero);
                var old = Win32.SelectObject(hdc, hfont);
                if (Win32.GetTextMetricsW(hdc, out var tm) && tm.tmAveCharWidth > 0 && tm.tmHeight > 0)
                    size = new Size(tm.tmAveCharWidth, tm.tmHeight);
                Win32.SelectObject(hdc, old);
                Win32.ReleaseDC(IntPtr.Zero, hdc);
                Win32.DeleteObject(hfont);
            }
        }
        _vtCell = (fontValue, dpi, size);
        return size;
    }

    /// <summary>幅があいまいな文字を Tera Term が全角で描く設定か(UnicodeAmbiguousWidth=2)。</summary>
    private bool AmbiguousWide() => ReadBaseIniValue("UnicodeAmbiguousWidth")?.Trim() == "2";

    private string? ReadBaseIniValue(string key)
    {
        var ini = TeraTermIni.FindBase(_settings.TeraTermIniPath,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), _settings.TeraTermPath);
        if (ini == null) return null;
        try
        {
            return TeraTermIni.ReadValue(File.ReadAllText(ini, System.Text.Encoding.Latin1), key);
        }
        catch (IOException)
        {
            return null;
        }
    }
}
