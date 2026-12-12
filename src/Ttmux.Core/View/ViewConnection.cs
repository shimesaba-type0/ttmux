using System.Net.WebSockets;

namespace Ttmux.Core.View;

/// <summary>
/// WebSocket 1 本分。メッセージ単位で送り、受け取る。
/// WebSocket は同時に 1 つしか送れないので、送るときは順番待ちにする。
/// </summary>
public sealed class ViewConnection : IAsyncDisposable
{
    private readonly WebSocket _socket;
    private readonly IDisposable? _owner;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private long _bytesSent;
    private long _bytesReceived;

    public ViewConnection(WebSocket socket, IDisposable? owner = null)
    {
        _socket = socket;
        _owner = owner;
    }

    public bool IsOpen => _socket.State == WebSocketState.Open;

    /// <summary>送ったバイト数の合計。</summary>
    public long BytesSent => Interlocked.Read(ref _bytesSent);

    /// <summary>受け取ったバイト数の合計。</summary>
    public long BytesReceived => Interlocked.Read(ref _bytesReceived);

    public Task SendAsync(ViewMessage message, CancellationToken ct = default) =>
        SendRawAsync(ViewCodec.EncodeText(message), WebSocketMessageType.Text, ct);

    public Task SendBinaryAsync(ViewMessage header, ReadOnlyMemory<byte> payload, CancellationToken ct = default) =>
        SendRawAsync(ViewCodec.EncodeBinary(header, payload.Span), WebSocketMessageType.Binary, ct);

    private async Task SendRawAsync(byte[] data, WebSocketMessageType kind, CancellationToken ct)
    {
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _socket.SendAsync(data, kind, endOfMessage: true, ct).ConfigureAwait(false);
            Interlocked.Add(ref _bytesSent, data.Length);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    /// <summary>次の 1 つを受け取る。相手が閉じたら null。約束に合わないものは ViewProtocolException。</summary>
    public async Task<ViewFrame?> ReceiveAsync(CancellationToken ct = default)
    {
        var buffer = new byte[16 * 1024];
        using var ms = new MemoryStream();
        WebSocketMessageType kind;
        while (true)
        {
            ValueWebSocketReceiveResult r;
            try
            {
                r = await _socket.ReceiveAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            }
            catch (WebSocketException)
            {
                return null;
            }
            if (r.MessageType == WebSocketMessageType.Close)
            {
                await CloseQuietlyAsync().ConfigureAwait(false);
                return null;
            }
            kind = r.MessageType;
            var limit = kind == WebSocketMessageType.Text ? ViewProtocol.MaxTextBytes : ViewProtocol.MaxBinaryBytes;
            if (ms.Length + r.Count > limit) throw new ViewProtocolException("メッセージが大きすぎます");
            ms.Write(buffer, 0, r.Count);
            if (r.EndOfMessage) break;
        }
        Interlocked.Add(ref _bytesReceived, ms.Length);
        var data = ms.ToArray();
        if (kind == WebSocketMessageType.Text) return new ViewFrame(ViewCodec.DecodeText(data), ReadOnlyMemory<byte>.Empty, false);
        var (header, payload) = ViewCodec.DecodeBinary(data);
        return new ViewFrame(header, payload, true);
    }

    /// <summary>bye を送ってから閉じる。</summary>
    public async Task ByeAsync(string reason)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            if (IsOpen) await SendAsync(new ViewMessage { Type = ViewMessageTypes.Bye, Reason = reason }, cts.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
        await CloseQuietlyAsync().ConfigureAwait(false);
    }

    private async Task CloseQuietlyAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cts.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException or IOException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseQuietlyAsync().ConfigureAwait(false);
        _socket.Dispose();
        _owner?.Dispose();
    }
}
