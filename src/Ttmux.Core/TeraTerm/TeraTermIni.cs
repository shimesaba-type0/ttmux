namespace Ttmux.Core.TeraTerm;

/// <summary>
/// Tera Term の設定ファイル(TERATERM.INI)の扱い。色を付けるときは、元のファイルを写して色だけ差し替えたものを
/// /F= で渡す。元のファイルは書き換えない。
/// </summary>
public static class TeraTermIni
{
    private const string Section = "[Tera Term]";

    /// <summary>
    /// 元にする設定ファイルを探す。指定があればそれ、無ければ %APPDATA%\teraterm5、Tera Term のフォルダーの順。
    /// </summary>
    public static string? FindBase(string? overridePath, string appData, string? teraTermExe)
    {
        if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath)) return overridePath;
        var candidates = new List<string>
        {
            Path.Combine(appData, "teraterm5", "TERATERM.INI"),
        };
        if (!string.IsNullOrEmpty(teraTermExe))
        {
            var dir = Path.GetDirectoryName(teraTermExe);
            if (!string.IsNullOrEmpty(dir)) candidates.Add(Path.Combine(dir, "TERATERM.INI"));
        }
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>設定ファイルの文字列の VTColor(文字色と背景色)を差し替える。無ければ [Tera Term] の節に足す。</summary>
    public static string WithVtColor(string iniText, RgbColor fg, RgbColor bg)
    {
        var line = $"VTColor={fg.R},{fg.G},{fg.B},{bg.R},{bg.G},{bg.B}";
        var nl = iniText.Contains("\r\n") ? "\r\n" : "\n";
        var lines = iniText.Replace("\r\n", "\n").Split('\n').ToList();
        var inSection = false;
        var sectionIndex = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            var t = lines[i].Trim();
            if (t.StartsWith('['))
            {
                inSection = t.Equals(Section, StringComparison.OrdinalIgnoreCase);
                if (inSection) sectionIndex = i;
                continue;
            }
            if (inSection && t.StartsWith("VTColor=", StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = line;
                return string.Join(nl, lines);
            }
        }
        if (sectionIndex < 0)
        {
            lines.Insert(0, Section);
            sectionIndex = 0;
        }
        lines.Insert(sectionIndex + 1, line);
        return string.Join(nl, lines);
    }

    /// <summary>VTColor を読む。無ければ false。</summary>
    public static bool TryReadVtColor(string iniText, out RgbColor fg, out RgbColor bg)
    {
        fg = bg = default;
        var inSection = false;
        foreach (var raw in iniText.Replace("\r\n", "\n").Split('\n'))
        {
            var t = raw.Trim();
            if (t.StartsWith('['))
            {
                inSection = t.Equals(Section, StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!inSection || !t.StartsWith("VTColor=", StringComparison.OrdinalIgnoreCase)) continue;
            var parts = t[8..].Split(',').Select(p => int.TryParse(p.Trim(), out var v) ? v : -1).ToArray();
            if (parts.Length < 6 || parts.Any(p => p is < 0 or > 255)) return false;
            fg = new RgbColor((byte)parts[0], (byte)parts[1], (byte)parts[2]);
            bg = new RgbColor((byte)parts[3], (byte)parts[4], (byte)parts[5]);
            return true;
        }
        return false;
    }

    /// <summary>[Tera Term] の項目を 1 つ読む。無ければ null。</summary>
    public static string? ReadValue(string iniText, string key)
    {
        var inSection = false;
        foreach (var raw in iniText.Replace("\r\n", "\n").Split('\n'))
        {
            var t = raw.Trim();
            if (t.StartsWith('['))
            {
                inSection = t.Equals(Section, StringComparison.OrdinalIgnoreCase);
                continue;
            }
            var eq = t.IndexOf('=');
            if (inSection && eq > 0 && t[..eq].Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                return t[(eq + 1)..].Trim();
        }
        return null;
    }

    /// <summary>色ごとの設定ファイルの名前(同じ色なら同じファイルを使い回す)。</summary>
    public static string ColorFileName(RgbColor fg, RgbColor bg) =>
        $"color-{fg.R:X2}{fg.G:X2}{fg.B:X2}-{bg.R:X2}{bg.G:X2}{bg.B:X2}.ini";
}
