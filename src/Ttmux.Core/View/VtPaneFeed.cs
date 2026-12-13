using System.Text;
using Ttmux.Core.Logs;
using Ttmux.Core.Terminal;

namespace Ttmux.Core.View;

/// <summary>
/// 本体側: 1 つのペインの Tera Term のログを読み、vt/1 で送る文字の流れと画面の写しを作る。
/// ログは読むだけ。読み始めるときは、いまの画面を作り直すために最後の少しだけを読んでおく。
/// </summary>
public sealed class VtPaneFeed
{
    /// <summary>読み始めに読んでおく量。いまの画面を作り直すのに足りればよい。</summary>
    public const long DefaultTailBytes = 64 * 1024;

    /// <summary>1 つの pane.output に入れる文字の上限。多いときは分けて送る。</summary>
    public const int MaxOutputChars = 64 * 1024;

    private readonly LogFollower _follower;
    private readonly LogTimestamps _stamps = new();
    private readonly VtParser _parser;

    public VtPaneFeed(string logPath, int cols, int rows, bool ambiguousWide = false, long tailBytes = DefaultTailBytes)
    {
        LogPath = logPath;
        Screen = new VtScreen(cols, rows, ambiguousWide);
        _parser = new VtParser(Screen);
        _follower = new LogFollower(logPath);
        _follower.SkipToTail(tailBytes);
        _parser.Feed(_stamps.Filter(_follower.ReadNew()));
    }

    public string LogPath { get; }

    public VtScreen Screen { get; }

    /// <summary>最後に作った pane.output の通し番号(まだなければ 0)。</summary>
    public long Seq { get; private set; }

    /// <summary>ログの増えた分を読んで画面に当て、送る文字を返す(無ければ空)。</summary>
    public string Pump()
    {
        var text = _stamps.Filter(_follower.ReadNew());
        if (text.Length > 0) _parser.Feed(text);
        return text;
    }

    /// <summary>送る文字を pane.output のメッセージにする(長ければ分ける)。通し番号を進める。</summary>
    public IReadOnlyList<(ViewMessage Header, byte[] Payload)> Outputs(string pane, string text)
    {
        var list = new List<(ViewMessage, byte[])>();
        var i = 0;
        while (i < text.Length)
        {
            var n = Math.Min(MaxOutputChars, text.Length - i);
            // サロゲートペアの途中で切らない
            if (n < text.Length - i && char.IsHighSurrogate(text[i + n - 1])) n--;
            var header = new ViewMessage { Type = ViewMessageTypes.PaneOutput, Pane = pane, Seq = ++Seq, Format = ViewFormats.Vt1 };
            list.Add((header, Encoding.UTF8.GetBytes(text.Substring(i, n))));
            i += n;
        }
        return list;
    }

    /// <summary>
    /// 画面全体の pane.snapshot。通し番号は進めず、この画面に含まれる最後の pane.output の番号を付ける
    /// (受け取った view は、次に その番号 + 1 の pane.output を待つ)。
    /// </summary>
    public (ViewMessage Header, byte[] Payload) Snapshot(string pane)
    {
        var header = new ViewMessage
        {
            Type = ViewMessageTypes.PaneSnapshot,
            Pane = pane,
            Seq = Seq,
            Format = ViewFormats.Vt1,
            Width = Screen.Cols,
            Height = Screen.Rows,
            AmbiguousWide = Screen.AmbiguousWide ? true : null,
        };
        return (header, Encoding.UTF8.GetBytes(VtSnapshot.ToAnsi(Screen)));
    }

    /// <summary>桁数と行数を変える。変わったら true(view には pane.snapshot を送り直す)。</summary>
    public bool Resize(int cols, int rows)
    {
        cols = Math.Clamp(cols, 1, VtScreen.MaxCols);
        rows = Math.Clamp(rows, 1, VtScreen.MaxRows);
        if (cols == Screen.Cols && rows == Screen.Rows) return false;
        Screen.Resize(cols, rows);
        return true;
    }
}
