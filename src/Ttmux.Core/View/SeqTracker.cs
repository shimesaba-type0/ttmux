namespace Ttmux.Core.View;

/// <summary>本体側: ペインごとの通し番号を振る。1 から始まる。</summary>
public sealed class SeqCounter
{
    private readonly Dictionary<string, long> _last = new();
    private readonly object _lock = new();

    public long Next(string pane)
    {
        lock (_lock)
        {
            _last.TryGetValue(pane, out var n);
            _last[pane] = ++n;
            return n;
        }
    }

    public void Forget(string pane)
    {
        lock (_lock) _last.Remove(pane);
    }
}

/// <summary>受け取ったメッセージの通し番号を見た結果。</summary>
public enum SeqResult
{
    /// <summary>次の番号どおり。</summary>
    InOrder,
    /// <summary>番号が飛んだ。取りこぼしたので resync を送る。</summary>
    Gap,
    /// <summary>もう見た番号。捨てる。</summary>
    Stale,
}

/// <summary>view 側: ペインごとに最後に受け取った番号を覚え、飛びを見つける。</summary>
public sealed class SeqTracker
{
    private readonly Dictionary<string, long> _last = new();

    public SeqResult Accept(string pane, long seq)
    {
        if (!_last.TryGetValue(pane, out var last))
        {
            _last[pane] = seq;
            return SeqResult.InOrder;
        }
        if (seq <= last) return SeqResult.Stale;
        _last[pane] = seq;
        return seq == last + 1 ? SeqResult.InOrder : SeqResult.Gap;
    }

    /// <summary>画面全体を受け取ったら、そこから数え直す。</summary>
    public void Reset(string pane, long seq) => _last[pane] = seq;

    public void Forget(string pane) => _last.Remove(pane);
}
