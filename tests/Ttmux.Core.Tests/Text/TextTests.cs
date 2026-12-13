using Ttmux.Core.Config;
using Ttmux.Core.Text;
using Xunit;

namespace Ttmux.Core.Tests.Text;

public class TextFontsTests
{
    [Fact]
    public void UsesConfiguredFontWhenInstalled()
    {
        Assert.Equal("Cascadia Mono", TextFonts.Pick(" Cascadia Mono ", _ => true));
    }

    [Fact]
    public void FallsBackToJapaneseMonospaceFirst()
    {
        var installed = new HashSet<string> { "MS Gothic", "Consolas" };
        Assert.Equal("MS Gothic", TextFonts.Pick("無いフォント", installed.Contains));
        Assert.Equal("MS Gothic", TextFonts.Pick("", installed.Contains));
        Assert.Equal("BIZ UDGothic", TextFonts.Pick(null, _ => true));
    }

    [Fact]
    public void FallsBackToConsolasWhenNothingIsInstalled()
    {
        Assert.Equal("Consolas", TextFonts.Pick("x", _ => false));
    }

    [Theory]
    [InlineData("BIZ UDGothic", true)]
    [InlineData("MS Gothic", true)]
    [InlineData("ＭＳ ゴシック", true)]
    [InlineData("メイリオ", true)]
    [InlineData("Consolas", false)]
    [InlineData("Cascadia Mono", false)]
    public void TellsJapaneseFonts(string name, bool expected)
    {
        Assert.Equal(expected, TextFonts.LooksJapanese(name));
    }
}

public class RtfTextTests
{
    private const string Bs = "\\";

    [Fact]
    public void JapaneseCharactersBecomeUnicodeEscapes()
    {
        Assert.Equal("aa" + Bs + "u12354?" + Bs + "u12354?", RtfText.Escape("aaああ"));
    }

    [Fact]
    public void HighCharactersUseSignedValues()
    {
        // Ａ(U+FF21)は 16 ビットの符号付きで書く
        Assert.Equal(@"\u-223?", RtfText.Escape("Ａ"));
    }

    [Fact]
    public void EscapesSpecialCharactersAndDropsControls()
    {
        Assert.Equal(@"\{a\}\\b\tab c", RtfText.Escape("{a}\\b\tc\u0001"));
    }

    [Fact]
    public void JapaneseFontGetsShiftJisCharset()
    {
        Assert.Equal(@"{\fonttbl{\f0\fmodern\fcharset128 MS Gothic;}}", RtfText.FontTable("MS Gothic"));
        Assert.Equal(@"{\fonttbl{\f0\fmodern\fcharset0 Consolas;}}", RtfText.FontTable("Consolas"));
    }

    [Fact]
    public void JapaneseFontNameIsWrittenInShiftJis()
    {
        // ＭＳ = 82 6C 82 72
        Assert.StartsWith(@"{\fonttbl{\f0\fmodern\fcharset128 \'82\'6c\'82\'72 ", RtfText.FontTable("ＭＳ ゴシック"));
    }

    [Fact]
    public void FontSizeIsInHalfPoints()
    {
        Assert.Equal(@"\f0\fs21 ", RtfText.FontSize(10.5f));
    }
}

public class TextSettingsTests
{
    [Fact]
    public void DefaultsAreJapaneseFriendly()
    {
        var s = new AppSettings();
        s.Normalize();
        Assert.Equal("", s.TextFont);
        Assert.Equal(10f, s.TextFontSize);
        Assert.Equal("#1F2328/#FFFFFF", s.TextColors);
        Assert.True(s.MemoLineNumbers);
        Assert.False(s.MemoWordWrap);
    }

    [Fact]
    public void NormalizeKeepsValuesInRange()
    {
        var s = new AppSettings { TextFont = "  MS Gothic ", TextFontSize = 200f, TextColors = "bad" };
        s.Normalize();
        Assert.Equal("MS Gothic", s.TextFont);
        Assert.Equal(TextFonts.MaxSize, s.TextFontSize);
        Assert.Equal(AppSettings.DefaultTextColors, s.TextColors);

        s.TextFontSize = float.NaN;
        s.Normalize();
        Assert.Equal(TextFonts.DefaultSize, s.TextFontSize);
    }
}
