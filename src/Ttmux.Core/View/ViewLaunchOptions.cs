namespace Ttmux.Core.View;

/// <summary>
/// view として起動するときの引数。
/// ttmux --view [--host アドレス] [--port 番号] [--token-stdin]
/// 合言葉はほかのプロセスから見えないよう、引数ではなく標準入力の 1 行目で受け取る。
/// </summary>
public sealed class ViewLaunchOptions
{
    public const string ViewFlag = "--view";

    public string? Host { get; private set; }
    public int? Port { get; private set; }
    public bool TokenFromStdin { get; private set; }

    /// <summary>つなぎ先が引数で全部分かっているか。分からなければ view が入力欄を出す。</summary>
    public bool HasTarget => Host != null && Port != null;

    /// <summary>view として起動するよう言われているか。</summary>
    public static bool IsViewMode(IEnumerable<string> args) => args.Contains(ViewFlag, StringComparer.OrdinalIgnoreCase);

    public static bool TryParse(IReadOnlyList<string> args, out ViewLaunchOptions options, out string? error)
    {
        options = new ViewLaunchOptions();
        error = null;
        for (var i = 0; i < args.Count; i++)
        {
            var a = args[i];
            switch (a.ToLowerInvariant())
            {
                case ViewFlag:
                    break;
                case "--token-stdin":
                    options.TokenFromStdin = true;
                    break;
                case "--host":
                    if (i + 1 >= args.Count) { error = "--host のあとにアドレスがありません"; return false; }
                    options.Host = args[++i].Trim().Trim('[', ']');
                    break;
                case "--port":
                    if (i + 1 >= args.Count || !int.TryParse(args[++i], out var port) || port is < 1 or > 65535)
                    {
                        error = "--port のあとに 1〜65535 の番号がありません";
                        return false;
                    }
                    options.Port = port;
                    break;
                default:
                    error = $"知らない引数です: {a}";
                    return false;
            }
        }
        return true;
    }

    /// <summary>本体が view を起動するときの引数(合言葉は標準入力で渡す)。</summary>
    public static string BuildArguments(string host, int port) => $"{ViewFlag} --host {host} --port {port} --token-stdin";
}
