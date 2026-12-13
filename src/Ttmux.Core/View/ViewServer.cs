using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;

namespace Ttmux.Core.View;

/// <summary>view からの接続を待ち受ける本体側。合言葉の合わない相手は切る。</summary>
public sealed class ViewServer : IAsyncDisposable
{
    private readonly IPEndPoint _listen;
    private readonly IReadOnlyList<string> _formats;
    private readonly List<ViewSession> _sessions = new();
    private readonly object _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private TcpListener? _listener;
    private Task? _acceptLoop;

    /// <param name="listen">待ち受けるアドレスとポート。ポート 0 なら OS が空きを選ぶ。</param>
    /// <param name="token">合言葉。</param>
    /// <param name="formats">本体が送れる表示の形式。先にあるものほど優先して選ぶ。</param>
    public ViewServer(IPEndPoint listen, string token, IReadOnlyList<string> formats)
    {
        if (string.IsNullOrEmpty(token)) throw new ArgumentException("合言葉が空です", nameof(token));
        _listen = listen;
        Token = token;
        _formats = formats;
    }

    public string Token { get; }

    /// <summary>あいさつ(つなぎ始めと hello)を待つ時間。</summary>
    public TimeSpan HelloTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>実際に待ち受けているアドレスとポート。Start のあとで分かる。</summary>
    public IPEndPoint LocalEndPoint => (IPEndPoint)(_listener ?? throw new InvalidOperationException("まだ始めていません")).LocalEndpoint;

    /// <summary>あいさつが済んだ view が増えたとき。別のスレッドから呼ばれる。</summary>
    public event Action<ViewSession>? SessionStarted;

    /// <summary>view が切れたとき。別のスレッドから呼ばれる。</summary>
    public event Action<ViewSession>? SessionEnded;

    /// <summary>view からメッセージが届いたとき(ping は本体が自分で答えるので来ない)。別のスレッドから呼ばれる。</summary>
    public event Action<ViewSession, ViewFrame>? MessageReceived;

    /// <summary>うまくいかなかった接続のこと。ログに出す用。</summary>
    public event Action<string>? Log;

    public IReadOnlyList<ViewSession> Sessions
    {
        get { lock (_lock) return _sessions.ToList(); }
    }

