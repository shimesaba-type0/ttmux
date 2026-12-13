using System.Text;

namespace Ttmux.Core.Logs;

/// <summary>
/// Tera Term のログファイルを読み、増えた分だけを返す。ファイルは読むだけで、書き込みも鍵もかけない
/// (Tera Term が書き続けられるよう、共有で開く)。
/// </summary>
public sealed class LogFollower
{
    private long _offset;
    private Decoder? _decoder;

    public LogFollower(string path)
    {
        Path = path;
    }

    public string Path { get; }

    /// <summary>
    /// 大きなログは最後の maxBytes だけ読むようにする。読み飛ばしたら true。
    /// 文字の途中から読まないよう、近くに改行があればその次の行の頭から読む。
    /// </summary>
    public bool SkipToTail(long maxBytes)
    {
        using var fs = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = fs.Length;
        if (length <= maxBytes) return false;
        _offset = length - maxBytes;
        fs.Seek(_offset, SeekOrigin.Begin);
        var probe = new byte[(int)Math.Min(4096, maxBytes)];
        var n = fs.Read(probe, 0, probe.Length);
        var nl = Array.IndexOf(probe, (byte)'\n', 0, n);
        if (nl >= 0 && _offset + nl + 1 < length) _offset += nl + 1;
        return true;
    }

    /// <summary>前に読んだところから後ろを読む。ファイルが短くなっていたら(作り直されたら)最初から読む。</summary>
    public string ReadNew()
    {
        using var fs = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (fs.Length < _offset)
        {
            _offset = 0;
            _decoder = null;
        }
        if (fs.Length == _offset) return "";
        fs.Seek(_offset, SeekOrigin.Begin);
        var bytes = new byte[fs.Length - _offset];
        var read = 0;
        while (read < bytes.Length)
        {
            var n = fs.Read(bytes, read, bytes.Length - read);
            if (n == 0) break;
            read += n;
        }
        _offset += read;

        var start = 0;
        if (_decoder == null)
        {
            if (read >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) start = 3;
            _decoder = PickEncoding(bytes.AsSpan(start, read - start)).GetDecoder();
        }
        var chars = new char[_decoder.GetCharCount(bytes, start, read - start)];
        var count = _decoder.GetChars(bytes, start, read - start, chars, 0);
        return new string(chars, 0, count);
    }

    /// <summary>最初に読んだところで文字コードを決める。UTF-8 として読めなければ Shift_JIS。</summary>
    private static Encoding PickEncoding(ReadOnlySpan<byte> head)
    {
        // 末尾が文字の途中で切れていることがあるので、flush しないデコーダーで確かめる
        var strict = new UTF8Encoding(false, throwOnInvalidBytes: true).GetDecoder();
        try
        {
            strict.GetCharCount(head, flush: false);
            return new UTF8Encoding(false);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(932);
        }
    }
}
