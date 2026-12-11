using Ttmux.Core.Config;

namespace Ttmux.Core.Tests.Config;

public class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ttmux-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void 無いファイルは既定値()
    {
        var s = JsonStore.Load<AppSettings>(Path.Combine(_dir, "none.json"));
        Assert.Equal("G", s.TriggerKey);
        Assert.Equal(500, s.TriggerIntervalMs);
        Assert.Equal("notepad.exe", s.EditorPath);
    }

    [Fact]
    public void 保存して読み戻せる()
    {
        var paths = new AppPaths(_dir);
        var s = new AppSettings { TeraTermPath = @"C:\tt\ttermpro.exe", TriggerKey = "Q", TriggerIntervalMs = 400, MacroFolder = @"D:\マクロ" };
        JsonStore.Save(paths.SettingsFile, s);
        var r = JsonStore.Load<AppSettings>(paths.SettingsFile);
        Assert.Equal(@"C:\tt\ttermpro.exe", r.TeraTermPath);
        Assert.Equal("Q", r.TriggerKey);
        Assert.Equal(400, r.TriggerIntervalMs);
        Assert.Equal(@"D:\マクロ", r.MacroFolder);
        Assert.Contains("マクロ", File.ReadAllText(paths.SettingsFile));
    }

    [Fact]
    public void 壊れたファイルは既定値で始めて退避する()
    {
        Directory.CreateDirectory(_dir);
        var f = Path.Combine(_dir, "settings.json");
        File.WriteAllText(f, "{ こわれている");
        var s = JsonStore.Load<AppSettings>(f);
        Assert.Equal("G", s.TriggerKey);
        Assert.True(File.Exists(f + ".bak"));
    }

    [Theory]
    [InlineData(50, 150)]
    [InlineData(500, 500)]
    [InlineData(99999, 2000)]
    public void 間隔は範囲に収める(int input, int expected)
    {
        var s = new AppSettings { TriggerIntervalMs = input, TriggerKey = " q ", EditorPath = "" };
        s.Normalize();
        Assert.Equal(expected, s.TriggerIntervalMs);
        Assert.Equal("Q", s.TriggerKey);
        Assert.Equal("notepad.exe", s.EditorPath);
    }
}
