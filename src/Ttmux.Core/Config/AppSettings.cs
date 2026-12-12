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
