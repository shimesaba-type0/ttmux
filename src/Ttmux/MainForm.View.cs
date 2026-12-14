using System.Diagnostics;
using System.Net.Sockets;
using Ttmux.Core.Input;
using Ttmux.Core.View;
using Ttmux.Panes;
using Ttmux.Ui;
using Ttmux.ViewWindow;

namespace Ttmux;

/// <summary>
/// ペインを view ウィンドウに送る側。送る・外す、一時停止、大きく表示。
/// 通信は ttmux-view/0.1(docs/ttmux-view-0.1.md)。
/// </summary>
internal sealed partial class MainForm
{
    private readonly ViewShare<PaneView> _viewShare = new();
    private ViewServer? _viewServer;
    private Process? _viewProcess;
    private Task _viewQueue = Task.CompletedTask;
    private readonly System.Windows.Forms.Timer _viewTimer = new() { Interval = 500 };
    private readonly ToolStripDropDownButton _viewMenuButton = new("view") { ToolTipText = "ペインを別のウィンドウ(セカンドモニターなど)に映す" };
    private readonly ToolStripStatusLabel _viewLabel = new() { ForeColor = PaneView.ViewColor };

    private void SetupView()
    {
        _tool.Items.Insert(_tool.Items.Count - 2, _viewMenuButton);
        _viewMenuButton.DropDownOpening += (_, _) => BuildViewMenu();
        BuildViewMenu();
        _status.Items.Add(_viewLabel);
        _viewTimer.Tick += (_, _) => SyncViewPanes();
        _viewTimer.Start();
        FormClosed += (_, _) => StopView();
        OnViewSetup();
    }

    private void BuildViewMenu()
    {
        var items = _viewMenuButton.DropDownItems;
        items.Clear();
        items.Add(new ToolStripMenuItem("view ウィンドウを開く", null, (_, _) => OpenViewWindow()));
        var pane = CurrentTab?.FocusedPane;
        items.Add(Item(pane != null && _viewShare.Contains(pane) ? "選択中のペインを view から外す" : "選択中のペインを view に送る",
            PrefixAction.ViewSend, enabled: pane != null));
        items.Add(Item("一時停止", PrefixAction.ViewPause, () => ToggleViewPause()));
        ((ToolStripMenuItem)items[^1]).Checked = _viewShare.Paused;
        items.Add(new ToolStripMenuItem("送っているペインを全部外す", null, (_, _) => RemoveAllFromView()) { Enabled = _viewShare.Count > 0 });
        items.Add(new ToolStripSeparator());
        items.Add(new ToolStripMenuItem("view の接続先と合言葉…", null, (_, _) => ShowViewConnectionInfo()));
    }

    /// <summary>ペインの右クリックの view の項目。</summary>
    private void AddViewPaneItems(ContextMenuStrip menu, PaneView pane)
    {
        var sent = _viewShare.Contains(pane);
        menu.Items.Add(Item(sent ? "view から外す" : "view に送る", PrefixAction.ViewSend, () => ToggleViewSend(pane)));
        var spot = Item("view でこのペインだけ大きく", PrefixAction.ViewSpotlight, () => ToggleViewSpotlight(pane), enabled: sent);
        spot.Checked = sent && ReferenceEquals(_viewShare.Spotlight, pane);
        menu.Items.Add(spot);
        var input = Item("view からの入力を許可", PrefixAction.ViewInput, () => ToggleViewInput(pane), enabled: sent);
        input.Checked = _viewShare.IsInputAllowed(pane);
        menu.Items.Add(input);
        menu.Items.Add(new ToolStripMenuItem("view に送るログを指定…", null, (_, _) => PickVtLog(pane))
        {
            Enabled = sent,
            ToolTipText = "Tera Term のログが自動で見つからないときに選びます。選んだログから文字で view に送ります。",
        });
        if (HasManualVtLog(pane))
            menu.Items.Add(new ToolStripMenuItem("ログの指定をやめる(自動で探す)", null, (_, _) => ClearVtLog(pane)));
        var pause = Item("view を一時停止", PrefixAction.ViewPause, () => ToggleViewPause(), enabled: _viewShare.Count > 0);
        pause.Checked = _viewShare.Paused;
        menu.Items.Add(pause);
    }

