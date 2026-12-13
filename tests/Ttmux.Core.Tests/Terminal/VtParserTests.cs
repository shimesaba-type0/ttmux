using Ttmux.Core.Terminal;
using Xunit;

namespace Ttmux.Core.Tests.Terminal;

public class VtParserTests
{
    private static (VtScreen Screen, VtParser Parser) New(int cols = 10, int rows = 4, bool ambiguousWide = false)
    {
        var s = new VtScreen(cols, rows, ambiguousWide);
        return (s, new VtParser(s));
    }

    [Fact]
    public void PrintsTextAndMovesWithCrLf()
    {
        var (s, p) = New();
        p.Feed("ab\r\ncd");
        Assert.Equal("ab", s.RowText(0));
        Assert.Equal("cd", s.RowText(1));
        Assert.Equal((2, 1), (s.CursorX, s.CursorY));
    }

    [Fact]
    public void WrapsAtLastColumnOnlyWhenNextCharComes()
    {
        var (s, p) = New(cols: 4);
        p.Feed("abcd");
        Assert.True(s.WrapPending);
        Assert.Equal(0, s.CursorY);
        p.Feed("e");
        Assert.Equal("abcd", s.RowText(0));
        Assert.Equal("e", s.RowText(1));
    }

    [Fact]
    public void CrAfterFullLineDoesNotWrap()
    {
        var (s, p) = New(cols: 4);
        p.Feed("abcd\r\nx");
        Assert.Equal("abcd", s.RowText(0));
        Assert.Equal("x", s.RowText(1));
    }

    [Fact]
    public void NoAutoWrapOverwritesLastColumn()
    {
        var (s, p) = New(cols: 4);
        p.Feed("\x1b[?7labcdef");
        Assert.Equal("abcf", s.RowText(0));
        Assert.Equal("", s.RowText(1));
    }

    [Fact]
    public void ScrollsWhenLineFeedAtBottom()
    {
        var (s, p) = New(rows: 3);
        p.Feed("1\r\n2\r\n3\r\n4");
        Assert.Equal("2\n3\n4", s.Text());
    }

    [Fact]
    public void CursorPositionAndEraseInLine()
    {
        var (s, p) = New();
        p.Feed("0123456789\x1b[1;4H\x1b[K");
        Assert.Equal("012", s.RowText(0));
        p.Feed("\x1b[2;3HX\x1b[1K");
        Assert.Equal("", s.RowText(1));
        Assert.Equal((3, 1), (s.CursorX, s.CursorY));
    }

    [Fact]
    public void EraseInDisplayClearsBelowAndAbove()
    {
        var (s, p) = New(rows: 3);
        p.Feed("aaa\r\nbbb\r\nccc\x1b[2;2H\x1b[J");
        Assert.Equal("aaa\nb\n", s.Text());
        p.Feed("\x1b[2J");
        Assert.Equal("\n\n", s.Text());
    }

    [Fact]
    public void ScrollRegionKeepsLinesOutside()
    {
        var (s, p) = New(rows: 4);
        p.Feed("top\x1b[2;3r\x1b[2;1Ha\r\nb\r\nc\x1b[4;1Hbottom");
        Assert.Equal("top\nb\nc\nbottom", s.Text());
    }

    [Fact]
    public void ReverseIndexAtTopScrollsDown()
    {
        var (s, p) = New(rows: 3);
        p.Feed("a\r\nb\r\nc\x1b[H\x1bMz");
        Assert.Equal("z\na\nb", s.Text());
    }

    [Fact]
    public void InsertAndDeleteLines()
    {
        var (s, p) = New(rows: 4);
        p.Feed("1\r\n2\r\n3\r\n4\x1b[2;1H\x1b[L");
        Assert.Equal("1\n\n2\n3", s.Text());
        p.Feed("\x1b[2M");
        Assert.Equal("1\n3\n\n", s.Text());
    }

    [Fact]
    public void InsertDeleteAndEraseChars()
    {
        var (s, p) = New();
        p.Feed("abcdef\x1b[1;2H\x1b[2@");
        Assert.Equal("a  bcdef", s.RowText(0));
        p.Feed("\x1b[3P");
        Assert.Equal("acdef", s.RowText(0));
        p.Feed("\x1b[2X");
        Assert.Equal("a  ef", s.RowText(0));
    }

    [Fact]
    public void InsertModeShiftsText()
    {
        var (s, p) = New();
        p.Feed("abc\x1b[1;2H\x1b[4hXY\x1b[4lZ");
        Assert.Equal("aXYZc", s.RowText(0));
    }

    [Fact]
    public void SgrColorsAndStyles()
    {
        var (s, p) = New();
        p.Feed("\x1b[1;31;44ma\x1b[38;5;200;48;2;1;2;3mb\x1b[0;7mc\x1b[93md\x1b[mE");
        Assert.Equal(new VtAttr(VtColor.Indexed(1), VtColor.Indexed(4), VtStyle.Bold), s[0, 0].Attr);
        Assert.Equal(new VtAttr(VtColor.Indexed(200), VtColor.Rgb(1, 2, 3), VtStyle.Bold), s[1, 0].Attr);
        Assert.Equal(new VtAttr(VtColor.Default, VtColor.Default, VtStyle.Inverse), s[2, 0].Attr);
        Assert.Equal(VtColor.Indexed(11), s[3, 0].Attr.Fg);
        Assert.Equal(VtAttr.Default, s[4, 0].Attr);
    }

