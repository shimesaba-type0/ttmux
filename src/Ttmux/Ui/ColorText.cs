namespace Ttmux.Ui;

/// <summary>"#RRGGBB" と Color の変換。</summary>
internal static class ColorText
{
    public static Color Parse(string? text, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        var t = text.Trim().TrimStart('#');
        if (t.Length == 3) t = string.Concat(t.Select(c => $"{c}{c}"));
        if (t.Length != 6) return fallback;
        try
        {
            return Color.FromArgb(Convert.ToInt32(t[..2], 16), Convert.ToInt32(t[2..4], 16), Convert.ToInt32(t[4..], 16));
        }
        catch (FormatException)
        {
            return fallback;
        }
    }

    public static string ToText(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
