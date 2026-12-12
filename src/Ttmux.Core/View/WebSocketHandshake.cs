using System.Security.Cryptography;
using System.Text;

namespace Ttmux.Core.View;

/// <summary>
/// WebSocket のつなぎ始め(HTTP の Upgrade)を受ける側。
/// HttpListener はポート 0(空きポート)で待てず、127.0.0.1 以外では管理者の設定が要るので、自分で読む。
/// </summary>
public static class WebSocketHandshake
{
    private const string Guid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    /// <summary>リクエストの見出しの大きさの上限。</summary>
    public const int MaxRequestBytes = 8 * 1024;

    /// <summary>Sec-WebSocket-Key から Sec-WebSocket-Accept を作る(RFC 6455)。</summary>
    public static string AcceptKey(string key)
    {
        var hash = SHA1.HashData(Encoding.ASCII.GetBytes(key.Trim() + Guid));
        return Convert.ToBase64String(hash);
    }

    /// <summary>
    /// リクエストの見出しを調べる。受けてよければ 101 の応答を、だめなら断りの応答を返す。
    /// ブラウザーの中のページからつながれないように、Origin の付いたリクエストは断る。
    /// </summary>
    public static HandshakeResult Evaluate(string request, string path)
    {
        var lines = request.Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length < 3 || first[0] != "GET" || !first[2].StartsWith("HTTP/1.1", StringComparison.Ordinal))
            return HandshakeResult.Reject(400, "Bad Request", "GET で HTTP/1.1 のリクエストではありません");

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            if (line.Length == 0) break;
            var colon = line.IndexOf(':');
            if (colon <= 0) return HandshakeResult.Reject(400, "Bad Request", "見出しの形が正しくありません");
            var name = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            headers[name] = headers.TryGetValue(name, out var prev) ? prev + ", " + value : value;
        }

        var target = first[1];
        var q = target.IndexOf('?');
        if (q >= 0) target = target[..q];
        if (target != path) return HandshakeResult.Reject(404, "Not Found", $"パスが {path} ではありません");
        if (headers.ContainsKey("Origin")) return HandshakeResult.Reject(403, "Forbidden", "ブラウザーからの接続は受けません");
        if (!HasToken(headers, "Upgrade", "websocket") || !HasToken(headers, "Connection", "upgrade"))
            return HandshakeResult.Reject(400, "Bad Request", "WebSocket の Upgrade ではありません");
        if (!headers.TryGetValue("Sec-WebSocket-Version", out var ver) || ver != "13")
            return HandshakeResult.Reject(426, "Upgrade Required", "WebSocket の版が 13 ではありません", "Sec-WebSocket-Version: 13\r\n");
        if (!headers.TryGetValue("Sec-WebSocket-Key", out var key) || !IsValidKey(key))
            return HandshakeResult.Reject(400, "Bad Request", "Sec-WebSocket-Key が正しくありません");

        var response = "HTTP/1.1 101 Switching Protocols\r\n" +
                       "Upgrade: websocket\r\n" +
                       "Connection: Upgrade\r\n" +
                       $"Sec-WebSocket-Accept: {AcceptKey(key)}\r\n\r\n";
        return new HandshakeResult(true, response, null);
    }

    private static bool HasToken(Dictionary<string, string> headers, string name, string token) =>
        headers.TryGetValue(name, out var v) &&
        v.Split(',').Any(t => t.Trim().Equals(token, StringComparison.OrdinalIgnoreCase));

    private static bool IsValidKey(string key)
    {
        try
        {
            return Convert.FromBase64String(key.Trim()).Length == 16;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>見出しの終わり(空行)まで 1 バイトずつ読む。見出しの後ろを読みすぎないため。</summary>
    public static async Task<string?> ReadRequestAsync(Stream stream, CancellationToken ct)
    {
        var buf = new byte[MaxRequestBytes];
        var len = 0;
        var one = new byte[1];
        while (len < buf.Length)
        {
            var n = await stream.ReadAsync(one, ct).ConfigureAwait(false);
            if (n == 0) return null;
            buf[len++] = one[0];
            if (len >= 4 && buf[len - 4] == '\r' && buf[len - 3] == '\n' && buf[len - 2] == '\r' && buf[len - 1] == '\n')
                return Encoding.ASCII.GetString(buf, 0, len);
        }
        return null;
    }
}

/// <summary>つなぎ始めを調べた結果。Response はそのまま相手に返す。</summary>
public sealed record HandshakeResult(bool Accepted, string Response, string? Error)
{
    public static HandshakeResult Reject(int code, string text, string error, string extraHeaders = "") =>
        new(false, $"HTTP/1.1 {code} {text}\r\n{extraHeaders}Connection: close\r\nContent-Length: 0\r\n\r\n", error);
}
