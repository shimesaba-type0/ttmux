using System.Net;
using Ttmux.Core.Config;

namespace Ttmux.Core.View;

/// <summary>view と話すときに待ち受けるアドレスとポートを決める。</summary>
public static class ViewEndpoints
{
    public const string AutoMode = "auto";
    public const string ManualMode = "manual";

    /// <summary>
    /// 設定から待ち受け先を決める。auto は 127.0.0.1 のポート 0(OS が空きを選ぶ)。
    /// manual は設定の IP とポート(1〜65535)。正しくなければ error に理由を入れて false。
    /// </summary>
    public static bool TryResolve(AppSettings settings, out IPEndPoint endpoint, out string? error)
    {
        if (settings.ViewListenMode != ManualMode)
        {
            endpoint = new IPEndPoint(IPAddress.Loopback, 0);
            error = null;
            return true;
        }
        return TryParseManual(settings.ViewAddress, settings.ViewPort, out endpoint, out error);
    }

    /// <summary>手で指定した IP とポートを確かめる。</summary>
    public static bool TryParseManual(string? address, int port, out IPEndPoint endpoint, out string? error)
    {
        endpoint = new IPEndPoint(IPAddress.Loopback, 0);
        var text = (address ?? "").Trim().Trim('[', ']');
        if (!IPAddress.TryParse(text, out var ip))
        {
            error = "IP アドレスとして読めません(名前ではなく 127.0.0.1 のような数字で書いてください)";
            return false;
        }
        if (port is < 1 or > 65535)
        {
            error = "ポートは 1 から 65535 の間で指定してください";
            return false;
        }
        endpoint = new IPEndPoint(ip, port);
        error = null;
        return true;
    }

    /// <summary>このアドレスで待つと、自分の PC の外からも届くか。届くなら警告する。</summary>
    public static bool IsReachableFromOthers(IPAddress address) => !IPAddress.IsLoopback(address);

    /// <summary>
    /// 自分で起動した view がつなぐ先。0.0.0.0 や :: で待っているときは、自分の PC の 127.0.0.1 / ::1 につなぐ。
    /// </summary>
    public static IPAddress ConnectAddressFor(IPAddress listen)
    {
        if (listen.Equals(IPAddress.Any)) return IPAddress.Loopback;
        if (listen.Equals(IPAddress.IPv6Any)) return IPAddress.IPv6Loopback;
        return listen;
    }
}
