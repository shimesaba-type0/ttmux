namespace Ttmux.Core.Input;

/// <summary>キーを端末へ通すか、ttmux が受け取るか。</summary>
public enum KeyDecision
{
    PassThrough,
    Swallow,
}

/// <summary>1 回のキー入力の判定結果。</summary>
public readonly record struct KeyResult(KeyDecision Decision, PrefixAction Action, bool PrefixChanged);

/// <summary>
/// tmux の前置キー風のトリガーの判定。既定は Ctrl+G を間隔以内に 2 回押すとトリガー待ちになる。
/// 1 回だけならそのキーは端末へ届く。トリガー待ちの次のキーは端末へ届けず、操作に変える。
/// キーの押しっぱなし(オートリピート)は 2 回押しとみなさない。
/// </summary>
public sealed class PrefixMachine
{
    private static readonly HashSet<string> Modifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "ControlKey", "LControlKey", "RControlKey", "ShiftKey", "LShiftKey", "RShiftKey",
        "Menu", "LMenu", "RMenu", "LWin", "RWin", "Capital", "KanaMode", "IMEConvert", "IMENonconvert",
    };

    private readonly HashSet<string> _swallowed = new(StringComparer.OrdinalIgnoreCase);
    private long _lastPress = long.MinValue / 2;
    private bool _triggerDown;

    public PrefixMachine(string triggerKey, int intervalMs, KeyMap keyMap)
    {
        TriggerKey = triggerKey.Trim().ToUpperInvariant();
        IntervalMs = intervalMs;
        KeyMap = keyMap;
    }

    public string TriggerKey { get; }
    public int IntervalMs { get; }
    public KeyMap KeyMap { get; }

    /// <summary>トリガー待ちか。</summary>
    public bool IsActive { get; private set; }

    /// <summary>マウスのボタンなどからトリガー待ちにする / やめる。</summary>
    public void SetActive(bool active) => IsActive = active;

    public KeyResult KeyDown(string keyName, bool ctrl, bool shift, bool alt, long timestampMs)
    {
        if (Modifiers.Contains(keyName)) return new(KeyDecision.PassThrough, PrefixAction.None, false);

        var isTrigger = ctrl && !alt && string.Equals(keyName, TriggerKey, StringComparison.OrdinalIgnoreCase);

        if (IsActive)
        {
            _swallowed.Add(keyName);
            IsActive = false;
            if (isTrigger)
            {
                _triggerDown = true;
                return new(KeyDecision.Swallow, PrefixAction.Cancel, true);
            }
            var action = KeyMap.Resolve(keyName, shift);
            return new(KeyDecision.Swallow, action == PrefixAction.None ? PrefixAction.Cancel : action, true);
        }

        if (!isTrigger)
        {
            // ほかのキーを挟んだら 2 回押しとみなさない
            _lastPress = long.MinValue / 2;
            return new(KeyDecision.PassThrough, PrefixAction.None, false);
        }

        if (_triggerDown) return new(KeyDecision.PassThrough, PrefixAction.None, false); // 押しっぱなし
        _triggerDown = true;

        if (timestampMs - _lastPress <= IntervalMs)
        {
            _lastPress = long.MinValue / 2;
            IsActive = true;
            _swallowed.Add(keyName);
            return new(KeyDecision.Swallow, PrefixAction.None, true);
        }

        _lastPress = timestampMs;
        return new(KeyDecision.PassThrough, PrefixAction.None, false);
    }

    public KeyDecision KeyUp(string keyName)
    {
        if (string.Equals(keyName, TriggerKey, StringComparison.OrdinalIgnoreCase)) _triggerDown = false;
        return _swallowed.Remove(keyName) ? KeyDecision.Swallow : KeyDecision.PassThrough;
    }
}
