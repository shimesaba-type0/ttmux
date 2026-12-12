using System.Security.Cryptography;
using System.Text;
using Ttmux.Core.Config;
using Ttmux.Core.Hosts;
using Ttmux.Core.Security;
using Xunit;

namespace Ttmux.Core.Tests.Security;

public sealed class AppLockTests : IDisposable
{
    private const int FastIterations = 1000;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ttmux-lock-" + Guid.NewGuid().ToString("N"));

    public AppLockTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>同じデータには同じ署名を返す、偽物の Windows Hello。</summary>
    private sealed class FakeHello : IHelloSigner
    {
        public byte[] Secret = RandomNumberGenerator.GetBytes(32);
        public bool Available = true;
        public int Calls;

        public Task<bool> IsAvailableAsync() => Task.FromResult(Available);

        public bool HasKey;

        public Task<byte[]> SignAsync(byte[] data, bool create)
        {
            Calls++;
            if (!HasKey && !create) throw new UnlockException("鍵がありません。");
            HasKey = true;
            return Task.FromResult(HMACSHA256.HashData(Secret, data).Concat(HMACSHA256.HashData(Secret, Enumerable.Reverse(data).ToArray())).ToArray());
        }

        public Task DeleteAsync() => Task.CompletedTask;
    }

    private static HostsFile Sample() => new()
    {
        Hosts = { new HostEntry { Name = "web01", Macro = "web01.ttl", Group = "本社" } },
        Macros = { new MacroEntry { Name = "show-run", Macro = "auto/show-run.ttl" } },
    };

    [Fact]
    public async Task パスワードで暗号化して開ける()
    {
        using var key = await AppLock.CreateAsync("correct horse", null, iterations: FastIterations);
        var path = Path.Combine(_dir, "hosts.json");
        HostsStore.Save(path, Sample(), key);

        Assert.True(HostsStore.IsEncrypted(path));
        Assert.DoesNotContain("web01", File.ReadAllText(path));
        Assert.Throws<HostsLockedException>(() => HostsStore.Load(path, null));

        using var opened = AppLock.UnlockWithPassword(key.File, "correct horse");
        var file = HostsStore.Load(path, opened);
        Assert.Equal("web01", file.Hosts.Single().Name);
        Assert.Equal("show-run", file.Macros.Single().Name);
    }

    [Fact]
    public async Task パスワードが違うと開けない()
    {
        using var key = await AppLock.CreateAsync("correct horse", null, iterations: FastIterations);
        var ex = Assert.Throws<UnlockException>(() => AppLock.UnlockWithPassword(key.File, "wrong horse"));
        Assert.Contains("違います", ex.Message);
    }

    [Fact]
    public async Task HelloでもパスワードでもHelloだけでも開ける()
    {
        var hello = new FakeHello();
        using var both = await AppLock.CreateAsync("correct horse", hello, iterations: FastIterations);
        Assert.True(both.File.HasPassword);
        Assert.True(both.File.HasHello);
        var path = Path.Combine(_dir, "hosts.json");
        HostsStore.Save(path, Sample(), both);

        using (var byHello = await AppLock.UnlockWithHelloAsync(both.File, hello))
            Assert.Equal("web01", HostsStore.Load(path, byHello).Hosts.Single().Name);
        using (var byPassword = AppLock.UnlockWithPassword(both.File, "correct horse"))
            Assert.Equal("web01", HostsStore.Load(path, byPassword).Hosts.Single().Name);

        using var helloOnly = await AppLock.CreateAsync(null, new FakeHello(), iterations: FastIterations);
        Assert.False(helloOnly.File.HasPassword);
        Assert.Throws<UnlockException>(() => AppLock.UnlockWithPassword(helloOnly.File, "correct horse"));
    }

    [Fact]
    public async Task 別のHelloの鍵では開けない()
    {
        using var key = await AppLock.CreateAsync(null, new FakeHello(), iterations: FastIterations);
        await Assert.ThrowsAsync<UnlockException>(() => AppLock.UnlockWithHelloAsync(key.File, new FakeHello()));
    }

