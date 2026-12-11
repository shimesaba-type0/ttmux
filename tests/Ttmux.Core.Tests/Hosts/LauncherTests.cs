using Ttmux.Core.Config;
using Ttmux.Core.Hosts;

namespace Ttmux.Core.Tests.Hosts;

public class LauncherTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "macros");

    private static List<LaunchItem> Items()
    {
        var file = HostsFile.Sample();
        var macros = new[]
        {
            Path.Combine(Folder, "web01-prod.ttl"),
            Path.Combine(Folder, "久留米", "DB", "db01-prod.ttl"),
            Path.Combine(Folder, "mail-relay01.ttl"),
        };
        return HostCatalog.Build(file, Folder, macros);
    }

    [Fact]
    public void hostsとフォルダーのマクロを重ねずに並べる()
    {
        var items = Items();
        Assert.Equal(5, items.Count);
        Assert.Single(items, i => i.Name == "web01-prod");
        var db = items.Single(i => i.Name == "db01-prod");
        Assert.Equal("久留米", db.Group);
        Assert.Equal("DB", db.Sub);
        Assert.False(db.FromHostsFile);
        Assert.Equal(Path.Combine(Folder, "core-sw01.ttl"), items.Single(i => i.Name == "core-sw01").MacroPath);
    }

    [Fact]
    public void 打った文字で絞り込み前方一致が先()
    {
        var r = LauncherFilter.Filter(Items(), "prod");
        Assert.Equal(new[] { "db01-prod", "web01-prod" }, r.Select(i => i.Name).OrderBy(x => x));
        var r2 = LauncherFilter.Filter(Items(), "web");
        Assert.Equal("web01-prod", r2[0].Name);
    }

    [Fact]
    public void タグで絞る()
    {
        var r = LauncherFilter.Filter(Items(), "#cisco");
        Assert.Single(r);
        Assert.Equal("core-sw01", r[0].Name);
        Assert.Single(LauncherFilter.Filter(Items(), "#cis"));
        Assert.Empty(LauncherFilter.Filter(Items(), "#juniper"));
    }

    [Fact]
    public void 複数の語はすべて満たす()
    {
        var r = LauncherFilter.Filter(Items(), "#linux web");
        Assert.Single(r);
        Assert.Empty(LauncherFilter.Filter(Items(), "#linux core"));
    }

    [Fact]
    public void 飛び飛びの文字でも当たる()
    {
        var r = LauncherFilter.Filter(Items(), "mr01");
        Assert.Equal("mail-relay01", r.Single().Name);
    }

    [Fact]
    public void グループ名でも当たる()
    {
        var r = LauncherFilter.Filter(Items(), "ネットワーク");
        Assert.Equal(2, r.Count);
    }

    [Fact]
    public void 空なら全部()
    {
        Assert.Equal(5, LauncherFilter.Filter(Items(), "  ").Count);
    }

    [Fact]
    public void 見本のhostsを保存して読める()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ttmux-hosts-" + Guid.NewGuid().ToString("N"));
        try
        {
            var f = Path.Combine(dir, "hosts.json");
            JsonStore.Save(f, HostsFile.Sample());
            var r = JsonStore.Load<HostsFile>(f);
            Assert.Equal(3, r.Hosts.Count);
            Assert.Equal("本番", r.Environments[0].Name);
            Assert.Equal(new[] { "cisco" }, r.Hosts[1].Tags);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
