namespace Ttmux.Core.Hosts;

/// <summary>%APPDATA%\ttmux\hosts.json の中身。ホスト、グループ(2 階層)、環境(本番 / 検証 / 開発)を書く。</summary>
public sealed class HostsFile
{
    public List<HostGroup> Groups { get; set; } = new();
    public List<HostEnvironment> Environments { get; set; } = DefaultEnvironments();
    public List<HostEntry> Hosts { get; set; } = new();

    /// <summary>つないだあとの操作を自動化するマクロ。選択中のペインの Tera Term で動かす。</summary>
    public List<MacroEntry> Macros { get; set; } = new();

    public static List<HostEnvironment> DefaultEnvironments() => new()
    {
        new() { Name = "本番", Fg = "#FFFFFF", Bg = "#3A1010" },
        new() { Name = "検証", Fg = "#FFFFFF", Bg = "#3A2E10" },
        new() { Name = "開発", Fg = "#FFFFFF", Bg = "#102A3A" },
    };

    /// <summary>はじめて使う人向けの見本。</summary>
    public static HostsFile Sample() => new()
    {
        Groups =
        {
            new() { Name = "データセンター", Color = "#2F6FB8", Subs = { "Web", "DB" } },
            new() { Name = "ネットワーク", Color = "#7A4FC9", Subs = { "コア", "拠点" } },
        },
        Hosts =
        {
            new() { Name = "web01-prod", Macro = "web01-prod.ttl", Group = "データセンター", Sub = "Web", Env = "本番", Tags = { "linux", "web" } },
            new() { Name = "core-sw01", Macro = "core-sw01.ttl", Group = "ネットワーク", Sub = "コア", Env = "本番", Tags = { "cisco" } },
            new() { Name = "lab-rhel", Host = "192.168.0.10", Args = "/ssh2 /auth=publickey /user=admin /ask4passwd", Group = "ネットワーク", Sub = "拠点", Env = "開発", Tags = { "rhel" } },
        },
    };
}

/// <summary>グループ。1 段目は場所、2 段目(Subs)は用途などに使う。Color はペインの見出しの色。</summary>
public sealed class HostGroup
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#7B8794";
    public List<string> Subs { get; set; } = new();
}

/// <summary>環境。Tera Term の文字色(Fg)と背景色(Bg)を決める。</summary>
public sealed class HostEnvironment
{
    public string Name { get; set; } = "";
    public string Fg { get; set; } = "#FFFFFF";
    public string Bg { get; set; } = "#000000";
}

/// <summary>ホスト 1 台。Macro(.ttl)か Host のどちらかで接続する。</summary>
public sealed class HostEntry
{
    public string Name { get; set; } = "";

    /// <summary>接続に使うマクロ。相対パスならマクロのフォルダーからの位置。</summary>
    public string? Macro { get; set; }

    /// <summary>マクロを使わないときのホスト名。Tera Term のコマンドラインにそのまま渡す。</summary>
    public string? Host { get; set; }

    /// <summary>Tera Term に渡す追加の引数(例: "/ssh2 /auth=publickey")。</summary>
    public string? Args { get; set; }

    public string? Group { get; set; }
    public string? Sub { get; set; }
    public string? Env { get; set; }
    public List<string> Tags { get; set; } = new();

    /// <summary>このホストだけの文字色(書けば環境の色より優先)。</summary>
    public string? Fg { get; set; }

    /// <summary>このホストだけの背景色(書けば環境の色より優先)。</summary>
    public string? Bg { get; set; }
}

/// <summary>操作を自動化するマクロ 1 本(show run を流す、ログを取る、など)。接続はしない。</summary>
public sealed class MacroEntry
{
    public string Name { get; set; } = "";

    /// <summary>マクロ(.ttl)。相対パスならマクロのフォルダーからの位置。</summary>
    public string Macro { get; set; } = "";

    public string? Group { get; set; }
    public string? Sub { get; set; }
    public List<string> Tags { get; set; } = new();
}
