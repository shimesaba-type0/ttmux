namespace Ttmux.Core.Terminal;

/// <summary>DEC の線画用の文字(ESC ( 0)を Unicode の罫線などに置き換える。</summary>
public static class LineDrawing
{
    private const string From = "`abcdefghijklmnopqrstuvwxyz{|}~_";
    private const string To = "◆▒␉␌␍␊°±␤␋┘┐┌└┼⎺⎻─⎼⎽├┤┴┬│≤≥π≠£· ";

    public static string Map(string ch)
    {
        if (ch.Length != 1) return ch;
        var i = From.IndexOf(ch[0]);
        return i < 0 ? ch : To[i].ToString();
    }
}
