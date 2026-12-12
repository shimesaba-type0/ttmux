namespace Ttmux.Core.Hosts;

/// <summary>hosts.json(ホストと自動化のマクロ)と、マクロのフォルダーの .ttl から、ランチャーの候補を作る。</summary>
public static class HostCatalog
{
    /// <summary>
    /// 候補を作る。macroFiles はマクロのフォルダーにある .ttl の絶対パス。
    /// hosts.json で使っているマクロは重ねて出さない。フォルダーだけの .ttl は、サブフォルダーの名前をグループにする。
    /// </summary>
    public static List<LaunchItem> Build(HostsFile file, string macroFolder, IEnumerable<string> macroFiles)
    {
        var items = new List<LaunchItem>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in file.Hosts)
        {
            if (string.IsNullOrWhiteSpace(h.Name)) continue;
            var macro = ResolveMacro(h.Macro, macroFolder);
            if (macro != null) used.Add(Path.GetFullPath(macro));
            items.Add(new LaunchItem
            {
                Name = h.Name.Trim(),
                MacroPath = macro,
                Host = string.IsNullOrWhiteSpace(h.Host) ? null : h.Host.Trim(),
                Args = string.IsNullOrWhiteSpace(h.Args) ? null : h.Args.Trim(),
                Group = h.Group,
                Sub = h.Sub,
                Env = h.Env,
                Tags = h.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim().TrimStart('#')).ToList(),
                Fg = h.Fg,
                Bg = h.Bg,
                Kind = LaunchKind.Host,
            });
        }

        foreach (var m in file.Macros)
        {
            if (string.IsNullOrWhiteSpace(m.Name)) continue;
            var macro = ResolveMacro(m.Macro, macroFolder);
            if (macro == null) continue;
            used.Add(Path.GetFullPath(macro));
            items.Add(new LaunchItem
            {
                Name = m.Name.Trim(),
                MacroPath = macro,
                Group = m.Group,
                Sub = m.Sub,
                Tags = m.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim().TrimStart('#')).ToList(),
                Kind = LaunchKind.Automation,
            });
        }

        foreach (var path in macroFiles.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var full = Path.GetFullPath(path);
            if (used.Contains(full)) continue;
            var rel = string.IsNullOrEmpty(macroFolder) ? Path.GetFileName(full) : Path.GetRelativePath(macroFolder, full);
            var parts = rel.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            items.Add(new LaunchItem
            {
                Name = Path.GetFileNameWithoutExtension(full),
                MacroPath = full,
                Group = parts.Length >= 2 ? parts[0] : null,
                Sub = parts.Length >= 3 ? parts[1] : null,
                Kind = LaunchKind.Folder,
            });
        }
        return items;
    }

    public static string? ResolveMacro(string? macro, string macroFolder)
    {
        if (string.IsNullOrWhiteSpace(macro)) return null;
        macro = macro.Trim().Trim('"');
        if (Path.IsPathRooted(macro) || string.IsNullOrEmpty(macroFolder)) return macro;
        return Path.Combine(macroFolder, macro);
    }

    /// <summary>マクロのフォルダーの .ttl をサブフォルダーも含めて探す。</summary>
    public static IEnumerable<string> FindMacros(string macroFolder)
    {
        if (string.IsNullOrEmpty(macroFolder) || !Directory.Exists(macroFolder)) return Array.Empty<string>();
        try
        {
            return Directory.EnumerateFiles(macroFolder, "*.ttl", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 4 }).ToList();
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
    }
}
