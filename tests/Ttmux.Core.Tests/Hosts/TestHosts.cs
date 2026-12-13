using Ttmux.Core.Hosts;

namespace Ttmux.Core.Tests.Hosts;

/// <summary>テストで使う登録の見本(アプリは見本を書き込まない)。</summary>
internal static class TestHosts
{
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
