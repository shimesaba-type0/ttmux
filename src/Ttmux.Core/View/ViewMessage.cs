namespace Ttmux.Core.View;

/// <summary>
/// ttmux と view の間でやり取りする 1 つのメッセージ。
/// 種類(Type)ごとに使う項目が違い、使わない項目は null のまま送らない。
/// </summary>
public sealed class ViewMessage
{
    /// <summary>メッセージの種類。<see cref="ViewMessageTypes"/> のどれか。</summary>
    public string Type { get; set; } = "";

    /// <summary>hello / welcome: プロトコルの名前と版。</summary>
    public string? Proto { get; set; }

    /// <summary>hello: 合言葉。</summary>
    public string? Token { get; set; }

    /// <summary>hello: view が描ける表示の形式。</summary>
    public List<string>? Formats { get; set; }

    /// <summary>hello: view の名前(ログに出すだけ)。</summary>
    public string? Client { get; set; }

    /// <summary>welcome: この接続の番号。</summary>
    public string? Session { get; set; }

    /// <summary>welcome / pane.frame など: 使う表示の形式。</summary>
    public string? Format { get; set; }

    /// <summary>welcome: 入力を受け付けるペインがあるか(既定はなし)。input.allowed: そのペインへの入力を許すか。</summary>
    public bool? Allowed { get; set; }

    /// <summary>ペインの番号。本体が付け、接続の間は変わらない。</summary>
    public string? Pane { get; set; }

    /// <summary>ペインごとの通し番号。表示のメッセージに付く。</summary>
    public long? Seq { get; set; }

    /// <summary>pane.added / pane.style: ペインの名前(ホスト名など)。</summary>
    public string? Name { get; set; }

    /// <summary>pane.added / pane.style: メイン側のタブ名。</summary>
    public string? Tab { get; set; }

    /// <summary>pane.added / pane.style: 見出しの色(#rrggbb)。</summary>
    public string? Color { get; set; }

    /// <summary>pane.added / pane.resize / pane.frame: 幅(ピクセル。vt/1 では桁数)。</summary>
    public int? Width { get; set; }

    /// <summary>pane.added / pane.resize / pane.frame: 高さ(ピクセル。vt/1 では行数)。</summary>
    public int? Height { get; set; }

    /// <summary>pane.snapshot: 幅があいまいな文字(○ や ※ など)を全角 2 桁で数えるか(既定は半角)。</summary>
    public bool? AmbiguousWide { get; set; }

    /// <summary>pane.frame: 絵の符号化の方式(png など)。</summary>
    public string? Codec { get; set; }

    /// <summary>input: 打った文字。</summary>
    public string? Text { get; set; }

    /// <summary>input: 文字にならないキー(Enter、Up、Ctrl+C など)。</summary>
    public string? Key { get; set; }

    /// <summary>bye: 切る理由。</summary>
    public string? Reason { get; set; }

    /// <summary>ping / pong: 送った時刻(ミリ秒)。pong は ping の値をそのまま返す。</summary>
    public long? Time { get; set; }

    public override string ToString() => Pane == null ? Type : $"{Type} {Pane}";
}

/// <summary>受け取った 1 つ分。バイナリで届いたときは Payload に中身が入る。</summary>
public sealed record ViewFrame(ViewMessage Message, ReadOnlyMemory<byte> Payload, bool IsBinary);