    /// <summary>タブの右クリックの view の項目。</summary>
    private void AddViewTabItems(ContextMenuStrip menu, int index)
    {
        var tab = _tabs[index];
        if (tab.Memo != null) return;
        menu.Items.Add(new ToolStripMenuItem("このタブのペインを全部 view へ", null, (_, _) => SendTabToView(tab, true))
        {
            Enabled = tab.Panes.Any(p => !_viewShare.Contains(p)),
        });
        menu.Items.Add(new ToolStripMenuItem("このタブのペインを全部 view から外す", null, (_, _) => SendTabToView(tab, false))
        {
            Enabled = tab.Panes.Any(_viewShare.Contains),
        });
    }

    /// <summary>トリガーのあとのキーで呼ばれる view の操作。扱ったら true。</summary>
    private bool RunViewAction(PrefixAction action, PaneView? pane)
    {
        switch (action)
        {
            case PrefixAction.ViewSend:
                if (pane != null) ToggleViewSend(pane);
                return true;
            case PrefixAction.ViewPause:
                ToggleViewPause();
                return true;
            case PrefixAction.ViewSpotlight:
                if (pane != null) ToggleViewSpotlight(pane);
                return true;
            case PrefixAction.ViewInput:
                if (pane != null) ToggleViewInput(pane);
                return true;
        }
        return false;
    }

    internal void ToggleViewSend(PaneView pane)
    {
        if (_viewShare.Contains(pane))
        {
            RemoveFromView(pane);
            SetHint($"{pane.PaneName} を view から外しました。");
        }
        else
        {
            if (!EnsureViewServer()) return;
            if (_viewShare.Add(pane, LookOf(pane)) is { } added) QueueViewMessages(new[] { added });
            OnViewPaneAdded(pane);
            if (_settings.ViewListenMode != ViewEndpoints.ManualMode && _viewServer!.Sessions.Count == 0) LaunchViewWindow();
            SetHint($"{pane.PaneName} を view に送りました。もう一度押すと外します。");
        }
        UpdateViewMarks();
    }

    private void SendTabToView(WorkspaceTab tab, bool send)
    {
        foreach (var p in tab.Panes.ToList())
            if (_viewShare.Contains(p) != send) ToggleViewSend(p);
    }

    private void RemoveAllFromView()
    {
        foreach (var p in _viewShare.Panes.ToList()) RemoveFromView(p);
        UpdateViewMarks();
        SetHint("view に送っていたペインを全部外しました。");
    }

    private void ToggleViewPause()
    {
        if (_viewServer == null || _viewShare.Count == 0)
        {
            SetHint("view に送っているペインがありません。");
            return;
        }
        QueueViewMessages(new[] { _viewShare.SetPaused(!_viewShare.Paused) });
        if (!_viewShare.Paused) OnViewResumed();
        SetHint(_viewShare.Paused ? "view を一時停止しました。view は最後の画面のまま止まります。" : "view を再開しました。");
        UpdateViewMarks();
    }

    private void ToggleViewSpotlight(PaneView pane)
    {
        if (_viewShare.ToggleSpotlight(pane) is not { } m)
        {
            SetHint("view に送っていないペインです。先に view に送ってください。");
            return;
        }
        QueueViewMessages(new[] { m });
        SetHint(m.Pane != null ? $"view で {pane.PaneName} を大きく表示しています。" : "view の大きく表示を戻しました。");
    }

    private void RemoveFromView(PaneView pane)
    {
        if (_viewShare.IdOf(pane) is { } id) OnViewPaneRemoving(id);
        QueueViewMessages(_viewShare.Remove(pane));
    }

