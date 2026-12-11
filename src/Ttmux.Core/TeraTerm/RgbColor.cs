namespace Ttmux.Core.TeraTerm;

/// <summary>赤緑青の色。"#RRGGBB" で読み書きする。</summary>
public readonly record struct RgbColor(byte R, byte G, byte B)
{
    public static bool TryParse(string? text, out RgbColor color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().TrimStart('#');
        if (t.Length == 3) t = string.Concat(t.Select(c => $"{c}{c}"));
        if (t.Length != 6 || !t.All(Uri.IsHexDigit)) return false;
        color = new RgbColor(Convert.ToByte(t[..2], 16), Convert.ToByte(t[2..4], 16), Convert.ToByte(t[4..], 16));
        return true;
    }

    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>16 刻みのスライダーの目盛り(0..16)と値の変換。最後の目盛りは 255。</summary>
    public static byte FromStep(int step) => step >= 16 ? (byte)255 : (byte)(Math.Clamp(step, 0, 16) * 16);

    public static int ToStep(byte value) => value >= 248 ? 16 : (int)Math.Round(value / 16.0);

    /// <summary>明るい色か(上に載せる文字を黒にするか白にするかの判断用)。</summary>
    public bool IsLight => (R * 299 + G * 587 + B * 114) / 1000 >= 140;
}
