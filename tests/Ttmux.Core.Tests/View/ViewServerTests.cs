using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class ViewServerTests : IAsyncLifetime
{
    private static readonly string[] Capture = { ViewFormats.Capture1 };
    private ViewServer _server = null!;
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromSeconds(20));

    public Task InitializeAsync()
    {
        _server = new ViewServer(new IPEndPoint(IPAddress.Loopback, 0), "right-token", Capture) { HelloTimeout = TimeSpan.FromSeconds(3) };
        _server.Start();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        _timeout.Dispose();
    }

    private int Port => _server.LocalEndPoint.Port;

    [Fact]
    public void ポート_0_なら_OS_が空きを選ぶ()
    {
        Assert.NotEqual(0, Port);
        Assert.Equal(IPAddress.Loopback, _server.LocalEndPoint.Address);
    }

    [Fact]
    public async Task 合言葉が合えば_welcome_が届く()
    {
        var started = new TaskCompletionSource<ViewSession>();
        _server.SessionStarted += s => started.TrySetResult(s);
        await using var client = await ViewClient.ConnectAsync("127.0.0.1", Port, "right-token", new[] { "vt/1", "capture/1" }, "test", _timeout.Token);
        Assert.Equal(ViewProtocol.Name, client.Welcome.Proto);
        Assert.Equal(ViewFormats.Capture1, client.Format);
        Assert.False(client.Welcome.Allowed);
        var session = await started.Task.WaitAsync(_timeout.Token);
        Assert.Equal(client.Welcome.Session, session.Id);
        Assert.Equal("test", session.Client);
    }

    [Fact]
    public async Task 合言葉が違えば断られる()
    {
        var e = await Assert.ThrowsAsync<ViewRejectedException>(() =>
            ViewClient.ConnectAsync("127.0.0.1", Port, "wrong", Capture, "test", _timeout.Token));
        Assert.Equal(ViewByeReasons.BadToken, e.Reason);
        Assert.Empty(_server.Sessions);
    }

    [Fact]
    public async Task 描ける形式が無ければ断られる()
    {
        var e = await Assert.ThrowsAsync<ViewRejectedException>(() =>
            ViewClient.ConnectAsync("127.0.0.1", Port, "right-token", new[] { "vt/1" }, "test", _timeout.Token));
        Assert.Equal(ViewByeReasons.NoCommonFormat, e.Reason);
    }

    [Fact]
    public async Task 本体から絵を送り_view_から入力が届く()
    {
        var started = new TaskCompletionSource<ViewSession>();
        var received = new TaskCompletionSource<ViewFrame>();
        _server.SessionStarted += s => started.TrySetResult(s);
        _server.MessageReceived += (_, f) => received.TrySetResult(f);
        await using var client = await ViewClient.ConnectAsync("127.0.0.1", Port, "right-token", Capture, "test", _timeout.Token);
        await started.Task.WaitAsync(_timeout.Token);

        var image = Enumerable.Range(0, 300_000).Select(i => (byte)i).ToArray();
        await _server.BroadcastBinaryAsync(new ViewMessage { Type = ViewMessageTypes.PaneFrame, Pane = "p1", Seq = 1, Codec = "png", Width = 10, Height = 10 }, image);
        var frame = await client.ReceiveAsync(_timeout.Token);
        Assert.NotNull(frame);
        Assert.True(frame!.IsBinary);
        Assert.Equal("p1", frame.Message.Pane);
        Assert.Equal(image, frame.Payload.ToArray());

        await client.SendAsync(new ViewMessage { Type = ViewMessageTypes.Input, Pane = "p1", Text = "ls" }, _timeout.Token);
        var got = await received.Task.WaitAsync(_timeout.Token);
        Assert.Equal("input", got.Message.Type);
        Assert.Equal("ls", got.Message.Text);
    }

    [Fact]
    public async Task ping_には本体が_pong_を返す()
    {
        await using var client = await ViewClient.ConnectAsync("127.0.0.1", Port, "right-token", Capture, "test", _timeout.Token);
        await client.SendAsync(new ViewMessage { Type = ViewMessageTypes.Ping, Time = 1234 }, _timeout.Token);
        var frame = await client.ReceiveAsync(_timeout.Token);
        Assert.Equal(ViewMessageTypes.Pong, frame!.Message.Type);
        Assert.Equal(1234, frame.Message.Time);
    }

    [Fact]
    public async Task view_が切れたら一覧から消える()
    {
        var ended = new TaskCompletionSource<ViewSession>();
        _server.SessionEnded += s => ended.TrySetResult(s);
        var client = await ViewClient.ConnectAsync("127.0.0.1", Port, "right-token", Capture, "test", _timeout.Token);
        await client.DisposeAsync();
        await ended.Task.WaitAsync(_timeout.Token);
        Assert.Empty(_server.Sessions);
    }

    [Fact]
    public async Task 本体が閉じると_view_に_bye_が届く()
    {
        var started = new TaskCompletionSource<ViewSession>();
        _server.SessionStarted += s => started.TrySetResult(s);
        await using var client = await ViewClient.ConnectAsync("127.0.0.1", Port, "right-token", Capture, "test", _timeout.Token);
        await started.Task.WaitAsync(_timeout.Token);
        await _server.DisposeAsync();
        var frame = await client.ReceiveAsync(_timeout.Token);
        Assert.Equal(ViewMessageTypes.Bye, frame!.Message.Type);
        Assert.Equal(ViewByeReasons.Closing, frame.Message.Reason);
    }

    [Fact]
    public async Task ブラウザーからの接続は_WebSocket_にならない()
    {
        using var ws = new ClientWebSocket();
        ws.Options.Proxy = null;
        ws.Options.SetRequestHeader("Origin", "http://evil.example");
        await Assert.ThrowsAnyAsync<WebSocketException>(() => ws.ConnectAsync(ViewClient.BuildUri("127.0.0.1", Port), _timeout.Token));
    }

    [Fact]
    public async Task あいさつしない相手は時間で切る()
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, Port, _timeout.Token);
        var stream = tcp.GetStream();
        var buf = new byte[16];
        int n;
        try
        {
            n = await stream.ReadAsync(buf, _timeout.Token);
        }
        catch (IOException)
        {
            n = 0; // 切り方によっては RST で届く
        }
        Assert.Equal(0, n);
    }

    [Fact]
    public async Task hello_の前に別のものを送ると切る()
    {
        using var ws = new ClientWebSocket();
        ws.Options.Proxy = null;
        await ws.ConnectAsync(ViewClient.BuildUri("127.0.0.1", Port), _timeout.Token);
        await ws.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"input\",\"text\":\"rm\"}"), WebSocketMessageType.Text, true, _timeout.Token);
        var conn = new ViewConnection(ws);
        var frame = await conn.ReceiveAsync(_timeout.Token);
        Assert.Equal(ViewMessageTypes.Bye, frame!.Message.Type);
        Assert.Equal(ViewByeReasons.Protocol, frame.Message.Reason);
        Assert.Empty(_server.Sessions);
    }

    [Fact]
    public void 形式は本体の優先順で選ぶ()
    {
        Assert.Equal("capture/1", ViewServer.ChooseFormat(new[] { "capture/1", "vt/1" }, new[] { "vt/1", "capture/1" }));
        Assert.Equal("vt/1", ViewServer.ChooseFormat(new[] { "vt/1", "capture/1" }, new[] { "capture/1", "vt/1" }));
        Assert.Null(ViewServer.ChooseFormat(new[] { "capture/1" }, null));
    }
}
