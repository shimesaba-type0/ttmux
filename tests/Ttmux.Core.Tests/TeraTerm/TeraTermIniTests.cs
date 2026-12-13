using Ttmux.Core.Tests.Hosts;
using Ttmux.Core.Hosts;
using Ttmux.Core.TeraTerm;

namespace Ttmux.Core.Tests.TeraTerm;

public class TeraTermIniTests
{
    private static readonly RgbColor White = new(255, 255, 255);
    private static readonly RgbColor Red = new(0x3A, 0x10, 0x10);

    [Fact]
    public void VTColorを差し替える()
    {
        var ini = "[Tera Term]\r\nVTColor=255,255,255,0,0,0\r\nVTFont=Terminal,0,-12,128\r\n[BG]\r\nVTColor=1,1,1,1,1,1\r\n";
        var r = TeraTermIni.WithVtColor(ini, White, Red);
        Assert.Contains("VTColor=255,255,255,58,16,16\r\n", r);
        Assert.Contains("VTFont=Terminal,0,-12,128", r);
        Assert.Contains("[BG]\r\nVTColor=1,1,1,1,1,1", r);
        Assert.True(TeraTermIni.TryReadVtColor(r, out var fg, out var bg));
        Assert.Equal(White, fg);
        Assert.Equal(Red, bg);
    }

    [Fact]
    public void 無ければ節に足す()
    {
        var r = TeraTermIni.WithVtColor("[Tera Term]\nPort=22\n", White, Red);
        Assert.StartsWith("[Tera Term]\nVTColor=255,255,255,58,16,16\nPort=22", r);
        var r2 = TeraTermIni.WithVtColor("", White, Red);
        Assert.StartsWith("[Tera Term]", r2);
    }

    [Fact]
    public void 色の読み書き()
    {
        Assert.True(RgbColor.TryParse("#3a1010", out var c));
        Assert.Equal(Red, c);
        Assert.Equal("#3A1010", c.ToString());
        Assert.True(RgbColor.TryParse("fff", out var w));
        Assert.Equal(White, w);
        Assert.False(RgbColor.TryParse("#12345", out _));
        Assert.False(RgbColor.TryParse("#zzzzzz", out _));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 16)]
    [InlineData(15, 240)]
    [InlineData(16, 255)]
    public void 十六刻みの目盛り(int step, int value)
    {
        Assert.Equal(value, RgbColor.FromStep(step));
        Assert.Equal(step, RgbColor.ToStep((byte)value));
    }

    [Fact]
    public void ホストの色は個別から環境の順()
    {
        var hosts = TestHosts.Sample();
        var prod = new LaunchItem { Name = "a", Env = "本番" };
        Assert.True(HostColors.TryResolve(prod, hosts, out var fg, out var bg));
        Assert.Equal(White, fg);
        Assert.Equal(Red, bg);
        var own = new LaunchItem { Name = "b", Env = "本番", Bg = "#FFFFFF" };
        Assert.True(HostColors.TryResolve(own, hosts, out fg, out bg));
        Assert.Equal(White, bg);
        Assert.Equal(White, fg);
        Assert.False(HostColors.TryResolve(new LaunchItem { Name = "c" }, hosts, out _, out _));
        var light = new LaunchItem { Name = "d", Bg = "#F0F0F0" };
        Assert.True(HostColors.TryResolve(light, hosts, out fg, out _));
        Assert.Equal(new RgbColor(0, 0, 0), fg);
    }

    [Fact]
    public void グループの色()
    {
        Assert.Equal("#2F6FB8", HostColors.GroupColor("データセンター", TestHosts.Sample())!.Value.ToString());
        Assert.Null(HostColors.GroupColor("なし", TestHosts.Sample()));
    }

    [Fact]
    public void 項目を読む()
    {
        var ini = "[Other]\r\nLogDefaultPath=x\r\n[Tera Term]\r\nLogDefaultPath = C:\\logs \r\nVTColor=1,2,3,4,5,6\r\n";
        Assert.Equal("C:\\logs", TeraTermIni.ReadValue(ini, "logdefaultpath"));
        Assert.Null(TeraTermIni.ReadValue(ini, "LogDefaultName"));
    }
}
