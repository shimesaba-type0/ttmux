namespace Ttmux.Core.TeraTerm;

/// <summary>
/// Tera Term が書き込み用に開いているファイルの中から、ログを 1 つ選ぶ。
/// ログの置き場所(LogDefaultPath)の中のものを先に、次に .log と .txt を見る。
/// 設定ファイルや一時ファイルらしいものは選ばない。いくつもあるときは、いちばん最近書かれたもの。
/// </summary>
public static class TeraTermLogPick
{
    private static readonly string[] NotLogs = { ".ini", ".dll", ".exe", ".tmp", ".lock", ".db", ".dat", ".sqlite" };

    public static string? Choose(IEnumerable<string> written, string? logFolder, Func<string, DateTime> lastWrite)
    {
        var candidates = written
            .Where(p => !NotLogs.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (candidates.Count == 0) return null;

        IEnumerable<string> pick = Array.Empty<string>();
        if (!string.IsNullOrWhiteSpace(logFolder))
        {
            var folder = Normalize(logFolder);
            pick = candidates.Where(p => string.Equals(Normalize(Path.GetDirectoryName(p) ?? ""), folder, StringComparison.OrdinalIgnoreCase));
        }
        if (!pick.Any())
            pick = candidates.Where(p => Path.GetExtension(p).Equals(".log", StringComparison.OrdinalIgnoreCase)
                || Path.GetExtension(p).Equals(".txt", StringComparison.OrdinalIgnoreCase));
        if (!pick.Any()) return null;
        return pick.OrderByDescending(SafeLastWrite(lastWrite)).First();
    }

    private static string Normalize(string dir) => dir.Replace('\\', '/').TrimEnd('/');

    private static Func<string, DateTime> SafeLastWrite(Func<string, DateTime> lastWrite) => p =>
    {
        try
        {
            return lastWrite(p);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return DateTime.MinValue;
        }
    };
}