    [Fact]
    public void EraseKeepsBackgroundColor()
    {
        var (s, p) = New();
        p.Feed("\x1b[41m\x1b[2K");
        Assert.Equal(VtColor.Indexed(1), s[5, 0].Attr.Bg);
    }

    [Fact]
    public void WideCharsTakeTwoColumns()
    {
        var (s, p) = New(cols: 5);
        p.Feed("あいう");
        Assert.Equal("あい", s.RowText(0));
        Assert.Equal("う", s.RowText(1));
        Assert.Equal(2, s[0, 0].Width);
        Assert.True(s[1, 0].IsContinuation);
    }

    [Fact]
    public void OverwritingHalfOfWideCharBlanksTheOtherHalf()
    {
        var (s, p) = New();
        p.Feed("あい\x1b[1;2Hx");
        Assert.Equal(" xい", s.RowText(0));
        Assert.Null(s[0, 0].Text);
    }

    [Fact]
    public void AmbiguousWidthFollowsSetting()
    {
        var (narrow, pn) = New();
        pn.Feed("─○");
        Assert.Equal((2, 0), (narrow.CursorX, narrow.CursorY));
        var (wide, pw) = New(ambiguousWide: true);
        pw.Feed("─○");
        Assert.Equal(4, wide.CursorX);
    }

    [Fact]
    public void CombiningCharJoinsPreviousCell()
    {
        var (s, p) = New();
        p.Feed("éx");
        Assert.Equal("é", s[0, 0].Text);
        Assert.Equal("x", s[1, 0].Text);
    }

    [Fact]
    public void SurrogatePairsSplitAcrossFeeds()
    {
        var (s, p) = New();
        var emoji = "😀";
        p.Feed(emoji[0]);
        p.Feed(emoji[1]);
        Assert.Equal(emoji, s[0, 0].Text);
        Assert.Equal(2, s.CursorX);
    }

    [Fact]
    public void EscapeSequenceSplitAcrossFeeds()
    {
        var (s, p) = New();
        foreach (var c in "ab\x1b[1;31mc\x1b[2;5Hd") p.Feed(c.ToString());
        Assert.Equal("abc", s.RowText(0));
        Assert.Equal(VtColor.Indexed(1), s[2, 0].Attr.Fg);
        Assert.Equal("d", s.RowText(1).Trim());
        Assert.Equal('d', s[4, 1].Text![0]);
    }

    [Fact]
    public void AltScreenKeepsMainScreen()
    {
        var (s, p) = New(rows: 3);
        p.Feed("prompt$ \x1b[?1049h\x1b[HTOP\x1b[2;1Hmenu");
        Assert.True(s.AltScreen);
        Assert.Equal("TOP\nmenu\n", s.Text());
        p.Feed("\x1b[?1049l");
        Assert.False(s.AltScreen);
        Assert.Equal("prompt$", s.RowText(0));
        Assert.Equal((8, 0), (s.CursorX, s.CursorY));
    }

    [Fact]
    public void LineDrawingCharset()
    {
        var (s, p) = New();
        p.Feed("\x1b(0lqk\x1b(Bq");
        Assert.Equal("┌─┐q", s.RowText(0));
    }

    [Fact]
    public void OscSetsTitleAndIsNotPrinted()
    {
        var (s, p) = New();
        p.Feed("\x1b]0;router1\ax\x1b]2;sw\x1b\\y");
        Assert.Equal("sw", s.Title);
        Assert.Equal("xy", s.RowText(0));
    }

    [Fact]
    public void UnknownSequencesAreIgnored()
    {
        var (s, p) = New();
        p.Feed("a\x1b[>c\x1b[6n\x1bP1$r\x1b\\\x1b[?2004hb\x1b[2 qc");
        Assert.Equal("abc", s.RowText(0));
    }

    [Fact]
    public void SaveAndRestoreCursor()
    {
        var (s, p) = New();
        p.Feed("ab\u001b7\x1b[3;5Hx\u001b8c");
        Assert.Equal("abc", s.RowText(0));
    }

    [Fact]
    public void TabsMoveToEveryEightColumns()
    {
        var (s, p) = New(cols: 20);
        p.Feed("a\tb");
        Assert.Equal(8, s.CursorX - 1);
    }

    [Fact]
    public void BackspaceMovesLeft()
    {
        var (s, p) = New();
        p.Feed("abc\b\bX");
        Assert.Equal("aXc", s.RowText(0));
    }

    [Fact]
    public void ResizeKeepsTopLeftAndCursorOnScreen()
    {
        var (s, p) = New(cols: 6, rows: 4);
        p.Feed("111111\r\n2\r\n3\r\n4");
        s.Resize(3, 2);
        Assert.Equal((3, 2), (s.Cols, s.Rows));
        Assert.Equal("3\n4", s.Text());
        Assert.Equal(1, s.CursorY);
    }

    [Fact]
    public void ResetClearsEverything()
    {
        var (s, p) = New();
        p.Feed("\x1b[31mabc\x1b[2;3r\u001bc");
        Assert.Equal("\n\n\n", s.Text());
        Assert.Equal(VtAttr.Default, s.Pen);
        Assert.Equal(3, s.ScrollBottom);
    }

    [Fact]
    public void RepeatLastChar()
    {
        var (s, p) = New();
        p.Feed("-\x1b[4b");
        Assert.Equal("-----", s.RowText(0));
    }

    [Fact]
    public void VersionChangesWhenContentChanges()
    {
        var (s, p) = New();
        var v = s.Version;
        p.Feed("a");
        Assert.NotEqual(v, s.Version);
    }
}
