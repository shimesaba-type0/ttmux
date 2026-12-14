namespace Ttmux.Core.Config;

/// <summary>ttmux 全体の設定。%APPDATA%\ttmux\settings.json に保存する。</summary>
public sealed class AppSettings
{
    /// <summary>Tera Term 本体(ttermpro.exe)の場所。</summary>
    public string TeraTermPath { get; set; } = "";

    /// <summary>色を付けるときに元にする Tera Term の設定ファイル。空なら自動で探す。</summary>
    public string TeraTermIniPath { get; set; } = "";

    /// <summary>マクロ(.ttl)を置いているフォルダー。ランチャーの候補になる。</summary>
    public string MacroFolder { get; set; } = "";

    /// <summary>マクロ編集に使うエディタ。既定はメモ帳。</summary>
    public string EditorPath { get; set; } = "notepad.exe";

    /// <summary>トリガーキー(Ctrl と一緒に押すキー)。既定は G。</summary>
    public string TriggerKey { get; set; } = "G";

    /// <summary>トリガーの 2 回押しとみなす間隔(ミリ秒)。</summary>
    public int TriggerIntervalMs { get; set; } = 500;

    /// <summary>トリガーのあとのキーの上書き(操作名 → キー)。書いていない操作は既定のまま。</summary>
    public Dictionary<string, string> KeyBindings { get; set; } = new();

    /// <summary>ペインの中に Tera Term のメニューバーを出すか。</summary>
    public bool ShowTeraTermMenuBar { get; set; } = true;

    /// <summary>選択中(キー入力先)のペインの枠と見出しの色。"#RRGGBB"。</summary>
    public string ActivePaneColor { get; set; } = DefaultActivePaneColor;

    public const string DefaultActivePaneColor = "#1A73E8";

    /// <summary>選択中のペインの枠の太さ(ピクセル)。選んでいないペインは 1 ピクセル。</summary>
    public int ActivePaneBorder { get; set; } = DefaultActivePaneBorder;

    public const int DefaultActivePaneBorder = 4;
    public const int MinActivePaneBorder = 1;
    public const int MaxActivePaneBorder = 12;

    /// <summary>色見本に並べる「マイ配色」。"#文字色/#背景色" の形。</summary>
    public List<string> MyColors { get; set; } = new();

    /// <summary>
    /// view と話すときの待ち受け方。"auto" は 127.0.0.1 で、ポートは起動のたびに空きを選ぶ。
    /// "manual" は ViewAddress と ViewPort を使う。
    /// </summary>
    public string ViewListenMode { get; set; } = "auto";

    /// <summary>ViewListenMode が manual のときに待ち受ける IP アドレス。</summary>
    public string ViewAddress { get; set; } = "127.0.0.1";

    /// <summary>ViewListenMode が manual のときに待ち受けるポート。</summary>
    public int ViewPort { get; set; } = 47210;

    /// <summary>ロックしているとき、PC を操作しないで何分たったらロックするか。0 なら自動ではロックしない。</summary>
    public int LockIdleMinutes { get; set; } = 10;

    /// <summary>メモとマクロビューワーのフォント。空なら日本語の入った等幅フォントを自動で選ぶ。</summary>
    public string TextFont { get; set; } = "";

    /// <summary>メモとマクロビューワーの文字の大きさ(ポイント)。</summary>
    public float TextFontSize { get; set; } = Text.TextFonts.DefaultSize;

    /// <summary>メモとマクロビューワーの文字色と背景色。"#文字色/#背景色" の形。</summary>
    public string TextColors { get; set; } = DefaultTextColors;

    public const string DefaultTextColors = "#1F2328/#FFFFFF";

    /// <summary>メモの左に行番号を出すか。</summary>
    public bool MemoLineNumbers { get; set; } = true;

    /// <summary>メモを右端で折り返すか(false なら折り返さず、Shift + ホイールで左右に動かす)。</summary>
    public bool MemoWordWrap { get; set; }

    /// <summary>設定値を許される範囲に収める。</summary>
    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(EditorPath)) EditorPath = "notepad.exe";
        TriggerKey = string.IsNullOrWhiteSpace(TriggerKey) ? "G" : TriggerKey.Trim().ToUpperInvariant();
        TriggerIntervalMs = Math.Clamp(TriggerIntervalMs, 150, 2000);
        TeraTermPath ??= "";
        MacroFolder ??= "";
        TeraTermIniPath ??= "";
        KeyBindings ??= new();
        MyColors ??= new();
        ViewListenMode = ViewListenMode == "manual" ? "manual" : "auto";
        ViewAddress = string.IsNullOrWhiteSpace(ViewAddress) ? "127.0.0.1" : ViewAddress.Trim();
        ViewPort = Math.Clamp(ViewPort, 1, 65535);
        LockIdleMinutes = Math.Clamp(LockIdleMinutes, 0, 1440);
        TextFont = (TextFont ?? "").Trim();
        TextFontSize = float.IsFinite(TextFontSize) ? Math.Clamp(TextFontSize, Text.TextFonts.MinSize, Text.TextFonts.MaxSize) : Text.TextFonts.DefaultSize;
        ActivePaneColor = TeraTerm.RgbColor.TryParse(ActivePaneColor, out var active) ? active.ToString() : DefaultActivePaneColor;
        ActivePaneBorder = Math.Clamp(ActivePaneBorder, MinActivePaneBorder, MaxActivePaneBorder);
        TextColors = TeraTerm.ColorPair.TryParse(TextColors, out var colors) ? colors.ToString() : DefaultTextColors;
    }

    /// <summary>Tera Term がよく入っている場所の候補。</summary>
    public static IEnumerable<string> TeraTermPathCandidates(string programFilesX86, string programFiles)
    {
        foreach (var root in new[] { programFilesX86, programFiles })
        {
            if (string.IsNullOrEmpty(root)) continue;
            yield return Path.Combine(root, "teraterm5", "ttermpro.exe");
            yield return Path.Combine(root, "teraterm", "ttermpro.exe");
        }
    }
}