    [Fact]
    public async Task Helloだけのときは2回署名して確かめる_パスワードもあれば1回()
    {
        var helloOnly = new FakeHello();
        using (await AppLock.CreateAsync(null, helloOnly, iterations: FastIterations)) { }
        Assert.Equal(2, helloOnly.Calls);
        var both = new FakeHello();
        using (await AppLock.CreateAsync("correct horse", both, iterations: FastIterations)) { }
        Assert.Equal(1, both.Calls);
    }

    [Fact]
    public async Task 開くときにHelloの鍵が無ければ作らずに失敗する()
    {
        using var key = await AppLock.CreateAsync("correct horse", new FakeHello(), iterations: FastIterations);
        var fresh = new FakeHello();
        await Assert.ThrowsAsync<UnlockException>(() => AppLock.UnlockWithHelloAsync(key.File, fresh));
        Assert.False(fresh.HasKey);
    }

    [Fact]
    public async Task Helloが使えないと作れない()
    {
        await Assert.ThrowsAsync<UnlockException>(() => AppLock.CreateAsync(null, new FakeHello { Available = false }));
    }

    [Fact]
    public async Task 開け方を変えてもデータ鍵はそのままで今のファイルが読める()
    {
        var hello = new FakeHello();
        using var first = await AppLock.CreateAsync("correct horse", null, iterations: FastIterations);
        var path = Path.Combine(_dir, "hosts.json");
        HostsStore.Save(path, Sample(), first);

        // パスワードはそのまま、Hello を足す
        using var second = await AppLock.CreateAsync(null, hello, first, keepPassword: true, iterations: FastIterations);
        Assert.Same(first.File.Slots.Single(), second.File.Slots.First(s => s.Kind == LockSlot.PasswordKind));
        using var byHello = await AppLock.UnlockWithHelloAsync(second.File, hello);
        Assert.Equal("web01", HostsStore.Load(path, byHello).Hosts.Single().Name);

        // パスワードを変える
        using var third = await AppLock.CreateAsync("battery staple", null, second, keepHello: true, iterations: FastIterations);
        Assert.Throws<UnlockException>(() => AppLock.UnlockWithPassword(third.File, "correct horse"));
        using var byNew = AppLock.UnlockWithPassword(third.File, "battery staple");
        Assert.Equal("web01", HostsStore.Load(path, byNew).Hosts.Single().Name);
    }

    [Fact]
    public async Task lockjsonを書いて読み直せる()
    {
        using var key = await AppLock.CreateAsync("correct horse", new FakeHello(), iterations: FastIterations);
        var path = Path.Combine(_dir, "lock.json");
        HostsStore.SaveLockFile(path, key.File);
        var read = AppLock.LoadLockFile(path)!;
        Assert.True(read.HasPassword && read.HasHello);
        using var opened = AppLock.UnlockWithPassword(read, "correct horse");
        Assert.Null(AppLock.LoadLockFile(Path.Combine(_dir, "none.json")));

        File.WriteAllText(path, "{ \"format\": \"ttmux-lock\", \"slots\": [] }");
        Assert.Throws<UnlockException>(() => AppLock.LoadLockFile(path));
    }

    [Fact]
    public void 平文のhostsjsonは今まで通り読める()
    {
        var path = Path.Combine(_dir, "hosts.json");
        HostsStore.Save(path, Sample(), null);
        Assert.False(HostsStore.IsEncrypted(path));
        Assert.Equal("web01", HostsStore.Load(path, null).Hosts.Single().Name);
        Assert.Contains("web01", File.ReadAllText(path, Encoding.UTF8));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("short", false)]
    [InlineData("12345678", true)]
    public void マスターパスワードの長さ(string? password, bool ok) =>
        Assert.Equal(ok, AppLock.ValidatePassword(password) == null);
}
