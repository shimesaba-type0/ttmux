using System.Net.WebSockets;

namespace Ttmux.Core.View;

/// <summary>view 側。本体につないで hello を送り、welcome を受け取る。</summary>
public sealed class ViewClient : IAsyncDisposable
{
    private ViewClient(ViewConnection connection, ViewMessage welcome)
    {
        Connection = connection;
        Welcome = welcome;
    }

    public ViewConnection Connection { get; }

    /// <summary>本体からの welcome(接続の番号と、選ばれた表示の形式)。</summary>
    public ViewMessage Welcome { get; }

    public string Format => Welcome.Format ?? "";

    /// <summary>ws://host:port/ttmux-view の形。IPv6 は [ ] で囲む。</summary>
    public static Uri BuildUri(string host, int port)
    {
        var h = host.Contains(':') && !host.StartsWith('[') ? $"[{host}]" : host;
        return new Uri($"ws://{h}:{port}{ViewProtocol.Path}");
    }

    /// <summary>本体につなぐ。断られたら ViewRejectedException。</summary>
    public static async Task<ViewClient> ConnectAsync(string host, int port, string token, IReadOnlyList<string> formats, string clientName, CancellationToken ct = default)
    {
        var ws = new ClientWebSocket();
        ws.Options.Proxy = null;
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        try
        {
            await ws.ConnectAsync(BuildUri(host, port), ct).ConfigureAwait(false);
        }
        catch
        {
            ws.Dispose();
            throw;
        }
        var conn = new ViewConnection(ws);
        try
        {
            await conn.SendAsync(new ViewMessage
            {
                Type = ViewMessageTypes.Hello,
                Proto = ViewProtocol.Name,
                Token = token,
                Formats = formats.ToList(),
                Client = clientName,
            }, ct).ConfigureAwait(false);
            var reply = await conn.ReceiveAsync(ct).ConfigureAwait(false);
            if (reply == null) throw new ViewRejectedException("closed");
            if (reply.Message.Type == ViewMessageTypes.Bye) throw new ViewRejectedException(reply.Message.Reason ?? "");
            if (reply.Message.Type != ViewMessageTypes.Welcome) throw new ViewProtocolException("welcome が来ませんでした");
            return new ViewClient(conn, reply.Message);
        }
        catch
        {
            await conn.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public Task SendAsync(ViewMessage message, CancellationToken ct = default) => Connection.SendAsync(message, ct);

    public Task<ViewFrame?> ReceiveAsync(CancellationToken ct = default) => Connection.ReceiveAsync(ct);

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}

/// <summary>本体に断られたとき。Reason は bye の理由。</summary>
public sealed class ViewRejectedException : Exception
{
    public ViewRejectedException(string reason) : base(Describe(reason)) => Reason = reason;

    public string Reason { get; }

    public static string Describe(string reason) => reason switch
    {
        ViewByeReasons.BadToken => "合言葉が合いません",
        ViewByeReasons.UnsupportedProtocol => "ttmux の版が合いません",
        ViewByeReasons.NoCommonFormat => "表示の形式が合いません",
        ViewByeReasons.Closing => "ttmux が終了しました",
        "closed" => "あいさつの途中で切れました",
        _ => $"断られました({reason})",
    };
}
