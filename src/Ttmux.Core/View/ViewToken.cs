using System.Security.Cryptography;
using System.Text;

namespace Ttmux.Core.View;

/// <summary>接続の合言葉。起動のたびに作り、view を起動するときに渡す。</summary>
public static class ViewToken
{
    /// <summary>推測できない合言葉を作る(32 バイトの乱数を URL で使える Base64 にしたもの)。</summary>
    public static string Create()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    /// <summary>短い番号(接続の番号など)。</summary>
    public static string CreateShortId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();

    /// <summary>合言葉が合っているか。比べる時間で中身が漏れないようにする。</summary>
    public static bool Matches(string? expected, string? actual)
    {
        if (string.IsNullOrEmpty(expected) || actual == null) return false;
        var a = Encoding.UTF8.GetBytes(expected);
        var b = Encoding.UTF8.GetBytes(actual);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}
