namespace Ttmux.Core.Hosts;

/// <summary>
/// ランチャーの絞り込み。空白で区切った語をすべて満たす候補を、よく合う順に返す。
/// "#cisco" のように # で始まる語はタグで絞る。
/// </summary>
public static class LauncherFilter
{
    public static List<LaunchItem> Filter(IEnumerable<LaunchItem> items, string query)
    {
        var tokens = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var scored = new List<(LaunchItem item, int score)>();
        foreach (var item in items)
        {
            var total = 0;
            var ok = true;
            foreach (var t in tokens)
            {
                var s = Score(item, t);
                if (s < 0)
                {
                    ok = false;
                    break;
                }
                total += s;
            }
            if (ok) scored.Add((item, total));
        }
        return scored
            .OrderBy(x => x.score)
            .ThenBy(x => x.item.FromHostsFile ? 0 : 1)
            .ThenBy(x => x.item.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.item)
            .ToList();
    }

    /// <summary>1 語の合い具合。小さいほどよく合う。合わなければ -1。</summary>
    public static int Score(LaunchItem item, string token)
    {
        const StringComparison ic = StringComparison.OrdinalIgnoreCase;
        if (token.StartsWith('#'))
        {
            var tag = token[1..];
            if (tag.Length == 0) return 0;
            if (item.Tags.Any(x => x.Equals(tag, ic))) return 0;
            if (item.Tags.Any(x => x.StartsWith(tag, ic))) return 1;
            return -1;
        }
        var name = item.Name;
        if (name.Equals(token, ic)) return 0;
        if (name.StartsWith(token, ic)) return 1;
        if (name.Contains(token, ic)) return 2;
        if ((item.Host?.Contains(token, ic) ?? false) ||
            (item.Group?.Contains(token, ic) ?? false) ||
            (item.Sub?.Contains(token, ic) ?? false) ||
            (item.Env?.Contains(token, ic) ?? false)) return 3;
        if (IsSubsequence(token, name)) return 4;
        return -1;
    }

    private static bool IsSubsequence(string needle, string hay)
    {
        var j = 0;
        foreach (var c in hay)
        {
            if (j < needle.Length && char.ToUpperInvariant(c) == char.ToUpperInvariant(needle[j])) j++;
        }
        return j == needle.Length;
    }
}
