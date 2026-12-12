namespace Ttmux.Core.View;

/// <summary>
/// capture/1 の画面を送るかどうかを決める。中身が前と同じなら送らない。
/// view がつながった、再開した、resync が来たときは <see cref="Force(string)"/> で、同じでも次の 1 枚を送る。
/// 別のスレッドから呼んでもよい。
/// </summary>
public sealed class ViewFrameGate
{
    private readonly Dictionary<string, (int Width, int Height, string Hash)> _last = new();
    private readonly HashSet<string> _force = new();
    private readonly SeqCounter _seq = new();
    private readonly object _lock = new();

    /// <summary>この画面を送るなら true。送ると決めたら覚えておく。</summary>
    public bool ShouldSend(string pane, int width, int height, string hash)
    {
        lock (_lock)
        {
            var forced = _force.Remove(pane);
            if (!forced && _last.TryGetValue(pane, out var last) && last == (width, height, hash)) return false;
            _last[pane] = (width, height, hash);
            return true;
        }
    }

    /// <summary>このペインの次の 1 枚は、中身が同じでも送る。</summary>
    public void Force(string pane)
    {
        lock (_lock) _force.Add(pane);
    }

    /// <summary>これらのペインの次の 1 枚は、中身が同じでも送る。</summary>
    public void Force(IEnumerable<string> panes)
    {
        lock (_lock) _force.UnionWith(panes);
    }

    public void Forget(string pane)
    {
        lock (_lock)
        {
            _last.Remove(pane);
            _force.Remove(pane);
        }
        _seq.Forget(pane);
    }

    /// <summary>pane.frame の見出しを作る。通し番号はペインごとに 1 から。</summary>
    public ViewMessage Header(string pane, int width, int height) => new()
    {
        Type = ViewMessageTypes.PaneFrame,
        Pane = pane,
        Seq = _seq.Next(pane),
        Format = ViewFormats.Capture1,
        Codec = "png",
        Width = width,
        Height = height,
    };
}
