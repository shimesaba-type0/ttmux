namespace Ttmux.Core.View;

/// <summary>ttmux と view の間の約束ごと(ttmux-view/0.1)。詳しくは docs/ttmux-view-0.1.md。</summary>
public static class ViewProtocol
{
    /// <summary>プロトコルの名前と版。hello と welcome で確かめ合う。</summary>
    public const string Name = "ttmux-view/0.1";

    /// <summary>WebSocket でつなぐときのパス。</summary>
    public const string Path = "/ttmux-view";

    /// <summary>制御メッセージ(JSON)の大きさの上限。</summary>
    public const int MaxTextBytes = 64 * 1024;

    /// <summary>絵や端末の出力を入れたバイナリメッセージの大きさの上限。</summary>
    public const int MaxBinaryBytes = 16 * 1024 * 1024;

    /// <summary>バイナリメッセージの先頭にある見出し(JSON)の大きさの上限。</summary>
    public const int MaxBinaryHeaderBytes = 16 * 1024;
}

/// <summary>表示の形式。view が描けるものを hello で伝え、本体が 1 つ選ぶ。</summary>
public static class ViewFormats
{
    /// <summary>ペインの画面を絵(PNG など)で送る。</summary>
    public const string Capture1 = "capture/1";

    /// <summary>
    /// 端末の文字の流れを送る。この形式を選んだ view には、ログを取っているペインは文字の流れで、
    /// 取っていないペインは capture/1 の絵で送る(ペインごとの形式は pane.added と pane.format で知らせる)。
    /// </summary>
    public const string Vt1 = "vt/1";
}

/// <summary>メッセージの種類(type)。</summary>
public static class ViewMessageTypes
{
    // 管理
    public const string Hello = "hello";
    public const string Welcome = "welcome";
    public const string Bye = "bye";
    public const string Ping = "ping";
    public const string Pong = "pong";
    public const string Paused = "view.paused";
    public const string Resumed = "view.resumed";
    public const string Spotlight = "view.spotlight";
    public const string Resync = "resync";

    // 表示(本体 → view)
    public const string PaneAdded = "pane.added";
    public const string PaneRemoved = "pane.removed";
    public const string PaneResize = "pane.resize";
    public const string PaneStyle = "pane.style";
    public const string PaneFrame = "pane.frame";
    public const string PaneOutput = "pane.output";
    public const string PaneSnapshot = "pane.snapshot";
    public const string PaneFormat = "pane.format";

    // 入力
    public const string InputAllowed = "input.allowed";
    public const string Input = "input";
}

/// <summary>bye で伝える、切る理由。</summary>
public static class ViewByeReasons
{
    public const string BadToken = "bad-token";
    public const string UnsupportedProtocol = "unsupported-protocol";
    public const string NoCommonFormat = "no-common-format";
    public const string Protocol = "protocol-error";
    public const string Closing = "closing";
}
