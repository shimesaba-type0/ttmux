using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class WebSocketHandshakeTests
{
    private const string Key = "dGhlIHNhbXBsZSBub25jZQ==";

    private static string Request(string path = "/ttmux-view", string extra = "") =>
        $"GET {path} HTTP/1.1\r\nHost: 127.0.0.1:47210\r\nUpgrade: websocket\r\nConnection: keep-alive, Upgrade\r\n" +
        $"Sec-WebSocket-Key: {Key}\r\nSec-WebSocket-Version: 13\r\n{extra}\r\n";

    [Fact]
    public void RFC_6455_の例と同じ_Accept_を作る()
    {
        Assert.Equal("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", WebSocketHandshake.AcceptKey(Key));
    }

    [Fact]
    public void 正しいリクエストには_101_を返す()
    {
        var r = WebSocketHandshake.Evaluate(Request(), ViewProtocol.Path);
        Assert.True(r.Accepted);
        Assert.StartsWith("HTTP/1.1 101 ", r.Response);
        Assert.Contains("Sec-WebSocket-Accept: s3pPLMBiTxaQ9kYGzzhZRbK+xOo=\r\n", r.Response);
        Assert.EndsWith("\r\n\r\n", r.Response);
    }

    [Fact]
    public void ブラウザーからの接続は断る()
    {
        var r = WebSocketHandshake.Evaluate(Request(extra: "Origin: http://evil.example\r\n"), ViewProtocol.Path);
        Assert.False(r.Accepted);
        Assert.StartsWith("HTTP/1.1 403 ", r.Response);
    }

    [Fact]
    public void ちがうパスは断る()
    {
        var r = WebSocketHandshake.Evaluate(Request("/other"), ViewProtocol.Path);
        Assert.False(r.Accepted);
        Assert.StartsWith("HTTP/1.1 404 ", r.Response);
    }

    [Fact]
    public void Upgrade_でないものは断る()
    {
        var r = WebSocketHandshake.Evaluate("GET /ttmux-view HTTP/1.1\r\nHost: x\r\n\r\n", ViewProtocol.Path);
        Assert.False(r.Accepted);
        Assert.StartsWith("HTTP/1.1 400 ", r.Response);
    }

    [Fact]
    public async Task 見出しの終わりまでだけ読む()
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(Request() + "AFTER");
        using var ms = new MemoryStream(bytes);
        var text = await WebSocketHandshake.ReadRequestAsync(ms, CancellationToken.None);
        Assert.Equal(Request(), text);
        Assert.Equal(bytes.Length - 5, ms.Position);
    }
}
