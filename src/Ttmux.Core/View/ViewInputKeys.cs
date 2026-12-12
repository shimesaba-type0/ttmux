namespace Ttmux.Core.View;

/// <summary>ペインに渡すときの形。文字として渡すか、キーとして押すか。</summary>
public enum ViewStrokeKind
{
    /// <summary>文字(WM_CHAR)。Enter や Ctrl+C もこちら。</summary>
    Char,
    /// <summary>文字にならないキー(WM_KEYDOWN / WM_KEYUP)。矢印や F1 など。</summary>
    VirtualKey,
}

/// <summary>ペインに渡す 1 打ち。Code は文字なら文字コード、キーなら仮想キーコード。</summary>
public readonly record struct ViewKeyStroke(ViewStrokeKind Kind, int Code);

/// <summary>
/// input の key に書けるキーの名前と、それをペインにどう渡すか。
/// 名前は本体と view で同じ表を使う。表にないキーは送らない・受けない。
/// </summary>
public static class ViewInputKeys
{
    private static readonly Dictionary<string, ViewKeyStroke> Table = Build();

    /// <summary>key に書ける名前の一覧。</summary>
    public static IReadOnlyCollection<string> Names => Table.Keys;

    private static Dictionary<string, ViewKeyStroke> Build()
    {
        var t = new Dictionary<string, ViewKeyStroke>(StringComparer.OrdinalIgnoreCase)
        {
            ["Enter"] = new(ViewStrokeKind.Char, '\r'),
            ["Tab"] = new(ViewStrokeKind.Char, '\t'),
            ["Backspace"] = new(ViewStrokeKind.Char, 0x08),
            ["Escape"] = new(ViewStrokeKind.Char, 0x1B),
            ["Up"] = new(ViewStrokeKind.VirtualKey, 0x26),
            ["Down"] = new(ViewStrokeKind.VirtualKey, 0x28),
            ["Left"] = new(ViewStrokeKind.VirtualKey, 0x25),
            ["Right"] = new(ViewStrokeKind.VirtualKey, 0x27),
            ["Home"] = new(ViewStrokeKind.VirtualKey, 0x24),
            ["End"] = new(ViewStrokeKind.VirtualKey, 0x23),
            ["PageUp"] = new(ViewStrokeKind.VirtualKey, 0x21),
            ["PageDown"] = new(ViewStrokeKind.VirtualKey, 0x22),
            ["Insert"] = new(ViewStrokeKind.VirtualKey, 0x2D),
            ["Delete"] = new(ViewStrokeKind.VirtualKey, 0x2E),
        };
        for (var i = 1; i <= 12; i++) t["F" + i] = new(ViewStrokeKind.VirtualKey, 0x70 + i - 1);
        for (var c = 'A'; c <= 'Z'; c++) t["Ctrl+" + c] = new(ViewStrokeKind.Char, c - 'A' + 1);
        return t;
    }

    /// <summary>名前からペインに渡す形を引く。知らない名前なら false。</summary>
    public static bool TryTranslate(string? name, out ViewKeyStroke stroke)
    {
        stroke = default;
        return name != null && Table.TryGetValue(name.Trim(), out stroke);
    }

    /// <summary>
    /// view で押されたキー(仮想キーコードと Ctrl / Alt)から名前を作る。
    /// 文字として打たれるキー(英数字や記号)は名前にしない(text で送る)。
    /// </summary>
    public static string? NameOf(int virtualKey, bool ctrl, bool alt)
    {
        if (alt) return null;
        if (ctrl)
            return virtualKey is >= 'A' and <= 'Z' ? "Ctrl+" + (char)virtualKey : null;
        foreach (var (name, stroke) in Table)
            if (stroke.Kind == ViewStrokeKind.VirtualKey && stroke.Code == virtualKey) return name;
        return virtualKey switch
        {
            0x0D => "Enter",
            0x09 => "Tab",
            0x08 => "Backspace",
            0x1B => "Escape",
            _ => null,
        };
    }

    /// <summary>text として送ってよい文字か。制御文字は key で送るので text には入れない。</summary>
    public static bool IsTextChar(char c) => !char.IsControl(c);

    /// <summary>text をペインに渡す形にする。制御文字は捨てる。</summary>
    public static IEnumerable<ViewKeyStroke> FromText(string text) =>
        text.Where(IsTextChar).Select(c => new ViewKeyStroke(ViewStrokeKind.Char, c));
}
