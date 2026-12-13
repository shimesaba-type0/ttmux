using System.Text;
using Ttmux.Core.Terminal;

namespace Ttmux.Core.View;

/// <summary>
/// view 側で、文字の流れ(vt/1)で届くペインの画面。pane.snapshot で作り直し、pane.output を流し込む。
/// </summary>
public sealed class ViewTerminal
{
    private readonly VtParser _parser;
    private readonly Decoder _utf8 = new UTF8Encoding(false, false).GetDecoder();

    public ViewTerminal(int cols, int rows, bool ambiguousWide, ReadOnlySpan<byte> snapshot)
    {
        Screen = new VtScreen(Math.Clamp(cols, 1, VtScreen.MaxCols), Math.Clamp(rows, 1, VtScreen.MaxRows), ambiguousWide);
        _parser = new VtParser(Screen);
        Feed(snapshot);
    }

    public VtScreen Screen { get; }

    /// <summary>届いた端末の出力(UTF-8)を流し込む。文字の途中で切れていても次とつなげて読む。</summary>
    public void Feed(ReadOnlySpan<byte> utf8)
    {
        if (utf8.IsEmpty) return;
        var chars = new char[_utf8.GetCharCount(utf8, false)];
        var n = _utf8.GetChars(utf8, chars, false);
        _parser.Feed(new string(chars, 0, n));
    }
}
