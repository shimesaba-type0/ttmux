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

    /// <summary>画面を受け取ったことがあるか。</summary>
    public bool HasFrame { get; set; }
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

    /// <summary>届いた順のペイン。</summary>
    public IReadOnlyList<ViewPaneInfo> Panes => _panes;

    /// <summary>本体が送るのを止めているか。</summary>
    public bool Paused { get; private set; }

    /// <summary>大きく出してほしいと言われているペイン。</summary>
    public string? Spotlight { get; private set; }

    /// <summary>本体が bye で伝えてきた理由。</summary>
    public string? ByeReason { get; private set; }

    public ViewPaneInfo? Find(string? id) => id == null ? null : _panes.FirstOrDefault(p => p.Id == id);

    public ViewApplyResult Apply(ViewMessage m)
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
                if (isNew) _panes.Add(p);
                return new(isNew ? ViewChange.PaneAdded : ViewChange.PaneStyled, p.Id);
            }
            case ViewMessageTypes.PaneRemoved:
            {
                var p = Find(m.Pane);
                if (p == null) return new(ViewChange.Ignored);
                _panes.Remove(p);
                _seq.Forget(p.Id);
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
            case ViewMessageTypes.PaneFrame:
            case ViewMessageTypes.PaneSnapshot:
            {
                // 画面全体が届いた。古い番号でなければ、そこから数え直す。
                var p = Find(m.Pane);
                if (p == null || m.Seq == null) return new(ViewChange.Ignored);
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
                var p = Find(m.Pane);
                if (p == null || m.Seq == null) return new(ViewChange.Ignored);
                return _seq.Accept(p.Id, m.Seq.Value) switch
                {
                    SeqResult.InOrder => new(ViewChange.Output, p.Id),
                    SeqResult.Gap => new(ViewChange.Ignored, p.Id, SendResync: true),
                    _ => new(ViewChange.Ignored, p.Id),
                };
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
