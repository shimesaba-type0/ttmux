namespace Ttmux.Core.Input;

/// <summary>
/// トリガーのあとのキーと操作の対応。キーは WinForms の Keys の名前で書く(例: "Left", "Shift+Left", "Z", "Space", "D1", "Oemcomma")。
/// 1 つの操作に複数のキーを割り当てるときは "|" で区切る。
/// </summary>
public sealed class KeyMap
{
    private readonly Dictionary<string, PrefixAction> _byChord = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<PrefixAction, List<string>> _byAction = new();

    public static readonly IReadOnlyDictionary<PrefixAction, string> Defaults = new Dictionary<PrefixAction, string>
    {
        [PrefixAction.FocusLeft] = "Left",
        [PrefixAction.FocusRight] = "Right",
        [PrefixAction.FocusUp] = "Up",
        [PrefixAction.FocusDown] = "Down",
        [PrefixAction.SwapLeft] = "Shift+Left",
        [PrefixAction.SwapRight] = "Shift+Right",
        [PrefixAction.SwapUp] = "Shift+Up",
        [PrefixAction.SwapDown] = "Shift+Down",
        [PrefixAction.Zoom] = "Z",
        [PrefixAction.NextLayout] = "Space",
        [PrefixAction.Launcher] = "F",
        [PrefixAction.Viewer] = "V",
        [PrefixAction.EditMacro] = "E",
        [PrefixAction.TabMoveLeft] = "Shift+Oemcomma|Oemcomma",
        [PrefixAction.TabMoveRight] = "Shift+OemPeriod|OemPeriod",
        [PrefixAction.ShowNumbers] = "Q",
        [PrefixAction.FindWindow] = "W",
        [PrefixAction.Memo] = "M",
        [PrefixAction.EmptyTab] = "C",
        [PrefixAction.Detach] = "D",
        [PrefixAction.ToNewTab] = "N",
        [PrefixAction.Colors] = "K",
        [PrefixAction.TeraTermMenu] = "T",
        [PrefixAction.Float] = "O",
        [PrefixAction.BringForward] = "Oemplus|Shift+Oemplus|Add",
        [PrefixAction.SendBackward] = "OemMinus|Subtract",
        [PrefixAction.ViewSend] = "S",
        [PrefixAction.ViewPause] = "Shift+S",
        [PrefixAction.ViewInput] = "I",
        [PrefixAction.Close] = "X",
        [PrefixAction.Cancel] = "Escape",
        [PrefixAction.Tab1] = "D1|NumPad1",
        [PrefixAction.Tab2] = "D2|NumPad2",
        [PrefixAction.Tab3] = "D3|NumPad3",
        [PrefixAction.Tab4] = "D4|NumPad4",
        [PrefixAction.Tab5] = "D5|NumPad5",
        [PrefixAction.Tab6] = "D6|NumPad6",
        [PrefixAction.Tab7] = "D7|NumPad7",
        [PrefixAction.Tab8] = "D8|NumPad8",
        [PrefixAction.Tab9] = "D9|NumPad9",
    };

    /// <summary>既定の対応に、overrides(操作名 → キー)を上書きして作る。</summary>
    public KeyMap(IReadOnlyDictionary<string, string>? overrides = null)
    {
        var overridden = new Dictionary<PrefixAction, string>();
        if (overrides != null)
        {
            foreach (var (name, chords) in overrides)
                if (Enum.TryParse<PrefixAction>(name, ignoreCase: true, out var a) && a != PrefixAction.None)
                    overridden[a] = chords ?? "";
        }
        // 既定を先に、上書きを後に入れて、同じキーなら上書きが勝つようにする
        foreach (var (action, chords) in Defaults)
            if (!overridden.ContainsKey(action)) Bind(action, chords);
        foreach (var (action, chords) in overridden)
            Bind(action, chords);
        // 上書きで別の操作に取られたキーは、元の操作の一覧から外す
        foreach (var (action, list) in _byAction)
            list.RemoveAll(c => _byChord[c] != action);
    }

    private void Bind(PrefixAction action, string chords)
    {
        var list = new List<string>();
        foreach (var raw in chords.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var chord = Normalize(raw);
            if (chord.Length == 0) continue;
            _byChord[chord] = action;
            list.Add(chord);
        }
        _byAction[action] = list;
    }

    /// <summary>キーの名前と Shift の状態から操作を引く。無ければ None。</summary>
    public PrefixAction Resolve(string keyName, bool shift)
    {
        var chord = shift ? "Shift+" + keyName : keyName;
        if (_byChord.TryGetValue(chord, out var a)) return a;
        return PrefixAction.None;
    }

    /// <summary>操作に割り当てたキー(画面に出す用)。</summary>
    public IReadOnlyList<string> ChordsOf(PrefixAction action) =>
        _byAction.TryGetValue(action, out var l) ? l : Array.Empty<string>();

    /// <summary>メニューなどに出す短い表記。例: "Shift+Left" → "Shift+←"。</summary>
    public string DisplayOf(PrefixAction action)
    {
        var first = ChordsOf(action).FirstOrDefault();
        return first == null ? "" : Display(first);
    }

