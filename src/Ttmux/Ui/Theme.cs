namespace Ttmux.Ui;

/// <summary>画面の色とフォント。モックの配色に寄せている。</summary>
internal static class Theme
{
    public static readonly Color Back = Color.FromArgb(0xF4, 0xF5, 0xF7);
    public static readonly Color Panel = Color.White;
    public static readonly Color Line = Color.FromArgb(0xD5, 0xD9, 0xDF);
    public static readonly Color Text = Color.FromArgb(0x1F, 0x23, 0x28);
    public static readonly Color SubText = Color.FromArgb(0x6A, 0x73, 0x7D);
    public static readonly Color Accent = Color.FromArgb(0x2F, 0x6F, 0xB8);
    public static readonly Color Prefix = Color.FromArgb(0xE0, 0x8A, 0x1E);
    public static readonly Color Neutral = Color.FromArgb(0x7B, 0x87, 0x94);

    public static Font UiFont(float size = 9f, FontStyle style = FontStyle.Regular) => new("Yu Gothic UI", size, style);
    public static Font MonoFont(float size = 10f) => new("Consolas", size);
}