    public void Start()
    {
        if (_listener != null) return;
        var listener = new TcpListener(_listen);
        if (_listen.Address.Equals(IPAddress.IPv6Any)) listener.Server.DualMode = true;
        listener.Start();
        _listener = listener;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>あいさつが済んだ view すべてに送る。送れなかった view は切る。</summary>
    public Task BroadcastAsync(ViewMessage message) =>
        Task.WhenAll(Sessions.Select(s => SendOrDropAsync(s, c => c.SendAsync(message, _stop.Token))));

    public Task BroadcastBinaryAsync(ViewMessage header, ReadOnlyMemory<byte> payload) =>
        Task.WhenAll(Sessions.Select(s => SendOrDropAsync(s, c => c.SendBinaryAsync(header, payload, _stop.Token))));

    /// <summary>条件に合う view にだけ送る(表示の形式が view ごとに違うとき)。</summary>
    public Task BroadcastAsync(ViewMessage message, Func<ViewSession, bool> where) =>
        Task.WhenAll(Sessions.Where(where).Select(s => SendOrDropAsync(s, c => c.SendAsync(message, _stop.Token))));

    public Task BroadcastBinaryAsync(ViewMessage header, ReadOnlyMemory<byte> payload, Func<ViewSession, bool> where) =>
        Task.WhenAll(Sessions.Where(where).Select(s => SendOrDropAsync(s, c => c.SendBinaryAsync(header, payload, _stop.Token))));

    /// <summary>1 つの view にだけ送る。送れなければその view を切る。</summary>
    public static Task SendToAsync(ViewSession session, ViewMessage message) =>
        SendOrDropAsync(session, c => c.SendAsync(message, session.Cancel));

    public static Task SendBinaryToAsync(ViewSession session, ViewMessage header, ReadOnlyMemory<byte> payload) =>
        SendOrDropAsync(session, c => c.SendBinaryAsync(header, payload, session.Cancel));

    private static async Task SendOrDropAsync(ViewSession s, Func<ViewConnection, Task> send)
    {
        try
        {
            await send(s.Connection).ConfigureAwait(false);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
            s.Abort();
        }
    }

    private async Task AcceptLoopAsync()
    {
        var listener = _listener!;
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }
            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        var remote = client.Client.RemoteEndPoint?.ToString() ?? "?";
        ViewConnection? conn = null;
        ViewSession? session = null;
        try
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            using (var hello = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
            {
                hello.CancelAfter(HelloTimeout);
                var request = await WebSocketHandshake.ReadRequestAsync(stream, hello.Token).ConfigureAwait(false);
                if (request == null)
                {
                    client.Dispose();
                    return;
                }
                var check = WebSocketHandshake.Evaluate(request, ViewProtocol.Path);
                await stream.WriteAsync(Encoding.ASCII.GetBytes(check.Response), hello.Token).ConfigureAwait(false);
                if (!check.Accepted)
                {
                    Log?.Invoke($"{remote}: {check.Error}");
                    client.Dispose();
                    return;
                }

                var ws = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions
                {
                    IsServer = true,
                    KeepAliveInterval = TimeSpan.FromSeconds(20),
                });
                conn = new ViewConnection(ws, client);
                var first = await conn.ReceiveAsync(hello.Token).ConfigureAwait(false);
                session = await GreetAsync(conn, first, remote, hello.Token).ConfigureAwait(false);
            }
            if (session == null) return;

            lock (_lock) _sessions.Add(session);
            SessionStarted?.Invoke(session);
            while (!_stop.IsCancellationRequested)
            {
                var frame = await conn.ReceiveAsync(session.Cancel).ConfigureAwait(false);
                if (frame == null) break;
                var m = frame.Message;
                if (m.Type == ViewMessageTypes.Ping)
                {
                    await conn.SendAsync(new ViewMessage { Type = ViewMessageTypes.Pong, Time = m.Time }, session.Cancel).ConfigureAwait(false);
                    continue;
                }
                if (m.Type == ViewMessageTypes.Bye) break;
                MessageReceived?.Invoke(session, frame);
            }
        }
        catch (ViewProtocolException e)
        {
            Log?.Invoke($"{remote}: {e.Message}");
            if (conn != null) await conn.ByeAsync(ViewByeReasons.Protocol).ConfigureAwait(false);
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException or IOException or ObjectDisposedException or SocketException)
        {
            if (session == null) Log?.Invoke($"{remote}: あいさつの前に切れました");
        }
        finally
        {
            if (session != null)
            {
                lock (_lock) _sessions.Remove(session);
                SessionEnded?.Invoke(session);
            }
            if (conn != null) await conn.DisposeAsync().ConfigureAwait(false);
            else client.Dispose();
        }
    }

    /// <summary>hello を確かめて welcome を返す。断るときは bye を送って null。</summary>
    private async Task<ViewSession?> GreetAsync(ViewConnection conn, ViewFrame? first, string remote, CancellationToken ct)
    {
        if (first == null) return null;
        var hello = first.Message;
        if (first.IsBinary || hello.Type != ViewMessageTypes.Hello)
            throw new ViewProtocolException("最初のメッセージが hello ではありません");
        if (hello.Proto != ViewProtocol.Name)
        {
            Log?.Invoke($"{remote}: 版が合いません({hello.Proto})");
            await conn.ByeAsync(ViewByeReasons.UnsupportedProtocol).ConfigureAwait(false);
            return null;
        }
        if (!ViewToken.Matches(Token, hello.Token))
        {
            Log?.Invoke($"{remote}: 合言葉が合いません");
            await conn.ByeAsync(ViewByeReasons.BadToken).ConfigureAwait(false);
            return null;
        }
        var format = ChooseFormat(_formats, hello.Formats);
        if (format == null)
        {
            Log?.Invoke($"{remote}: 共通の表示の形式がありません");
            await conn.ByeAsync(ViewByeReasons.NoCommonFormat).ConfigureAwait(false);
            return null;
        }
        var session = new ViewSession(ViewToken.CreateShortId(), format, hello.Client ?? "", remote, conn, _stop.Token);
        await conn.SendAsync(new ViewMessage
        {
            Type = ViewMessageTypes.Welcome,
            Proto = ViewProtocol.Name,
            Session = session.Id,
            Format = format,
            Allowed = false,
        }, ct).ConfigureAwait(false);
        return session;
    }

    /// <summary>本体の優先順で、view も描ける形式を 1 つ選ぶ。</summary>
    public static string? ChooseFormat(IReadOnlyList<string> mine, IReadOnlyList<string>? theirs) =>
        theirs == null ? null : mine.FirstOrDefault(f => theirs.Contains(f, StringComparer.Ordinal));

    public async ValueTask DisposeAsync()
    {
        if (_stop.IsCancellationRequested) return;
        foreach (var s in Sessions) await s.Connection.ByeAsync(ViewByeReasons.Closing).ConfigureAwait(false);
        _stop.Cancel();
        _listener?.Stop();
        if (_acceptLoop != null)
        {
            try { await _acceptLoop.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
    }
}

/// <summary>あいさつの済んだ view 1 つ。</summary>
public sealed class ViewSession
{
    private readonly CancellationTokenSource _cancel;

    internal ViewSession(string id, string format, string client, string remote, ViewConnection connection, CancellationToken stop)
    {
        Id = id;
        Format = format;
        Client = client;
        Remote = remote;
        Connection = connection;
        _cancel = CancellationTokenSource.CreateLinkedTokenSource(stop);
    }

    public string Id { get; }

    /// <summary>この view に送る表示の形式。</summary>
    public string Format { get; }

    /// <summary>view が名乗った名前。</summary>
    public string Client { get; }

    /// <summary>相手のアドレスとポート。</summary>
    public string Remote { get; }

    public ViewConnection Connection { get; }

    internal CancellationToken Cancel => _cancel.Token;

    /// <summary>この view を切る。</summary>
    public void Abort() => _cancel.Cancel();

    public Task SendAsync(ViewMessage message) => Connection.SendAsync(message, Cancel);

    public Task SendBinaryAsync(ViewMessage header, ReadOnlyMemory<byte> payload) => Connection.SendBinaryAsync(header, payload, Cancel);
}
