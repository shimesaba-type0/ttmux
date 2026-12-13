namespace Ttmux.Core.View;

/// <summary>view 側で覚えておくペイン 1 つ分。</summary>
public sealed class ViewPaneInfo
{
    public ViewPaneInfo(string id) => Id = id;

    public string Id { get; }
    public string Name { get; set; } = "";
    public string Tab { get; set; } = "";
    public string Color { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public bool InputAllowed { get; set; }

    /// <summary>画面を受け取ったことがあるか(capture/1)。</summary>
    public bool HasFrame { get; set; }

    /// <summary>このペインの表示の形式。vt/1 の接続でも、Tera Term のログを取っていないペインは capture/1。</summary>
    public string Format { get; set; } = ViewFormats.Capture1;

    /// <summary>vt/1 のペインの画面。最初の pane.snapshot が届くまでは null。</summary>
    public ViewTerminal? Terminal { get; set; }

    /// <summary>vt/1 で取りこぼして、pane.snapshot を待っているところ。</summary>
    public bool WaitingSnapshot { get; set; }

    /// <summary>文字の流れで描くペインか。</summary>
    public bool IsVt => Format == ViewFormats.Vt1;
}

/// <summary>メッセージを受け取って、何が変わったか。</summary>
public enum ViewChange
{
    /// <summary>知らない種類や、知らないペイン宛て、古い番号など。何もしない。</summary>
    Ignored,
    PaneAdded,
    PaneRemoved,
    PaneResized,
    PaneStyled,
    /// <summary>ペインの画面が届いた。中身を描き直す。</summary>
    Frame,
    /// <summary>端末の出力が届いた(vt/1)。</summary>
    Output,
    /// <summary>ペインの表示の形式が変わった(vt/1 と capture/1)。前の画面は捨てる。</summary>
    FormatChanged,
    Paused,
    Resumed,
    Spotlight,
    InputAllowed,
    /// <summary>本体から bye が届いた。</summary>
    Bye,
}

/// <summary>Apply の結果。SendResync なら本体に resync を送る。</summary>
public sealed record ViewApplyResult(ViewChange Change, string? Pane = null, bool SendResync = false);

/// <summary>
/// view 側の状態。本体から届いたメッセージを順に当てはめ、画面に何をすればよいかを返す。
/// 画面(WinForms)から切り離して、テストできるようにしている。
/// </summary>
public sealed class ViewState
{
    private readonly List<ViewPaneInfo> _panes = new();
    private readonly SeqTracker _seq = new();
    private readonly SeqTracker _vtSeq = new();

    /// <summary>届いた順のペイン。</summary>
    public IReadOnlyList<ViewPaneInfo> Panes => _panes;

    /// <summary>本体が送るのを止めているか。</summary>
    public bool Paused { get; private set; }

    /// <summary>大きく出してほしいと言われているペイン。</summary>
    public string? Spotlight { get; private set; }

    /// <summary>本体が bye で伝えてきた理由。</summary>
    public string? ByeReason { get; private set; }

    public ViewPaneInfo? Find(string? id) => id == null ? null : _panes.FirstOrDefault(p => p.Id == id);

