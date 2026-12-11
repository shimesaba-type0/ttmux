using System.Text;
using Ttmux.Core.Macro;
using Xunit;

namespace Ttmux.Core.Tests.Macro;

public class TtlTokenizerTests
{
    private static List<(string Text, TtlKind Kind)> Lex(string line)
    {
        var inBlock = false;
        return TtlTokenizer.TokenizeLine(line, ref inBlock)
            .Where(t => t.Kind != TtlKind.Text)
            .Select(t => (line.Substring(t.Start, t.Length), t.Kind)).ToList();
    }

    [Fact]
    public void コマンドと文字列とコメント()
    {
        var t = Lex("sendln 'show run' ; 設定を見る");
        Assert.Equal(("sendln", TtlKind.Command), t[0]);
        Assert.Equal(("'show run'", TtlKind.String), t[1]);
        Assert.Equal(("; 設定を見る", TtlKind.Comment), t[2]);
    }

    [Fact]
    public void 文字列の中のセミコロンはコメントではない()
    {
        var t = Lex("send \"a;b\" #13");
        Assert.Equal(("\"a;b\"", TtlKind.String), t[1]);
        Assert.Equal(("#13", TtlKind.CharCode), t[2]);
    }

    [Fact]
    public void 制御とラベルと変数と数()
    {
        var t = Lex("if result=2 then goto retry");
        Assert.Equal(TtlKind.Keyword, t[0].Kind);
        Assert.Equal(("result", TtlKind.Variable), t[1]);
        Assert.Equal(("=", TtlKind.Operator), t[2]);
        Assert.Equal(("2", TtlKind.Number), t[3]);
        Assert.Equal(TtlKind.Keyword, t[4].Kind);
        Assert.Equal(TtlKind.Keyword, t[5].Kind);
        Assert.Equal((":retry", TtlKind.Label), Lex(":retry")[0]);
        Assert.Equal(("$1F", TtlKind.Number), Lex("x = $1F")[2]);
        Assert.Equal(("#$1B", TtlKind.CharCode), Lex("send #$1B")[1]);
    }

    [Fact]
    public void thenのあとのコマンド()
    {
        var t = Lex("if result then sendln 'y'");
        Assert.Equal(("sendln", TtlKind.Command), t[3]);
    }

    [Fact]
    public void 先頭以外のコマンド名は変数()
    {
        var t = Lex("strcopy wait 1 2 buf");
        Assert.Equal(TtlKind.Command, t[0].Kind);
        Assert.Equal(("wait", TtlKind.Variable), t[1]);
    }

    [Fact]
    public void ブロックコメントは行をまたぐ()
    {
        var lines = new[] { "wait '#' /* ここから", "まだコメント", "おわり */ sendln" };
        var all = TtlTokenizer.Tokenize(lines);
        Assert.Contains(all[0], x => x.Kind == TtlKind.Comment && lines[0].Substring(x.Start, x.Length) == "/* ここから");
        Assert.Equal(TtlKind.Comment, Assert.Single(all[1]).Kind);
        Assert.Equal(TtlKind.Comment, all[2][0].Kind);
        Assert.Equal("sendln", lines[2].Substring(all[2].Last().Start, all[2].Last().Length));
    }

    [Fact]
    public void 字句は行をすき間なく覆う()
    {
        var line = "  connect 'host:22 /ssh /auth=publickey' ; 接続";
        var inBlock = false;
        var pos = 0;
        foreach (var t in TtlTokenizer.TokenizeLine(line, ref inBlock))
        {
            Assert.Equal(pos, t.Start);
            pos += t.Length;
        }
        Assert.Equal(line.Length, pos);
    }

    [Fact]
    public void 文字コードを見分けて読む()
    {
        Assert.Equal("接続", MacroText.Decode(Encoding.UTF8.GetBytes("接続")));
        Assert.Equal("接続", MacroText.Decode(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("接続")).ToArray()));
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Assert.Equal("接続", MacroText.Decode(Encoding.GetEncoding(932).GetBytes("接続")));
        Assert.Equal(new[] { "a", "b", "c" }, MacroText.SplitLines("a\r\nb\nc"));
    }
}
