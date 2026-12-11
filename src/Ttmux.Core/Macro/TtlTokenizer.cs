namespace Ttmux.Core.Macro;

/// <summary>TTL(Tera Term のマクロ)の色付け用の字句の種類。</summary>
public enum TtlKind
{
    Text,
    Comment,
    String,
    CharCode,
    Number,
    Keyword,
    Command,
    Label,
    Variable,
    Operator,
}

public readonly record struct TtlToken(int Start, int Length, TtlKind Kind);

/// <summary>
/// TTL を色付けのために字句に分ける。文法の正しさは見ず、行ごとに読み進める。
/// ブロックコメント(/* … */)は行をまたげる。
/// </summary>
public static class TtlTokenizer
{
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "if", "then", "elseif", "else", "endif", "for", "next", "while", "endwhile", "do", "loop",
        "until", "enduntil", "break", "continue", "goto", "call", "return", "end", "exit", "include",
        "and", "or", "xor", "not",
    };

    private static readonly HashSet<string> Commands = new(StringComparer.OrdinalIgnoreCase)
    {
        "bplusrecv", "bplussend", "callmenu", "changedir", "clearscreen", "closett", "connect", "cygconnect",
        "disconnect", "dispstr", "enablekeyb", "flushrecv", "gethostname", "getmodemstatus", "gettitle",
        "kmtfinish", "kmtget", "kmtrecv", "kmtsend", "loadkeymap", "logautoclosemode", "logclose", "loginfo",
        "logopen", "logpause", "logrotate", "logstart", "logwrite", "quickvanrecv", "quickvansend", "recvln",
        "restoresetup", "scprecv", "scpsend", "send", "sendbinary", "sendbreak", "sendbroadcast", "sendfile",
        "sendkcode", "sendln", "sendlnbroadcast", "sendlnmulticast", "sendmulticast", "sendtext", "setbaud",
        "setdebug", "setdtr", "setecho", "setflowctrl", "setmulticastname", "setrts", "setserialdelaychar",
        "setserialdelayline", "setspeed", "setsync", "settitle", "showtt", "testlink", "unlink", "wait",
        "wait4all", "waitevent", "waitln", "waitn", "waitrecv", "waitregex", "xmodemrecv", "xmodemsend",
        "ymodemrecv", "ymodemsend", "zmodemrecv", "zmodemsend",
        "code2str", "expandenv", "int2str", "regexoption", "sprintf", "sprintf2", "str2code", "str2int",
        "strcompare", "strconcat", "strcopy", "strinsert", "strjoin", "strlen", "strmatch", "strremove",
        "strreplace", "strscan", "strspecial", "strsplit", "strtrim", "tolower", "toupper",
        "basename", "dirname", "fileclose", "fileconcat", "filecopy", "filecreate", "filedelete",
        "filelock", "filemarkptr", "fileopen", "filereadln", "fileread", "filerename", "filesearch",
        "fileseek", "fileseekback", "filestat", "filestrseek", "filestrseek2", "filetruncate",
        "fileunlock", "filewrite", "filewriteln", "findfirst", "findnext", "findclose", "foldercreate",
        "folderdelete", "foldersearch", "getdir", "getfileattr", "makepath", "setdir", "setfileattr",
        "delpassword", "delpassword2", "getpassword", "getpassword2", "ispassword", "ispassword2",
        "passwordbox", "setpassword", "setpassword2",
        "beep", "bringupbox", "checksum8", "checksum16", "checksum32", "closesbox", "clipb2var",
        "crc16", "crc32", "dirnamebox", "exec", "filenamebox", "getdate", "getenv", "getipv4addr",
        "getipv6addr", "getspecialfolder", "gettime", "getttdir", "getver", "ifdefined", "inputbox",
        "intdim", "listbox", "messagebox", "random", "rotateleft", "rotateright", "setdate", "setdlgpos",
        "setenv", "setexitcode", "settime", "show", "statusbox", "strdim", "uptime", "var2clipb",
        "yesnobox", "mpause", "pause", "sendkcode", "getttpos", "setttpos",
    };

    /// <summary>1 行を字句に分ける。inBlockComment は前の行から続くブロックコメントの中かどうか(読み終えた状態に更新される)。</summary>
    public static List<TtlToken> TokenizeLine(string line, ref bool inBlockComment)
    {
        var tokens = new List<TtlToken>();
        var i = 0;
        var firstWord = true;
        while (i < line.Length)
        {
            if (inBlockComment)
            {
                var end = line.IndexOf("*/", i, StringComparison.Ordinal);
                var stop = end < 0 ? line.Length : end + 2;
                tokens.Add(new TtlToken(i, stop - i, TtlKind.Comment));
                i = stop;
                if (end >= 0) inBlockComment = false;
                continue;
            }

            var c = line[i];
            if (char.IsWhiteSpace(c))
            {
                var s = i;
                while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
                tokens.Add(new TtlToken(s, i - s, TtlKind.Text));
                continue;
            }
            if (c == ';')
            {
                tokens.Add(new TtlToken(i, line.Length - i, TtlKind.Comment));
                break;
            }
            if (c == '/' && i + 1 < line.Length && line[i + 1] == '*')
            {
                inBlockComment = true;
                continue;
            }
            if (c is '\'' or '"')
            {
                var end = line.IndexOf(c, i + 1);
                var stop = end < 0 ? line.Length : end + 1;
                tokens.Add(new TtlToken(i, stop - i, TtlKind.String));
                i = stop;
                firstWord = false;
                continue;
            }
            if (c == '#' && i + 1 < line.Length && (char.IsDigit(line[i + 1]) || line[i + 1] == '$'))
            {
                var s = i++;
                i = ReadNumber(line, i);
                tokens.Add(new TtlToken(s, i - s, TtlKind.CharCode));
                firstWord = false;
                continue;
            }
            if (char.IsDigit(c) || (c == '$' && i + 1 < line.Length && Uri.IsHexDigit(line[i + 1])))
            {
                var s = i;
                i = ReadNumber(line, i);
                tokens.Add(new TtlToken(s, i - s, TtlKind.Number));
                firstWord = false;
                continue;
            }
            if (c == ':' && firstWord && i + 1 < line.Length && IsWordStart(line[i + 1]))
            {
                var s = i++;
                while (i < line.Length && IsWordPart(line[i])) i++;
                tokens.Add(new TtlToken(s, i - s, TtlKind.Label));
                firstWord = false;
                continue;
            }
            if (IsWordStart(c))
            {
                var s = i;
                while (i < line.Length && IsWordPart(line[i])) i++;
                var word = line[s..i];
                var kind = Keywords.Contains(word) ? TtlKind.Keyword
                    : firstWord && Commands.Contains(word) ? TtlKind.Command
                    : TtlKind.Variable;
                tokens.Add(new TtlToken(s, i - s, kind));
                // "if x then sendln 'a'" のように then のあとにもコマンドが来る
                firstWord = kind == TtlKind.Keyword && (word.Equals("then", StringComparison.OrdinalIgnoreCase) || word.Equals("else", StringComparison.OrdinalIgnoreCase));
                continue;
            }
            tokens.Add(new TtlToken(i, 1, TtlKind.Operator));
            i++;
            firstWord = false;
        }
        return tokens;
    }

    /// <summary>全体を行に分けて字句に分ける。</summary>
    public static List<List<TtlToken>> Tokenize(IReadOnlyList<string> lines)
    {
        var result = new List<List<TtlToken>>(lines.Count);
        var inBlock = false;
        foreach (var line in lines) result.Add(TokenizeLine(line, ref inBlock));
        return result;
    }

    private static int ReadNumber(string line, int i)
    {
        if (i < line.Length && line[i] == '$')
        {
            i++;
            while (i < line.Length && Uri.IsHexDigit(line[i])) i++;
        }
        else
        {
            while (i < line.Length && char.IsDigit(line[i])) i++;
        }
        return i;
    }

    private static bool IsWordStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsWordPart(char c) => char.IsLetterOrDigit(c) || c == '_';
}