    /// <summary>メッセージを当てはめる。バイナリで届いたときは中身も渡す(vt/1 の画面を作るのに使う)。</summary>
    public ViewApplyResult Apply(ViewMessage m, ReadOnlyMemory<byte> payload = default)
    {
        switch (m.Type)
        {
            case ViewMessageTypes.PaneAdded:
            {
                if (m.Pane == null) return new(ViewChange.Ignored);
                var p = Find(m.Pane);
                var isNew = p == null;
                p ??= new ViewPaneInfo(m.Pane);
                p.Name = m.Name ?? p.Name;
                p.Tab = m.Tab ?? p.Tab;
                p.Color = m.Color ?? p.Color;
                p.Width = m.Width ?? p.Width;
                p.Height = m.Height ?? p.Height;
                if (isNew) p.Format = m.Format ?? ViewFormats.Capture1;
                if (isNew) _panes.Add(p);
                return new(isNew ? ViewChange.PaneAdded : ViewChange.PaneStyled, p.Id);
            }
            case ViewMessageTypes.PaneRemoved:
            {
                var p = Find(m.Pane);
                if (p == null) return new(ViewChange.Ignored);
                _panes.Remove(p);
                _seq.Forget(p.Id);
                _vtSeq.Forget(p.Id);
                if (Spotlight == p.Id) Spotlight = null;
                return new(ViewChange.PaneRemoved, p.Id);
            }
            case ViewMessageTypes.PaneResize:
            {
                var p = Find(m.Pane);
                if (p == null) return new(ViewChange.Ignored);
                p.Width = m.Width ?? p.Width;
                p.Height = m.Height ?? p.Height;
                return new(ViewChange.PaneResized, p.Id);
            }
            case ViewMessageTypes.PaneStyle:
            {
                var p = Find(m.Pane);
                if (p == null) return new(ViewChange.Ignored);
                p.Name = m.Name ?? p.Name;
                p.Tab = m.Tab ?? p.Tab;
                p.Color = m.Color ?? p.Color;
                return new(ViewChange.PaneStyled, p.Id);
            }
            case ViewMessageTypes.PaneFormat:
            {
                var p = Find(m.Pane);
                if (p == null || (m.Format != ViewFormats.Vt1 && m.Format != ViewFormats.Capture1)) return new(ViewChange.Ignored);
                if (p.Format == m.Format) return new(ViewChange.Ignored, p.Id);
                p.Format = m.Format;
                p.Terminal = null;
                p.WaitingSnapshot = false;
                p.HasFrame = false;
                _seq.Forget(p.Id);
                _vtSeq.Forget(p.Id);
                return new(ViewChange.FormatChanged, p.Id);
            }
            case ViewMessageTypes.PaneSnapshot:
            {
                // vt/1 の画面全体。番号を使わないので、いつでも受け取って作り直し、次は seq + 1 を待つ。
                var p = Find(m.Pane);
                if (p == null || m.Seq == null || !p.IsVt) return new(ViewChange.Ignored);
                var cols = m.Width ?? p.Terminal?.Screen.Cols ?? 80;
                var rows = m.Height ?? p.Terminal?.Screen.Rows ?? 24;
                p.Terminal = new ViewTerminal(cols, rows, m.AmbiguousWide == true, payload.Span);
                p.WaitingSnapshot = false;
                _vtSeq.Reset(p.Id, m.Seq.Value);
                return new(ViewChange.Frame, p.Id);
            }
            case ViewMessageTypes.PaneFrame:
            {
                // 画面全体が届いた。古い番号でなければ、そこから数え直す。
                var p = Find(m.Pane);
                if (p == null || m.Seq == null || p.IsVt) return new(ViewChange.Ignored);
                if (p.HasFrame && _seq.Accept(p.Id, m.Seq.Value) == SeqResult.Stale) return new(ViewChange.Ignored, p.Id);
                _seq.Reset(p.Id, m.Seq.Value);
                p.HasFrame = true;
                p.Width = m.Width ?? p.Width;
                p.Height = m.Height ?? p.Height;
                return new(ViewChange.Frame, p.Id);
            }
            case ViewMessageTypes.PaneOutput:
            {
                // 差分の流れ。番号が飛んだら取りこぼしたので送り直してもらう。
                // 取りこぼしたあとは、pane.snapshot が届くまで捨てる(resync は 1 回だけ送る)。
                var p = Find(m.Pane);
                if (p == null || m.Seq == null || !p.IsVt || p.Terminal == null || p.WaitingSnapshot) return new(ViewChange.Ignored, p?.Id);
                switch (_vtSeq.Accept(p.Id, m.Seq.Value))
                {
                    case SeqResult.InOrder:
                        p.Terminal.Feed(payload.Span);
                        return new(ViewChange.Output, p.Id);
                    case SeqResult.Gap:
                        p.WaitingSnapshot = true;
                        return new(ViewChange.Ignored, p.Id, SendResync: true);
                    default:
                        return new(ViewChange.Ignored, p.Id);
                }
            }
            case ViewMessageTypes.Paused:
                Paused = true;
                return new(ViewChange.Paused);
            case ViewMessageTypes.Resumed:
                Paused = false;
                return new(ViewChange.Resumed);
            case ViewMessageTypes.Spotlight:
                Spotlight = Find(m.Pane)?.Id;
                return new(ViewChange.Spotlight, Spotlight);
            case ViewMessageTypes.InputAllowed:
            {
                var p = Find(m.Pane);
                if (p == null) return new(ViewChange.Ignored);
                p.InputAllowed = m.Allowed == true;
                return new(ViewChange.InputAllowed, p.Id);
            }
            case ViewMessageTypes.Bye:
                ByeReason = m.Reason ?? "";
                return new(ViewChange.Bye);
            default:
                return new(ViewChange.Ignored);
        }
    }
}
