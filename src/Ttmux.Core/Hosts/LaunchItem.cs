namespace Ttmux.Core.Hosts;

/// <summary>候補の種類。</summary>
public enum LaunchKind
{
    /// <summary>登録したホスト(接続)。新しい Tera Term を開いてつなぐ。</summary>
    Host,
    /// <summary>登録した自動化のマクロ。選択中のペインの Tera Term で動かす。</summary>
    Automation,
    /// <summary>マクロのフォルダーにあるだけで、まだ登録していない .ttl。</summary>
    Folder,
}

/// <summary>ランチャーの候補 1 件。登録したホスト・マクロか、マクロのフォルダーの .ttl。</summary>
public sealed class LaunchItem
{
    public LaunchKind Kind { get; init; } = LaunchKind.Folder;

    public string Name { get; init; } = "";
    public string? MacroPath { get; init; }
    public string? Host { get; init; }
    public string? Args { get; init; }
    public string? Group { get; init; }
    public string? Sub { get; init; }
    public string? Env { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
    public string? Fg { get; init; }
    public string? Bg { get; init; }

    /// <summary>登録したホストなら true、フォルダーの .ttl や自動化のマクロなら false。</summary>
    public bool FromHostsFile => Kind == LaunchKind.Host;

    /// <summary>「場所 › 用途」の表記。</summary>
    public string GroupPath => string.IsNullOrEmpty(Sub) ? Group ?? "" : $"{Group} › {Sub}";
}
