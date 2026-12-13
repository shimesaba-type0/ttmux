using Ttmux.Core.Config;
using Ttmux.Core.Hosts;

namespace Ttmux.Core.Tests.Hosts;

public class HostsEditTests
{
    [Fact]
    public void タグはカンマ読点空白で区切りシャープと重なりを外す()
    {
        Assert.Equal(new[] { "nginx", "web", "本番", "linux" }, HostsEdit.ParseTags("nginx, web、本番 #linux NGINX"));
        Assert.Empty(HostsEdit.ParseTags("  "));
        Assert.Equal("a, b", HostsEdit.FormatTags(new[] { "a", "b" }));
    }

    [Fact]
    public void マクロのフォルダーの中は相対パスで外は絶対パス()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ttl");
        Assert.Equal(Path.Combine("dc", "web01.ttl"), HostsEdit.StoreMacroPath(Path.Combine(folder, "dc", "web01.ttl"), folder));
        var outside = Path.Combine(Path.GetTempPath(), "other", "x.ttl");
        Assert.Equal(Path.GetFullPath(outside), HostsEdit.StoreMacroPath(outside, folder));
        Assert.Equal(Path.GetFullPath(outside), HostsEdit.StoreMacroPath(outside, ""));
    }

    [Fact]
    public void ホストとマクロで名前の重なりを見つける()
    {
        var f = TestHosts.Sample();
        f.Macros.Add(new MacroEntry { Name = "show-run", Macro = "show-run.ttl" });
        Assert.NotNull(HostsEdit.NameConflict(f, "WEB01-prod", null));
        Assert.NotNull(HostsEdit.NameConflict(f, "show-run", f.Hosts[0]));
        Assert.Null(HostsEdit.NameConflict(f, "web01-prod", f.Hosts[0]));
        Assert.Null(HostsEdit.NameConflict(f, "new-host", null));
    }

    [Fact]
    public void 無いグループとサブグループは作り新しい色を付ける()
    {
        var f = new HostsFile();
        HostsEdit.EnsureGroup(f, "久留米", "DB");
        HostsEdit.EnsureGroup(f, "久留米", "db");
        HostsEdit.EnsureGroup(f, "福岡", null);
        HostsEdit.EnsureGroup(f, " ", "x");
        Assert.Equal(new[] { "久留米", "福岡" }, f.Groups.Select(g => g.Name));
        Assert.Equal(new[] { "DB" }, f.Groups[0].Subs);
        Assert.NotEqual(f.Groups[0].Color, f.Groups[1].Color);
    }

    [Fact]
    public void グループの名前を変えると中のホストとマクロも付け替える()
    {
        var f = TestHosts.Sample();
        f.Macros.Add(new MacroEntry { Name = "backup", Macro = "b.ttl", Group = "データセンター", Sub = "DB" });
        var g = f.Groups[0];
        HostsEdit.UpdateGroup(f, g, "久留米DC", "#123456", new[] { "Web サーバー" }, new Dictionary<string, string> { ["Web"] = "Web サーバー" });
        var web = f.Hosts.Single(h => h.Name == "web01-prod");
        Assert.Equal("久留米DC", web.Group);
        Assert.Equal("Web サーバー", web.Sub);
        var backup = f.Macros.Single();
        Assert.Equal("久留米DC", backup.Group);
        Assert.Null(backup.Sub); // 消したサブグループにいたものは直下へ
        Assert.Equal("#123456", g.Color);
    }

    [Fact]
    public void グループを消しても中身は残りグループなしへ移る()
    {
        var f = TestHosts.Sample();
        var g = f.Groups.Single(x => x.Name == "ネットワーク");
        Assert.Equal(2, HostsEdit.CountIn(f, "ネットワーク"));
        HostsEdit.DeleteGroup(f, g);
        Assert.DoesNotContain(g, f.Groups);
        Assert.Equal(3, f.Hosts.Count);
        Assert.All(f.Hosts.Where(h => h.Name is "core-sw01" or "lab-rhel"), h => { Assert.Null(h.Group); Assert.Null(h.Sub); });
    }

    [Fact]
    public void 自動化のマクロは候補に入りフォルダーの同じttlは重ねない()
    {
        var folder = Path.Combine(Path.GetTempPath(), "macros");
        var f = new HostsFile();
        f.Macros.Add(new MacroEntry { Name = "show run 一式", Macro = "show-run.ttl", Group = "ネットワーク", Tags = { "#cisco" } });
        var items = HostCatalog.Build(f, folder, new[] { Path.Combine(folder, "show-run.ttl"), Path.Combine(folder, "other.ttl") });
        Assert.Equal(2, items.Count);
        var m = items.Single(i => i.Kind == LaunchKind.Automation);
        Assert.Equal("show run 一式", m.Name);
        Assert.Equal(new[] { "cisco" }, m.Tags);
        Assert.False(m.FromHostsFile);
        Assert.Equal(LaunchKind.Folder, items.Single(i => i.Name == "other").Kind);
    }

    [Fact]
    public void 前の形のhostsjsonもそのまま読める()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ttmux-hosts-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """{ "groups": [ { "name": "A", "subs": ["x"] } ], "hosts": [ { "name": "h1", "macro": "h1.ttl", "group": "A" } ] }""");
        try
        {
            var f = JsonStore.Load<HostsFile>(path);
            Assert.Single(f.Hosts);
            Assert.Empty(f.Macros);
            f.Macros.Add(new MacroEntry { Name = "m1", Macro = "m1.ttl" });
            JsonStore.Save(path, f);
            var again = JsonStore.Load<HostsFile>(path);
            Assert.Equal("m1", again.Macros.Single().Name);
            Assert.Equal("h1", again.Hosts.Single().Name);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static HostsFile Registered() => new()
    {
        Groups = { new() { Name = "本社", Subs = { "Web", "DB" } } },
        Hosts =
        {
            new() { Name = "web01", Group = "本社", Sub = "Web", Env = "本番" },
            new() { Name = "db01", Group = "本社", Sub = "DB", Env = "本番" },
            new() { Name = "lab", Group = "拠点", Env = "開発" },
        },
        Macros = { new() { Name = "show-run", Macro = "a.ttl", Group = "本社", Sub = "Web" } },
    };

    [Fact]
    public void サブグループを消すと中はグループの直下へ移る()
    {
        var file = Registered();
        Assert.Equal(2, HostsEdit.CountInSub(file, "本社", "web"));
        Assert.Equal(2, HostsEdit.DeleteSub(file, "本社", "Web"));
        Assert.Equal(new[] { "DB" }, file.Groups[0].Subs);
        Assert.Null(file.Hosts[0].Sub);
        Assert.Equal("本社", file.Hosts[0].Group);
        Assert.Null(file.Macros[0].Sub);
        Assert.Equal("DB", file.Hosts[1].Sub);
    }

    [Fact]
    public void サブグループの名前を変えると中も付け替える()
    {
        var file = Registered();
        Assert.NotNull(HostsEdit.RenameSub(file, "本社", "Web", "db"));
        Assert.Null(HostsEdit.RenameSub(file, "本社", "Web", "フロント"));
        Assert.Equal(new[] { "フロント", "DB" }, file.Groups[0].Subs);
        Assert.Equal("フロント", file.Hosts[0].Sub);
        Assert.Equal("フロント", file.Macros[0].Sub);
    }

    [Fact]
    public void 欄に無いグループも名前で消せる()
    {
        var file = Registered();
        Assert.Equal(1, HostsEdit.DeleteGroup(file, "拠点"));
        Assert.Null(file.Hosts[2].Group);
        Assert.Equal(3, HostsEdit.DeleteGroup(file, "本社"));
        Assert.Empty(file.Groups);
        Assert.All(file.Hosts, h => Assert.Null(h.Sub));
    }

    [Fact]
    public void 環境の名前を変えると使っているホストも付け替える()
    {
        var file = Registered();
        var prod = HostsEdit.FindEnvironment(file, "本番")!;
        Assert.Equal(2, HostsEdit.CountEnvironment(file, "本番"));
        Assert.NotNull(HostsEdit.SaveEnvironment(file, prod, "開発", "#FFFFFF", "#000000"));
        Assert.Null(HostsEdit.SaveEnvironment(file, prod, "Production", "#FFFFFF", "#200000"));
        Assert.Equal("#200000", prod.Bg);
        Assert.Equal("Production", file.Hosts[0].Env);
        Assert.Equal("開発", file.Hosts[2].Env);
        Assert.Null(HostsEdit.SaveEnvironment(file, null, "ステージング", "#000000", "#FFFFFF"));
        Assert.Equal(4, file.Environments.Count);
        Assert.NotNull(HostsEdit.SaveEnvironment(file, null, " ", "#000000", "#FFFFFF"));
    }

    [Fact]
    public void 環境を消すと使っていたホストは環境なしになる()
    {
        var file = Registered();
        Assert.Equal(2, HostsEdit.DeleteEnvironment(file, HostsEdit.FindEnvironment(file, "本番")!));
        Assert.Null(file.Hosts[0].Env);
        Assert.Equal("開発", file.Hosts[2].Env);
        Assert.DoesNotContain(file.Environments, e => e.Name == "本番");
    }

    [Fact]
    public void 環境を全部消しても空のまま読み戻せる()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ttmux-env-{Guid.NewGuid():N}.json");
        try
        {
            var file = Registered();
            foreach (var e in file.Environments.ToList()) HostsEdit.DeleteEnvironment(file, e);
            JsonStore.Save(path, file);
            Assert.Empty(JsonStore.Load<HostsFile>(path).Environments);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