    public static string Display(string chord)
    {
        var shift = chord.StartsWith("Shift+", StringComparison.OrdinalIgnoreCase);
        var key = shift ? chord[6..] : chord;
        var shown = key switch
        {
            "Left" => "←",
            "Right" => "→",
            "Up" => "↑",
            "Down" => "↓",
            "Space" => "Space",
            "Escape" => "Esc",
            "Oemcomma" => shift ? "<" : ",",
            "OemPeriod" => shift ? ">" : ".",
            _ when key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1]) => key[1].ToString(),
            _ when key.StartsWith("NumPad", StringComparison.Ordinal) => key[6..],
            _ => key.Length == 1 ? key.ToLowerInvariant() : key,
        };
        if (shift && key is "Oemcomma" or "OemPeriod") return shown;
        return shift ? "Shift+" + shown : shown;
    }

    /// <summary>キーの書き方をそろえる。例: "shift+a" → "Shift+A"、"1" → "D1"。</summary>
    public static string Normalize(string chord)
    {
        chord = chord.Trim();
        if (chord.Length == 0) return "";
        var shift = false;
        if (chord.StartsWith("Shift+", StringComparison.OrdinalIgnoreCase))
        {
            shift = true;
            chord = chord[6..];
        }
        if (chord.Length == 1 && char.IsLetter(chord[0])) chord = chord.ToUpperInvariant();
        if (chord.Length == 1 && char.IsDigit(chord[0])) chord = "D" + chord;
        return shift ? "Shift+" + chord : chord;
    }

    /// <summary>操作ごとのキーの一覧から、既定と違うものだけを設定に書く形(操作名 → "キー|キー")にする。キーを外した操作は空文字で残す。</summary>
    public static Dictionary<string, string> ToOverrides(IReadOnlyDictionary<PrefixAction, IReadOnlyList<string>> edited)
    {
        var result = new Dictionary<string, string>();
        foreach (var (action, chords) in edited)
        {
            if (action == PrefixAction.None) continue;
            var now = Join(chords);
            var def = Defaults.TryGetValue(action, out var d) ? Join(d.Split('|')) : "";
            if (!string.Equals(now, def, StringComparison.OrdinalIgnoreCase)) result[action.ToString()] = now;
        }
        return result;
    }

    /// <summary>キーの一覧を "A|Shift+B" の形にする(書き方をそろえ、重なりを除く)。</summary>
    public static string Join(IEnumerable<string> chords) =>
        string.Join("|", chords.Select(Normalize).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));

    /// <summary>設定画面に出す操作の名前。</summary>
    public static string Label(PrefixAction action) => action switch
    {
        PrefixAction.FocusLeft => "左のペインへ移る",
        PrefixAction.FocusRight => "右のペインへ移る",
        PrefixAction.FocusUp => "上のペインへ移る",
        PrefixAction.FocusDown => "下のペインへ移る",
        PrefixAction.SwapLeft => "左のペインと入れ替える",
        PrefixAction.SwapRight => "右のペインと入れ替える",
        PrefixAction.SwapUp => "上のペインと入れ替える",
        PrefixAction.SwapDown => "下のペインと入れ替える",
        PrefixAction.Zoom => "ペインを大きくする / 戻す",
        PrefixAction.NextLayout => "並べ方を切り替える",
        PrefixAction.Launcher => "ランチャーを開く",
        PrefixAction.Viewer => "マクロのビューワーを開く",
        PrefixAction.EditMacro => "マクロを編集する",
        PrefixAction.TabMoveLeft => "タブを左へ動かす",
        PrefixAction.TabMoveRight => "タブを右へ動かす",
        PrefixAction.ShowNumbers => "ペインの番号を出す",
        PrefixAction.FindWindow => "ウィンドウを探す",
        PrefixAction.Memo => "メモのタブを作る",
        PrefixAction.EmptyTab => "空のタブを作る",
        PrefixAction.Detach => "別ウィンドウへ切り離す / 戻す",
        PrefixAction.ToNewTab => "ペインを新しいタブへ移す",
        PrefixAction.Colors => "色を変える",
        PrefixAction.TeraTermMenu => "Tera Term のメニューを出す",
        PrefixAction.Float => "ペインを浮かせる / タイルへ戻す",
        PrefixAction.BringForward => "浮かせたペインを前へ",
        PrefixAction.SendBackward => "浮かせたペインを後ろへ",
        PrefixAction.ViewSend => "ペインを view に送る / 外す",
        PrefixAction.ViewPause => "view を一時停止する / 再開する",
        PrefixAction.ViewSpotlight => "view でこのペインだけ大きく表示する / 戻す",
        PrefixAction.ViewInput => "view からこのペインへの入力を許可する / 禁止する",
        PrefixAction.Close => "ペインを閉じる",
        PrefixAction.Cancel => "トリガーをやめる",
        >= PrefixAction.Tab1 and <= PrefixAction.Tab9 => $"{action - PrefixAction.Tab1 + 1} 番目のタブへ",
        _ => action.ToString(),
    };

    /// <summary>設定画面で変えられる操作(並びは画面の順)。</summary>
    public static IReadOnlyList<PrefixAction> Editable { get; } =
        Enum.GetValues<PrefixAction>().Where(a => a != PrefixAction.None).ToArray();
}
