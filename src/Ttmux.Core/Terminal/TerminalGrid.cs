namespace Ttmux.Core.Terminal;

/// <summary>Tera Term の文字の大きさと画面の広さから、桁数と行数を見積もる。</summary>
public static class TerminalGrid
{
    /// <summary>Tera Term の設定ファイルの VTFont(例: "Terminal,0,-12,128")。</summary>
    public readonly record struct VtFont(string Name, int Width, int Height, int CharSet);

    public static bool TryParseVtFont(string? value, out VtFont font)
    {
        font = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var parts = value.Split(',');
        if (parts.Length < 3) return false;
        if (!int.TryParse(parts[1].Trim(), out var w) || !int.TryParse(parts[2].Trim(), out var h)) return false;
        var cs = parts.Length > 3 && int.TryParse(parts[3].Trim(), out var c) ? c : 0;
        var name = parts[0].Trim();
        if (name.Length == 0 || h == 0) return false;
        font = new VtFont(name, w, h, cs);
        return true;
    }

    /// <summary>ピクセルの広さを 1 文字の幅と高さで割った桁数と行数。最低 1 × 1。</summary>
    public static (int Cols, int Rows) Fit(int pixelWidth, int pixelHeight, int cellWidth, int cellHeight)
    {
        if (cellWidth <= 0 || cellHeight <= 0) return (80, 24);
        var cols = Math.Clamp(pixelWidth / cellWidth, 1, VtScreen.MaxCols);
        var rows = Math.Clamp(pixelHeight / cellHeight, 1, VtScreen.MaxRows);
        return (cols, rows);
    }
}
