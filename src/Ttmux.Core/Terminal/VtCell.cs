namespace Ttmux.Core.Terminal;

[Flags]
public enum VtStyle : ushort
{
    None = 0,
    Bold = 1,
    Dim = 2,
    Italic = 4,
    Underline = 8,
    Blink = 16,
    Inverse = 32,
    Hidden = 64,
    Strike = 128,
}

/// <summary>
/// 文字の色。既定の色、256 色の番号、RGB のどれか。
/// </summary>
public readonly record struct VtColor
{
    private const int RgbFlag = 0x1000000;

    private VtColor(int value) => Value = value;

    /// <summary>-1 が既定、0〜255 が番号、それ以外は RGB(0x1RRGGBB)。</summary>
    public int Value { get; }

    public static VtColor Default => new(-1);

    public static VtColor Indexed(int index) => new(Math.Clamp(index, 0, 255));

    public static VtColor Rgb(byte r, byte g, byte b) => new(RgbFlag | (r << 16) | (g << 8) | b);

    public bool IsDefault => Value == -1;

    public bool IsIndexed => Value is >= 0 and <= 255;

    public bool IsRgb => (Value & RgbFlag) != 0;

    public int Index => IsIndexed ? Value : -1;

    public (byte R, byte G, byte B) ToRgb() =>
        ((byte)((Value >> 16) & 0xFF), (byte)((Value >> 8) & 0xFF), (byte)(Value & 0xFF));
}

/// <summary>文字の飾り(色と太字など)。</summary>
public readonly record struct VtAttr(VtColor Fg, VtColor Bg, VtStyle Style)
{
    public static VtAttr Default => new(VtColor.Default, VtColor.Default, VtStyle.None);
}

/// <summary>
/// 画面の 1 マス。Text が null なら空白。全角文字は左のマスに Width = 2、右のマスに Width = 0(続き)を入れる。
/// </summary>
public readonly record struct VtCell(string? Text, VtAttr Attr, byte Width)
{
    public static VtCell Blank(VtAttr attr) => new(null, attr, 1);

    public bool IsContinuation => Width == 0;

    /// <summary>このマスに見える文字(空白と続きは空白 1 つ)。</summary>
    public string Display => IsContinuation ? "" : Text ?? " ";
}
