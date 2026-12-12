namespace Ttmux.Core.View;

/// <summary>view に出しているペインの見た目(見出しと大きさ)。変わったら view に知らせる。</summary>
public readonly record struct ViewPaneLook(string Name, string Tab, string Color, int Width, int Height);

/// <summary>view から届いた input を受けるかどうか。</summary>
public enum ViewInputVerdict
{
    /// <summary>受けてペインに渡す。</summary>
    Accepted,
    /// <summary>input ではない。</summary>
    NotInput,
    /// <summary>出していないペイン宛て。</summary>
    UnknownPane,
    /// <summary>入力を許していないペイン宛て。</summary>
    NotAllowed,
    /// <summary>一時停止中。</summary>
    Paused,
    /// <summary>text も key もない、または両方ある。</summary>
    Malformed,
}

/// <summary>
/// 本体側: どのペインを view に出しているかと、一時停止・大きく表示の状態。
/// ペインの番号を振り、変わったところを view に送るメッセージにする。画面から切り離してテストする。
/// </summary>
/// <typeparam name="TPane">本体のペインを指すもの(画面の部品など)。</typeparam>
public sealed class ViewShare<TPane> where TPane : class
{
    private readonly List<(TPane Pane, string Id)> _sent = new();
    private readonly Dictionary<string, ViewPaneLook> _looks = new();
    private readonly HashSet<string> _inputAllowed = new();
    private int _next;

    /// <summary>出している順のペイン。</summary>
    public IEnumerable<TPane> Panes => _sent.Select(x => x.Pane);

    public int Count => _sent.Count;

    public bool Paused { get; private set; }

    /// <summary>大きく表示しているペイン。</summary>
    public TPane? Spotlight { get; private set; }

    public bool Contains(TPane pane) => IdOf(pane) != null;

    public string? IdOf(TPane pane) => _sent.FirstOrDefault(x => ReferenceEquals(x.Pane, pane)).Id;

    public TPane? PaneOf(string? id) => id == null ? null : _sent.FirstOrDefault(x => x.Id == id).Pane;

    /// <summary>view に出す。もう出していれば何もせず null。</summary>
    public ViewMessage? Add(TPane pane, ViewPaneLook look)
    {
        if (Contains(pane)) return null;
        var id = "p" + ++_next;
        _sent.Add((pane, id));
        _looks[id] = look;
        return Added(id, look);
    }

    /// <summary>view から外す。出していなければ null。</summary>
    public IReadOnlyList<ViewMessage> Remove(TPane pane)
    {
        var id = IdOf(pane);
        if (id == null) return Array.Empty<ViewMessage>();
        _sent.RemoveAll(x => x.Id == id);
        _looks.Remove(id);
        _inputAllowed.Remove(id);
        var list = new List<ViewMessage>();
        if (ReferenceEquals(Spotlight, pane))
        {
            Spotlight = null;
            list.Add(new ViewMessage { Type = ViewMessageTypes.Spotlight });
        }
        list.Add(new ViewMessage { Type = ViewMessageTypes.PaneRemoved, Pane = id });
        return list;
    }

    /// <summary>見出しや大きさが変わっていれば、view に送るメッセージを返す。</summary>
    public IReadOnlyList<ViewMessage> Update(TPane pane, ViewPaneLook look)
    {
        var id = IdOf(pane);
        if (id == null || !_looks.TryGetValue(id, out var old) || old == look) return Array.Empty<ViewMessage>();
        _looks[id] = look;
        var list = new List<ViewMessage>();
        if (old.Name != look.Name || old.Tab != look.Tab || old.Color != look.Color)
        {
            list.Add(new ViewMessage
            {
                Type = ViewMessageTypes.PaneStyle,
                Pane = id,
                Name = old.Name != look.Name ? look.Name : null,
                Tab = old.Tab != look.Tab ? look.Tab : null,
                Color = old.Color != look.Color ? look.Color : null,
            });
        }
        if (old.Width != look.Width || old.Height != look.Height)
            list.Add(new ViewMessage { Type = ViewMessageTypes.PaneResize, Pane = id, Width = look.Width, Height = look.Height });
        return list;
    }

    public ViewMessage SetPaused(bool paused)
    {
        Paused = paused;
        return new ViewMessage { Type = paused ? ViewMessageTypes.Paused : ViewMessageTypes.Resumed };
    }

    /// <summary>そのペインを大きく表示する。同じペインならやめる。出していないペインなら null。</summary>
    public ViewMessage? ToggleSpotlight(TPane pane)
    {
        var id = IdOf(pane);
        if (id == null) return null;
        Spotlight = ReferenceEquals(Spotlight, pane) ? null : pane;
        return new ViewMessage { Type = ViewMessageTypes.Spotlight, Pane = Spotlight == null ? null : id };
    }

    /// <summary>view からこのペインへの入力を許しているか。既定は許さない。</summary>
    public bool IsInputAllowed(TPane pane) => IdOf(pane) is { } id && _inputAllowed.Contains(id);

    /// <summary>view からの入力を許す・許さない。出していないペインや、変わらないときは null。</summary>
    public ViewMessage? SetInputAllowed(TPane pane, bool allowed)
    {
        var id = IdOf(pane);
        if (id == null) return null;
        var changed = allowed ? _inputAllowed.Add(id) : _inputAllowed.Remove(id);
        return changed ? new ViewMessage { Type = ViewMessageTypes.InputAllowed, Pane = id, Allowed = allowed } : null;
    }

    /// <summary>view から届いた input を受けるか決める。受けるときは宛て先のペインも返す。</summary>
    public ViewInputVerdict CheckInput(ViewMessage message, out TPane? pane)
    {
        pane = null;
        if (message.Type != ViewMessageTypes.Input) return ViewInputVerdict.NotInput;
        var target = PaneOf(message.Pane);
        if (target == null) return ViewInputVerdict.UnknownPane;
        if (!_inputAllowed.Contains(message.Pane!)) return ViewInputVerdict.NotAllowed;
        if (Paused) return ViewInputVerdict.Paused;
        var hasText = !string.IsNullOrEmpty(message.Text);
        var hasKey = !string.IsNullOrEmpty(message.Key);
        if (hasText == hasKey) return ViewInputVerdict.Malformed;
        pane = target;
        return ViewInputVerdict.Accepted;
    }

    /// <summary>つながったばかりの view に、いまの様子を伝えるメッセージ。</summary>
    public IReadOnlyList<ViewMessage> Greeting()
    {
        var list = _sent.Select(x => Added(x.Id, _looks[x.Id])).ToList();
        foreach (var (_, id) in _sent.Where(x => _inputAllowed.Contains(x.Id)))
            list.Add(new ViewMessage { Type = ViewMessageTypes.InputAllowed, Pane = id, Allowed = true });
        if (Spotlight != null) list.Add(new ViewMessage { Type = ViewMessageTypes.Spotlight, Pane = IdOf(Spotlight) });
        if (Paused) list.Add(new ViewMessage { Type = ViewMessageTypes.Paused });
        return list;
    }

    private static ViewMessage Added(string id, ViewPaneLook look) => new()
    {
        Type = ViewMessageTypes.PaneAdded,
        Pane = id,
        Name = look.Name,
        Tab = look.Tab,
        Color = look.Color,
        Width = look.Width,
        Height = look.Height,
    };
}
