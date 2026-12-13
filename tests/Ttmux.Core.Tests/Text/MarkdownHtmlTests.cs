using Ttmux.Core.TeraTerm;
using Ttmux.Core.Text;

namespace Ttmux.Core.Tests.Text;

public class MarkdownHtmlTests
{
    private static readonly MarkdownStyle Light = new("BIZ UDGothic", 10.5f, new RgbColor(0x1F, 0x23, 0x28), new RgbColor(0xFF, 0xFF, 0xFF));

    [Fact]
    public void 見出しと表と箇条書きを変換する()
    {
        var html = MarkdownHtml.Body("# 手順\n\n- 一つ目\n- [x] 済み\n\n| 機器 | IP |\n|---|---|\n| sw01 | 10.0.0.1 |\n\n`show run`");
        Assert.Contains("<h1", html);
        Assert.Contains("手順", html);
        Assert.Contains("<li>一つ目</li>", html);
        Assert.Contains("type=\"checkbox\"", html);
        Assert.Contains("<table>", html);
        Assert.Contains("<td>10.0.0.1</td>", html);
        Assert.Contains("<code>show run</code>", html);
    }

    [Fact]
    public void メモに書いたHTMLは動かさず文字として出す()
    {
        var html = MarkdownHtml.Body("<script>alert(1)</script>\n\n<b>太字</b> と <img src=x onerror=alert(1)>");
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<b>", html);
        Assert.DoesNotContain("<img", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public void ページはスクリプトを止めメモのフォントと色を使う()
    {
        var page = MarkdownHtml.Page("<p>x</p>", Light);
        Assert.Contains("Content-Security-Policy", page);
        Assert.Contains("default-src 'none'", page);
        Assert.DoesNotContain("script-src", page);
        Assert.Contains("\"BIZ UDGothic\"", page);
        Assert.Contains("10.5pt", page);
        Assert.Contains("color: #1F2328", page);
        Assert.Contains("background: #FFFFFF", page);
        Assert.Contains("<body><p>x</p></body>", page);
    }

    [Fact]
    public void フォント名は引用して壊れないようにする()
    {
        Assert.Equal("\"a\\\"b\\\\c\"", MarkdownHtml.CssString("a\"b\\c"));
        Assert.DoesNotContain("<", MarkdownHtml.CssString("</style><script>"));
    }

    [Fact]
    public void 開いてよいリンクはhttpとhttpsとmailtoだけ()
    {
        Assert.True(MarkdownHtml.IsOpenableLink("https://example.com/a"));
        Assert.True(MarkdownHtml.IsOpenableLink("mailto:a@example.com"));
        Assert.False(MarkdownHtml.IsOpenableLink("file:///C:/Windows/system32/cmd.exe"));
        Assert.False(MarkdownHtml.IsOpenableLink("javascript:alert(1)"));
        Assert.False(MarkdownHtml.IsOpenableLink("ms-settings:"));
        Assert.False(MarkdownHtml.IsOpenableLink(null));
    }

    [Fact]
    public void 本文の差し替えに使う文字列は引用する()
    {
        var js = MarkdownHtml.JsString("a\"b</script>\n");
        Assert.StartsWith("\"", js);
        Assert.DoesNotContain("</script>", js);
    }
}
