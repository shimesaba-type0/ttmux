namespace Ttmux.Core.Hosts;

/// <summary>ランチャーの候補 1 件。hosts.json のホストか、マクロのフォルダーの .ttl。</summary>
public sealed class LaunchItem
{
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

    /// <summary>hosts.json に書いたホストなら true、フォルダーの .ttl だけなら false。</summary>
    public bool FromHostsFile { get; init; }

    /// <summary>「場所 › 用途」の表記。</summary>
    public string GroupPath => string.IsNullOrEmpty(Sub) ? Group ?? "" : $"{Group} › {Sub}";
}
