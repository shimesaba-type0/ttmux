using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ttmux.Core.View;

/// <summary>
/// メッセージとバイト列の変換。
/// 制御はテキストの JSON 1 つ。絵や端末の出力はバイナリで、
/// 先頭 4 バイト(ビッグエンディアン)に見出しの長さ、続けて見出しの JSON、残りが中身。
/// </summary>
public static class ViewCodec
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static byte[] EncodeText(ViewMessage message) => JsonSerializer.SerializeToUtf8Bytes(message, Json);

    public static ViewMessage DecodeText(ReadOnlySpan<byte> utf8)
    {
        ViewMessage? m;
        try
        {
            m = JsonSerializer.Deserialize<ViewMessage>(utf8, Json);
        }
        catch (JsonException e)
        {
            throw new ViewProtocolException("JSON として読めません: " + e.Message);
        }
        if (m == null || string.IsNullOrEmpty(m.Type)) throw new ViewProtocolException("type がありません");
        return m;
    }

    public static byte[] EncodeBinary(ViewMessage header, ReadOnlySpan<byte> payload)
    {
        var head = EncodeText(header);
        if (head.Length > ViewProtocol.MaxBinaryHeaderBytes) throw new ViewProtocolException("見出しが大きすぎます");
        var buf = new byte[4 + head.Length + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(buf, head.Length);
        head.CopyTo(buf, 4);
        payload.CopyTo(buf.AsSpan(4 + head.Length));
        return buf;
    }

    public static (ViewMessage Header, ReadOnlyMemory<byte> Payload) DecodeBinary(ReadOnlyMemory<byte> data)
    {
        if (data.Length < 4) throw new ViewProtocolException("バイナリが短すぎます");
        var len = BinaryPrimitives.ReadInt32BigEndian(data.Span);
        if (len <= 0 || len > ViewProtocol.MaxBinaryHeaderBytes || len > data.Length - 4)
            throw new ViewProtocolException("見出しの長さが正しくありません");
        var header = DecodeText(data.Span.Slice(4, len));
        return (header, data[(4 + len)..]);
    }

    /// <summary>ログに出す用。合言葉は伏せる。</summary>
    public static string Describe(ViewMessage m)
    {
        var copy = JsonSerializer.Deserialize<ViewMessage>(EncodeText(m), Json)!;
        if (copy.Token != null) copy.Token = "***";
        return Encoding.UTF8.GetString(EncodeText(copy));
    }
}

/// <summary>約束どおりでないメッセージが届いたとき。</summary>
public sealed class ViewProtocolException : Exception
{
    public ViewProtocolException(string message) : base(message) { }
}