    /// <summary>ペインが閉じたら view からも外す。</summary>
    private void ForgetViewPane(PaneView pane)
    {
        if (!_viewShare.Contains(pane)) return;
        RemoveFromView(pane);
        UpdateViewMarks();
    }

    /// <summary>名前やタブ、大きさが変わっていたら view に知らせる。</summary>
    private void SyncViewPanes()
    {
        if (_viewServer == null) return;
        foreach (var p in _viewShare.Panes.ToList())
        {
            if (p.IsDisposed)
            {
                ForgetViewPane(p);
                continue;
            }
            var msgs = _viewShare.Update(p, LookOf(p));
            if (msgs.Count > 0) QueueViewMessages(msgs);
        }
        UpdateViewStatus();
    }

    private ViewPaneLook LookOf(PaneView pane)
    {
        var tab = _tabs.FirstOrDefault(t => t.Panes.Contains(pane));
        var c = pane.HeaderColor;
        var size = pane.Host.ClientSize;
        return new ViewPaneLook(pane.PaneName, tab?.Title ?? "切り離し中", $"#{c.R:x2}{c.G:x2}{c.B:x2}", size.Width, size.Height);
    }

    private void UpdateViewMarks()
    {
        foreach (var p in AllPanes())
        {
            p.IsInView = _viewShare.Contains(p);
            p.ViewInputAllowed = _viewShare.IsInputAllowed(p);
        }
        foreach (var h in _tabBar.Items)
            h.HasViewPane = h.Tag is WorkspaceTab t && t.Panes.Any(_viewShare.Contains);
        _tabBar.Invalidate();
        UpdateViewStatus();
    }

    private void UpdateViewStatus()
    {
        if (_viewServer == null)
        {
            _viewLabel.Text = "";
            return;
        }
        var sessions = _viewServer.Sessions.Count;
        var state = _viewShare.Paused ? "・一時停止中" : "";
        if (_viewInputDropped > 0) state += $"・入力を {_viewInputDropped} 件捨てました";
        _viewLabel.Text = sessions == 0
            ? $"view: 待っています({_viewShare.Count} 枚){state}"
            : $"view: {sessions} 台に {_viewShare.Count} 枚{state}";
    }

