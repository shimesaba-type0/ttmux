namespace Ttmux.Core.Hosts;

/// <summary>画面からの登録・編集で使う、hosts.json の書き換え。</summary>
public static class HostsEdit
{
    /// <summary>新しいグループに順に使う色。</summary>
    public static readonly string[] Palette =
    {
        "#2F6FB8", "#7A4FC9", "#2E8B57", "#C2410C", "#B8860B", "#0E7490", "#BE185D", "#4B5563",
    };

    private static readonly char[] TagSeparators = { ',', '、', '，', ' ', '　', '\t', '\r', '\n' };

    /// <summary>「nginx, web #linux」のような入力をタグの並びにする。先頭の # は外し、重なりは除く。</summary>
    public static List<string> ParseTags(string? text)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in (text ?? "").Split(TagSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            var tag = raw.Trim().TrimStart('#');
            if (tag.Length > 0 && seen.Add(tag)) result.Add(tag);
        }
        return result;
    }

    /// <summary>編集の欄に出す形。</summary>
    public static string FormatTags(IEnumerable<string>? tags) => string.Join(", ", tags ?? Array.Empty<string>());

    /// <summary>マクロのフォルダーの中なら相対パスで、外なら絶対パスで書く(フォルダーを移しても登録が生きるように)。</summary>
    public static string StoreMacroPath(string path, string? macroFolder)
    {
        var full = Path.GetFullPath(path.Trim().Trim('"'));
        if (string.IsNullOrWhiteSpace(macroFolder)) return full;
        var folder = Path.GetFullPath(macroFolder);
        var rel = Path.GetRelativePath(folder, full);
        return rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel) ? full : rel;
    }

    /// <summary>ほかのホスト・マクロと名前が重なれば、その説明を返す(ワークスペースの open は名前で探すため)。</summary>
    public static string? NameConflict(HostsFile file, string name, object? self)
    {
        name = name.Trim();
        if (file.Hosts.Any(h => !ReferenceEquals(h, self) && string.Equals(h.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            return $"「{name}」というホストがもうあります。";
        if (file.Macros.Any(m => !ReferenceEquals(m, self) && string.Equals(m.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            return $"「{name}」というマクロがもうあります。";
        return null;
    }

    public static HostGroup? FindGroup(HostsFile file, string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : file.Groups.FirstOrDefault(g => string.Equals(g.Name, name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>グループとサブグループが無ければ作る。空なら何もしない。</summary>
    public static void EnsureGroup(HostsFile file, string? group, string? sub)
    {
        if (string.IsNullOrWhiteSpace(group)) return;
        var g = FindGroup(file, group);
        if (g == null)
        {
            g = new HostGroup { Name = group.Trim(), Color = NextColor(file) };
            file.Groups.Add(g);
        }
        if (!string.IsNullOrWhiteSpace(sub) && !g.Subs.Any(s => string.Equals(s, sub.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            g.Subs.Add(sub.Trim());
    }

    /// <summary>まだ使っていない色。使い切ったら順に戻る。</summary>
    public static string NextColor(HostsFile file)
    {
        var used = file.Groups.Select(g => g.Color).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Palette.FirstOrDefault(c => !used.Contains(c)) ?? Palette[file.Groups.Count % Palette.Length];
    }

    /// <summary>
    /// グループの名前・色・サブグループを変える。中のホストとマクロも付け替える。
    /// 名前を変えたサブグループは付け替え、消したサブグループにいたものはグループの直下へ移す。
    /// renames は「古いサブグループ名 → 新しい名前」。
    /// </summary>
    public static void UpdateGroup(HostsFile file, HostGroup group, string newName, string color, IReadOnlyList<string> subs, IReadOnlyDictionary<string, string>? renames = null)
    {
        var oldName = group.Name;
        newName = newName.Trim();
        group.Name = newName;
        group.Color = color;
        group.Subs = subs.Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var (getGroup, setGroup, getSub, setSub) in Members(file))
        {
            if (!string.Equals(getGroup(), oldName, StringComparison.CurrentCultureIgnoreCase)) continue;
            setGroup(newName);
            var sub = getSub();
            if (sub == null) continue;
            if (renames != null && renames.TryGetValue(sub, out var renamed)) sub = renamed;
            setSub(group.Subs.FirstOrDefault(s => string.Equals(s, sub, StringComparison.CurrentCultureIgnoreCase)));
        }
    }

    /// <summary>グループを消す。中のホストとマクロは消さず、「グループなし」へ移す。</summary>
    public static void DeleteGroup(HostsFile file, HostGroup group)
    {
        file.Groups.Remove(group);
        foreach (var (getGroup, setGroup, _, setSub) in Members(file))
        {
            if (!string.Equals(getGroup(), group.Name, StringComparison.CurrentCultureIgnoreCase)) continue;
            setGroup(null);
            setSub(null);
        }
    }

    /// <summary>グループに入っているホストとマクロの数。</summary>
    public static int CountIn(HostsFile file, string groupName) =>
        file.Hosts.Count(h => string.Equals(h.Group, groupName, StringComparison.CurrentCultureIgnoreCase))
        + file.Macros.Count(m => string.Equals(m.Group, groupName, StringComparison.CurrentCultureIgnoreCase));

    private static IEnumerable<(Func<string?> GetGroup, Action<string?> SetGroup, Func<string?> GetSub, Action<string?> SetSub)> Members(HostsFile file)
    {
        foreach (var h in file.Hosts)
            yield return (() => h.Group, v => h.Group = v, () => h.Sub, v => h.Sub = v);
        foreach (var m in file.Macros)
            yield return (() => m.Group, v => m.Group = v, () => m.Sub, v => m.Sub = v);
    }
}
