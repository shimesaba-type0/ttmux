using System.Net;
using Ttmux.Core.Config;
using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class ViewEndpointsTests
{
    [Fact]
    public void 既定は_127_0_0_1_の空きポート()
    {
        var s = new AppSettings();
        s.Normalize();
        Assert.True(ViewEndpoints.TryResolve(s, out var ep, out _));
        Assert.Equal(IPAddress.Loopback, ep.Address);
        Assert.Equal(0, ep.Port);
    }

    [Fact]
    public void 手で指定した_IP_とポートを使う()
    {
        var s = new AppSettings { ViewListenMode = "manual", ViewAddress = "192.168.10.5", ViewPort = 50000 };
        s.Normalize();
        Assert.True(ViewEndpoints.TryResolve(s, out var ep, out _));
        Assert.Equal(IPAddress.Parse("192.168.10.5"), ep.Address);
        Assert.Equal(50000, ep.Port);
        Assert.True(ViewEndpoints.IsReachableFromOthers(ep.Address));
    }

    [Theory]
    [InlineData("localhost", 50000)]
    [InlineData("127.0.0.1", 0)]
    [InlineData("127.0.0.1", 70000)]
    [InlineData("", 50000)]
    public void 手での指定がおかしければ理由を返す(string address, int port)
    {
        Assert.False(ViewEndpoints.TryParseManual(address, port, out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void IPv6_も書ける()
    {
        Assert.True(ViewEndpoints.TryParseManual("[::1]", 50000, out var ep, out _));
        Assert.Equal(IPAddress.IPv6Loopback, ep.Address);
        Assert.False(ViewEndpoints.IsReachableFromOthers(ep.Address));
    }

    [Fact]
    public void ループバック以外は外から届く()
    {
        Assert.False(ViewEndpoints.IsReachableFromOthers(IPAddress.Parse("127.1.0.1")));
        Assert.True(ViewEndpoints.IsReachableFromOthers(IPAddress.Any));
        Assert.True(ViewEndpoints.IsReachableFromOthers(IPAddress.Parse("10.0.0.2")));
    }

    [Fact]
    public void 全部で待っているときは自分につなぐ()
    {
        Assert.Equal(IPAddress.Loopback, ViewEndpoints.ConnectAddressFor(IPAddress.Any));
        Assert.Equal(IPAddress.IPv6Loopback, ViewEndpoints.ConnectAddressFor(IPAddress.IPv6Any));
        Assert.Equal(IPAddress.Parse("10.0.0.2"), ViewEndpoints.ConnectAddressFor(IPAddress.Parse("10.0.0.2")));
    }

    [Fact]
    public void 待ち受け方の設定がおかしければ_auto_に戻す()
    {
        var s = new AppSettings { ViewListenMode = "???", ViewAddress = " ", ViewPort = -1 };
        s.Normalize();
        Assert.Equal("auto", s.ViewListenMode);
        Assert.Equal("127.0.0.1", s.ViewAddress);
        Assert.Equal(1, s.ViewPort);
    }
}