    /// <summary>待ち受けを始める(まだなら)。始められなければ知らせて false。</summary>
    private bool EnsureViewServer()
    {
        if (_viewServer != null) return true;
        if (!ViewEndpoints.TryResolve(_settings, out var endpoint, out var error))
        {
            MessageBox.Show(this, $"view との通信の設定が正しくありません。\r\n{error}\r\n\r\n設定の「view との通信」を確かめてください。",
                "view", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        var server = new ViewServer(endpoint, ViewToken.Create(), ViewFormatsOffered());
        try
        {
            server.Start();
        }
        catch (SocketException ex)
        {
            MessageBox.Show(this, $"{endpoint} で待ち受けられませんでした。\r\nほかのプログラムがそのポートを使っているかもしれません。\r\n\r\n{ex.Message}",
                "view", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        server.SessionStarted += s => BeginInvokeSafe(() => OnViewSessionStarted(s));
        server.SessionEnded += _ => BeginInvokeSafe(UpdateViewStatus);
        server.MessageReceived += (s, f) => BeginInvokeSafe(() => OnViewMessage(s, f));
        _viewServer = server;
        UpdateViewStatus();
        return true;
    }

    private void BeginInvokeSafe(Action action)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(action);
    }

    /// <summary>つながったばかりの view に、いま送っているペインと状態を伝える。</summary>
    private void OnViewSessionStarted(ViewSession session)
    {
        var greeting = _viewShare.Greeting();
        MarkGreetingFormats(session, greeting);
        QueueView(async () =>
        {
            foreach (var m in greeting) await session.SendAsync(m);
        });
        OnViewSessionGreeted(session);
        UpdateViewStatus();
        SetHint("view がつながりました。");
    }

    private void OnViewMessage(ViewSession session, ViewFrame frame)
    {
        var m = frame.Message;
        if (m.Type == ViewMessageTypes.Resync && _viewShare.PaneOf(m.Pane) is { } pane) OnViewResync(session, pane);
        else OnMoreViewMessage(session, frame);
    }

    /// <summary>view へ順番どおりに送る。前の送信が終わってから次を送る。</summary>
    private void QueueViewMessages(IEnumerable<ViewMessage> messages)
    {
        var server = _viewServer;
        if (server == null) return;
        var list = messages.ToList();
        if (list.Count == 0) return;
        QueueView(async () =>
        {
            foreach (var m in list) await server.BroadcastAsync(m);
        });
    }

    private readonly object _viewQueueLock = new();

    /// <summary>送信を列の最後に積む。どのスレッドから呼んでもよい。積んだ送信が終わると終わる Task を返す。</summary>
    private Task QueueView(Func<Task> send)
    {
        lock (_viewQueueLock)
        {
            _viewQueue = _viewQueue.ContinueWith(async _ =>
        {
            try
            {
                await send();
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException or System.Net.WebSockets.WebSocketException)
            {
                // 切れた view は ViewServer が一覧から外す
            }
        }, TaskScheduler.Default).Unwrap();
            return _viewQueue;
        }
    }

    /// <summary>メニューの「view ウィンドウを開く」。</summary>
    private void OpenViewWindow()
    {
        if (!EnsureViewServer()) return;
        LaunchViewWindow();
    }

    /// <summary>同じ exe を --view で起動する。合言葉は標準入力で渡す。もう開いていれば何もしない。</summary>
    private void LaunchViewWindow()
    {
        if (_viewServer == null) return;
        if (_viewProcess is { HasExited: false })
        {
            SetHint("view ウィンドウはもう開いています。");
            return;
        }
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe))
        {
            SetHint("ttmux の場所が分からないので、view ウィンドウを開けませんでした。");
            return;
        }
        var ep = _viewServer.LocalEndPoint;
        var host = ViewEndpoints.ConnectAddressFor(ep.Address).ToString();
        try
        {
            var psi = new ProcessStartInfo(exe, ViewLaunchOptions.BuildArguments(host, ep.Port))
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
            };
            _viewProcess = Process.Start(psi);
            if (_viewProcess == null) return;
            _viewProcess.StandardInput.WriteLine(_viewServer.Token);
            _viewProcess.StandardInput.Close();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            SetHint("view ウィンドウを開けませんでした: " + ex.Message);
        }
    }

    /// <summary>手で view をつなぐとき用に、接続先と合言葉を見せる。</summary>
    private void ShowViewConnectionInfo()
    {
        if (!EnsureViewServer()) return;
        var ep = _viewServer!.LocalEndPoint;
        using var dlg = new ViewInfoForm(ep, _viewServer.Token);
        dlg.ShowDialog(this);
    }

    private void StopView()
    {
        _viewTimer.Stop();
        var server = _viewServer;
        _viewServer = null;
        if (server == null) return;
        try
        {
            Task.Run(async () => await server.DisposeAsync()).Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }
    }

    /// <summary>本体が送れる表示の形式(優先順)。</summary>
    private static IReadOnlyList<string> ViewFormatsOffered() => new[] { ViewFormats.Vt1, ViewFormats.Capture1 };

    // 画面の取り込み(MainForm.ViewCapture.cs)と入力の受け付けで中身を書く。
    partial void OnViewSetup();
    partial void OnViewPaneRemoving(string id);
    partial void OnViewPaneAdded(PaneView pane);
    partial void OnViewResumed();
    partial void OnViewSessionGreeted(ViewSession session);
    partial void OnViewResync(ViewSession session, PaneView pane);
    partial void OnMoreViewMessage(ViewSession session, ViewFrame frame);
}
