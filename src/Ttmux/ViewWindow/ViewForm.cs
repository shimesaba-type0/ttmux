using System.Net.Sockets;
using System.Net.WebSockets;
using Ttmux.Core.View;
using Ttmux.Ui;

namespace Ttmux.ViewWindow;

/// <summary>
/// view ウィンドウ。ttmux 本体から届いたペインの画面を並べて見せる。
/// 既定は見るだけで、ここで打ったキーやクリックは端末に届けない。
/// 本体が入力を許したペインだけ、クリックして選ぶと打ったキーをそのペインに送る。
/// </summary>
internal sealed class ViewForm : Form
{
    private static readonly string[] Formats = { ViewFormats.Vt1, ViewFormats.Capture1 };
    private readonly string _host;
    private readonly int _port;
    private readonly string _token;
    private readonly ViewCanvas _canvas = new() { Dock = DockStyle.Fill };
    private readonly Label _band = new()
    {
        Dock = DockStyle.Top,
        Text = ReadOnlyBand,
        TextAlign = ContentAlignment.MiddleCenter,
        BackColor = Color.FromArgb(0x3A, 0x30, 0x10),
        ForeColor = Color.FromArgb(0xF1, 0xE6, 0xB8),
        Height = 28,
    };
    private const string ReadOnlyBand = "見るだけの画面です。ここで打ったキーやクリックは端末に届きません。";
    private const string InputBand = "緑の枠のペインは本体が操作を許しています。クリックしてから打つと、そのペインにキーが届きます。それ以外は見るだけです。";
    private readonly ToolStrip _tool = new() { GripStyle = ToolStripGripStyle.Hidden, RenderMode = ToolStripRenderMode.System };
    private readonly ToolStripDropDownButton _layoutButton = new("並べ方");
    private readonly ToolStripButton _reconnect = new("つなぎ直す") { Enabled = false };
    private readonly StatusStrip _status = new() { SizingGrip = true };
    private readonly ToolStripStatusLabel _target = new();
    private readonly ToolStripStatusLabel _count = new();
    private readonly ToolStripStatusLabel _traffic = new();
    private readonly ToolStripStatusLabel _stateLabel = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 1000 };
    private ViewState _state = new();
    private ViewClient? _client;
    private CancellationTokenSource _cts = new();
    private long _lastBytes;

    public ViewForm(string host, int port, string token)
    {
        _host = host;
        _port = port;
        _token = token;

        Text = $"ttmux view: {Display(host)}:{port}";
        AppIcon.ApplyTo(this);
        Font = Theme.UiFont();
        BackColor = Color.FromArgb(0x15, 0x18, 0x1C);
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1280, 800);
        MinimumSize = new Size(480, 320);

        foreach (var kind in Enum.GetValues<ViewLayoutKind>())
        {
            var k = kind;
            _layoutButton.DropDownItems.Add(new ToolStripMenuItem(ViewLayout.DisplayName(k), null, (_, _) => SetLayout(k)) { Tag = k });
        }
        _layoutButton.ToolTipText = "view の中の並べ方(ttmux 本体の並べ方は変わりません)";
        _tool.Items.Add(_layoutButton);
        _reconnect.Click += (_, _) => _ = RunAsync();
        _tool.Items.Add(_reconnect);

        _target.Text = $"接続先 {Display(host)}:{port}";
        _status.Items.Add(_stateLabel);
        _status.Items.Add(_count);
        _status.Items.Add(_traffic);
        _status.Items.Add(_target);

        _canvas.State = _state;
        _canvas.InputText += (pane, text) => _ = SendInputAsync(new ViewMessage { Type = ViewMessageTypes.Input, Pane = pane, Text = text });
        _canvas.InputKey += (pane, key) => _ = SendInputAsync(new ViewMessage { Type = ViewMessageTypes.Input, Pane = pane, Key = key });
        Controls.Add(_canvas);
        Controls.Add(_band);
        Controls.Add(_tool);
        Controls.Add(_status);

        SetLayout(ViewLayoutKind.Auto);
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();
    }

    private static string Display(string host) => host.Contains(':') ? $"[{host}]" : host;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // 画面が 2 枚以上あれば、横の人が見やすいよう、主でない画面に最大化して出す。
        var other = Screen.AllScreens.FirstOrDefault(s => !s.Primary);
        if (other == null) return;
        StartPosition = FormStartPosition.Manual;
        Bounds = other.WorkingArea;
        WindowState = FormWindowState.Maximized;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _ = RunAsync();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _statusTimer.Dispose();
        _cts.Cancel();
        _ = _client?.DisposeAsync();
        base.OnFormClosed(e);
    }

    private void SetLayout(ViewLayoutKind kind)
    {
        _canvas.LayoutKind = kind;
        _layoutButton.Text = $"並べ方: {ViewLayout.DisplayName(kind)}";
        foreach (ToolStripMenuItem item in _layoutButton.DropDownItems)
            item.Checked = item.Tag is ViewLayoutKind k && k == kind;
        _canvas.Invalidate();
    }

    /// <summary>本体につないで、切れるまで受け取り続ける。</summary>
    private async Task RunAsync()
    {
        _reconnect.Enabled = false;
        _cts.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _state = new ViewState();
        _canvas.State = _state;
        _canvas.ClearFrames();
        UpdateInputBand();
        _lastBytes = 0;
        SetNotice("ttmux につないでいます…");
        try
        {
            if (_client != null) await _client.DisposeAsync();
            _client = null;
            using (var connect = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                connect.CancelAfter(TimeSpan.FromSeconds(10));
                _client = await ViewClient.ConnectAsync(_host, _port, _token, Formats, "ttmux --view", connect.Token);
            }
            SetNotice("");
            SetState("つながっています");
            while (!ct.IsCancellationRequested)
            {
                var frame = await _client.ReceiveAsync(ct);
                if (frame == null) break;
                await HandleAsync(frame);
            }
            if (!ct.IsCancellationRequested) Disconnected(_state.ByeReason is { } r ? ViewRejectedException.Describe(r) : "ttmux との接続が切れました");
        }
        catch (ViewRejectedException ex)
        {
            Disconnected("つなげませんでした: " + ex.Message);
        }
        catch (ViewProtocolException ex)
        {
            Disconnected("ttmux から読めないメッセージが届いたので切りました: " + ex.Message);
        }
        catch (Exception ex) when (ex is WebSocketException or SocketException or IOException or OperationCanceledException or ObjectDisposedException)
        {
            if (IsDisposed) return;
            if (!ct.IsCancellationRequested || _client == null)
                Disconnected($"ttmux({Display(_host)}:{_port})につなげませんでした。ttmux が動いているか、アドレスとポートを確かめてください。");
        }
    }

    private void Disconnected(string message)
    {
        if (IsDisposed) return;
        SetNotice(message);
        SetState("切れています");
        _reconnect.Enabled = true;
    }

    private async Task HandleAsync(ViewFrame frame)
    {
        var result = _state.Apply(frame.Message, frame.Payload);
        if (result.SendResync && result.Pane != null) await SendResyncAsync(result.Pane);
        switch (result.Change)
        {
            case ViewChange.FormatChanged when result.Pane != null:
                // 前の形式の画面は捨てて、新しい形式の画面を待つ
                _canvas.RemoveFrame(result.Pane);
                break;
            case ViewChange.Frame when frame.IsBinary && result.Pane != null && _state.Find(result.Pane) is { IsVt: true }:
                _canvas.Invalidate();
                break;
            case ViewChange.Frame when frame.IsBinary && result.Pane != null:
                var bmp = await Task.Run(() => Decode(frame.Payload));
                if (bmp == null)
                {
                    await SendResyncAsync(result.Pane);
                    break;
                }
                if (_state.Find(result.Pane) == null)
                {
                    bmp.Dispose();
                    break;
                }
                _canvas.SetFrame(result.Pane, bmp);
                break;
            case ViewChange.PaneRemoved when result.Pane != null:
                _canvas.RemoveFrame(result.Pane);
                UpdateInputBand();
                break;
            case ViewChange.InputAllowed:
                UpdateInputBand();
                break;
            case ViewChange.Paused:
                SetState("一時停止中");
                _canvas.Invalidate();
                break;
            case ViewChange.Resumed:
                SetState("つながっています");
                _canvas.Invalidate();
                break;
            case ViewChange.Ignored:
                break;
            default:
                _canvas.Invalidate();
                break;
        }
    }

    /// <summary>入力を許されたペインがあるかで、上の帯と選択を変える。</summary>
    private void UpdateInputBand()
    {
        var any = _state.Panes.Any(p => p.InputAllowed);
        _band.Text = any ? InputBand : ReadOnlyBand;
        _band.BackColor = any ? Color.FromArgb(0x12, 0x3A, 0x26) : Color.FromArgb(0x3A, 0x30, 0x10);
        _band.ForeColor = any ? Color.FromArgb(0xC8, 0xF0, 0xD8) : Color.FromArgb(0xF1, 0xE6, 0xB8);
        _canvas.RefreshTarget();
    }

    /// <summary>打ったキーを送る。許されていないペインや一時停止中は送らない(本体も捨てる)。</summary>
    private async Task SendInputAsync(ViewMessage message)
    {
        if (_client == null || _state.Paused || _state.Find(message.Pane!) is not { InputAllowed: true }) return;
        try
        {
            await _client.SendAsync(message, _cts.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private async Task SendResyncAsync(string pane)
    {
        if (_client == null) return;
        try
        {
            await _client.SendAsync(new ViewMessage { Type = ViewMessageTypes.Resync, Pane = pane }, _cts.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private static Bitmap? Decode(ReadOnlyMemory<byte> data)
    {
        try
        {
            using var ms = new MemoryStream(data.ToArray());
            using var img = Image.FromStream(ms);
            return new Bitmap(img);
        }
        catch (Exception e) when (e is ArgumentException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException)
        {
            return null;
        }
    }

    private void SetNotice(string text)
    {
        _canvas.Notice = text;
        _canvas.Invalidate();
    }

    private void SetState(string text) => _stateLabel.Text = text;

    private void UpdateStatus()
    {
        _count.Text = $"表示 {_state.Panes.Count} 枚";
        var bytes = _client?.Connection.BytesReceived ?? 0;
        var rate = Math.Max(0, bytes - _lastBytes);
        _lastBytes = bytes;
        _traffic.Text = $"受信 {FormatBytes(rate)}/秒(計 {FormatBytes(bytes)})";
    }

    private static string FormatBytes(long n) => n switch
    {
        < 1024 => $"{n} B",
        < 1024 * 1024 => $"{n / 1024.0:0.0} KB",
        _ => $"{n / 1024.0 / 1024.0:0.0} MB",
    };
}
