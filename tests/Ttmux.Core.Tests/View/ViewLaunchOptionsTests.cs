using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class ViewLaunchOptionsTests
{
    [Fact]
    public void view_の引数を読む()
    {
        var args = new[] { "--view", "--host", "127.0.0.1", "--port", "51234", "--token-stdin" };
        Assert.True(ViewLaunchOptions.IsViewMode(args));
        Assert.True(ViewLaunchOptions.TryParse(args, out var o, out _));
        Assert.Equal("127.0.0.1", o.Host);
        Assert.Equal(51234, o.Port);
        Assert.True(o.TokenFromStdin);
        Assert.True(o.HasTarget);
    }

    [Fact]
    public void つなぎ先が無ければ入力欄を出す()
    {
        Assert.True(ViewLaunchOptions.TryParse(new[] { "--view" }, out var o, out _));
        Assert.False(o.HasTarget);
        Assert.False(ViewLaunchOptions.IsViewMode(Array.Empty<string>()));
    }

    [Fact]
    public void IPv6_の角かっこは外す()
    {
        Assert.True(ViewLaunchOptions.TryParse(new[] { "--view", "--host", "[::1]", "--port", "5000" }, out var o, out _));
        Assert.Equal("::1", o.Host);
    }

    [Theory]
    [InlineData("--view", "--port", "0")]
    [InlineData("--view", "--port", "abc")]
    [InlineData("--view", "--host")]
    [InlineData("--view", "--token", "secret")]
    public void おかしな引数は理由を返す(params string[] args)
    {
        Assert.False(ViewLaunchOptions.TryParse(args, out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void 本体が渡す引数に合言葉は入らない()
    {
        var text = ViewLaunchOptions.BuildArguments("127.0.0.1", 51234);
        Assert.Equal("--view --host 127.0.0.1 --port 51234 --token-stdin", text);
        Assert.True(ViewLaunchOptions.TryParse(text.Split(' '), out var o, out _));
        Assert.Equal(51234, o.Port);
    }
}
