using Ttmux.Core.Layout;

namespace Ttmux.Core.Workspace;

/// <summary>開き方。順番 = 1 つずつ、前の Tera Term が出てから次。一度に = まとめて。</summary>
public enum OpenMode
{
    Sequential,
    Parallel,
}

public enum ScriptItemKind
{
    /// <summary>ホスト一覧(hosts.json)かマクロのフォルダーにある名前で開く。</summary>
    Open,

    /// <summary>マクロのファイルを指定して開く。</summary>
    Macro,
}

public sealed record ScriptItem(ScriptItemKind Kind, string Value, int Line);

public sealed class ScriptTab
{
    public string Title { get; set; } = "";
    public OpenMode Mode { get; set; }
    public LayoutKind? Layout { get; set; }

    /// <summary>size の数(比率)。無ければ空。</summary>
    public List<double> Sizes { get; } = new();
    public List<ScriptItem> Items { get; } = new();
}

public sealed record ScriptError(int Line, string Message);

/// <summary>
/// ttmux 自体のマクロ(.wm)。どのホストを、どの並べ方と大きさで、順番に開くか一度に開くかを書く。
/// <code>
/// tab    本番監視(朝)
/// mode   順番          # 順番 / 一度に
/// layout メイン+サブ
/// size   65 35
/// open   web01-prod
/// macro  show-run-all.ttl
/// </code>
/// tab を書くたびに新しいタブになる。tab より前に書いた mode はそのあとのタブの既定になる。
/// </summary>
public sealed class WorkspaceScript
{
    public List<ScriptTab> Tabs { get; } = new();
    public List<ScriptError> Errors { get; } = new();

    public static WorkspaceScript Parse(string text, string defaultTitle)
    {
        var script = new WorkspaceScript();
        var defaultMode = OpenMode.Sequential;
        ScriptTab? tab = null;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (var n = 0; n < lines.Length; n++)
        {
            var lineNo = n + 1;
            var line = StripComment(lines[n]).Trim();
            if (line.Length == 0) continue;
            var sp = line.IndexOfAny(new[] { ' ', '\t' });
            var key = (sp < 0 ? line : line[..sp]).ToLowerInvariant();
            var value = sp < 0 ? "" : line[(sp + 1)..].Trim();

            ScriptTab Current()
            {
                if (tab == null)
                {
                    tab = new ScriptTab { Title = defaultTitle, Mode = defaultMode };
                    script.Tabs.Add(tab);
                }
                return tab;
            }

            switch (key)
            {
                case "tab":
                    tab = new ScriptTab { Title = value.Length > 0 ? value : defaultTitle, Mode = defaultMode };
                    script.Tabs.Add(tab);
                    break;
                case "mode":
                    if (!TryParseMode(value, out var mode))
                    {
                        script.Errors.Add(new ScriptError(lineNo, $"mode は「順番」か「一度に」です: {value}"));
                        break;
                    }
                    if (tab == null) defaultMode = mode;
                    else tab.Mode = mode;
                    break;
                case "layout":
                    if (LayoutState.TryParse(value, out var kind)) Current().Layout = kind;
                    else script.Errors.Add(new ScriptError(lineNo, $"layout は「横に並べる」「縦に積む」「田の字」「メイン+サブ」のどれかです: {value}"));
                    break;
                case "size":
                    var sizes = value.Split(new[] { ' ', '\t', ',', '%' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : -1)
                        .ToList();
                    if (sizes.Count == 0 || sizes.Any(s => s <= 0))
                    {
                        script.Errors.Add(new ScriptError(lineNo, $"size には正の数を並べて書きます(例: size 65 35): {value}"));
                        break;
                    }
                    Current().Sizes.Clear();
                    Current().Sizes.AddRange(sizes);
                    break;
                case "open":
                case "macro":
                    if (value.Length == 0)
                    {
                        script.Errors.Add(new ScriptError(lineNo, $"{key} のあとに名前を書きます"));
                        break;
                    }
                    Current().Items.Add(new ScriptItem(key == "open" ? ScriptItemKind.Open : ScriptItemKind.Macro, Unquote(value), lineNo));
                    break;
                default:
                    script.Errors.Add(new ScriptError(lineNo, $"知らない命令です: {key}"));
                    break;
            }
        }
        return script;
    }

    public static bool TryParseMode(string text, out OpenMode mode)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "順番":
            case "順番に":
            case "sequential":
                mode = OpenMode.Sequential;
                return true;
            case "一度に":
            case "同時":
            case "parallel":
                mode = OpenMode.Parallel;
                return true;
        }
        mode = OpenMode.Sequential;
        return false;
    }

    /// <summary>行頭か空白のあとの # からがコメント(名前の中の # は残す)。</summary>
    private static string StripComment(string line)
    {
        var quote = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quote = !quote;
            if (!quote && line[i] == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1]))) return line[..i];
        }
        return line;
    }

    private static string Unquote(string s) => s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;

    /// <summary>新しく作るときの見本。</summary>
    public const string Sample =
        "# ttmux のワークスペース。左の一覧でダブルクリックすると、この順に開きます。\r\n" +
        "# tab を書くたびに新しいタブになります。\r\n" +
        "\r\n" +
        "tab    本番監視(朝)\r\n" +
        "mode   順番          # 順番 / 一度に\r\n" +
        "layout メイン+サブ   # 横に並べる / 縦に積む / 田の字 / メイン+サブ\r\n" +
        "size   65 35\r\n" +
        "open   web01-prod    # ホスト一覧の名前、またはマクロのフォルダーの .ttl の名前\r\n" +
        "macro  show-run-all.ttl\r\n";
}
