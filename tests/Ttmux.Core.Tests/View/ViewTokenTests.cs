using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class ViewTokenTests
{
    [Fact]
    public void 毎回ちがう合言葉で_URL_に使える文字だけ()
    {
        var a = ViewToken.Create();
        var b = ViewToken.Create();
        Assert.NotEqual(a, b);
        Assert.Equal(43, a.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", a);
    }

    [Fact]
    public void 合言葉を比べる()
    {
        Assert.True(ViewToken.Matches("abc", "abc"));
        Assert.False(ViewToken.Matches("abc", "abd"));
        Assert.False(ViewToken.Matches("abc", "abcd"));
        Assert.False(ViewToken.Matches("abc", null));
        Assert.False(ViewToken.Matches("", ""));
    }
}
