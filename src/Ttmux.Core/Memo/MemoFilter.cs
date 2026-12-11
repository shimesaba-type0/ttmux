using System.Text.RegularExpressions;

namespace Ttmux.Core.Memo;

/// <summary>絞り込みの 1 段。</summary>
public sealed class FilterStage
{
    public string Text { get; set; } = "";

    /// <summary>この語を含む行を外す。</summary>
    public bool Exclude { get; set; }

    /// <summary>正規表現として扱う。</summary>
    public bool Regex { get; set; }

    /// <summary>大文字と小文字を区別する(既定は区別しない)。</summary>
    public bool CaseSensitive { get; set; }

    public FilterStage Clone() => (FilterStage)MemberwiseClone();
}

/// <summary>行の中で語に一致したところ。Stage は何段目の語か(0 から)。</summary>
public readonly record struct FilterHit(int Start, int Length, int Stage);

/// <summary>1 行の結果。Passed は先頭の段から続けて何段通ったか。</summary>
public sealed record LineFilterResult(int Passed, bool PassedAll, IReadOnlyList<FilterHit> Hits);

public sealed class FilterResult
{
    public required IReadOnlyList<LineFilterResult> Lines { get; init; }

    /// <summary>段ごとの誤り(正規表現が書けていないなど)。誤りの段は無いものとして扱う。</summary>
    public required IReadOnlyList<string?> Errors { get; init; }

    /// <summary>効いている段の数。</summary>
    public required int ActiveStages { get; init; }

    public int PassedCount => Lines.Count(l => l.PassedAll);
}

/// <summary>
/// メモの多段絞り込み。段は AND でつなぐ(1 段目を通った行のうち 2 段目も通った行…)。
/// grep の無いネットワーク機器の出力を、貼り付けてから絞るためのもの。
/// </summary>
public static class MemoFilter
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(200);

    public static FilterResult Run(IReadOnlyList<string> lines, IReadOnlyList<FilterStage> stages)
    {
        var errors = new string?[stages.Count];
        var matchers = new Regex?[stages.Count];
        for (var s = 0; s < stages.Count; s++)
            matchers[s] = Compile(stages[s], out errors[s]);

        var results = new LineFilterResult[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var hits = new List<FilterHit>();
            var passed = 0;
            var stillPassing = true;
            for (var s = 0; s < stages.Count; s++)
            {
                var m = matchers[s];
                if (m == null) continue;
                bool found;
                try
                {
                    var match = m.Match(line);
                    found = match.Success;
                    if (!stages[s].Exclude)
                    {
                        for (; match.Success; match = match.NextMatch())
                        {
                            if (match.Length == 0) continue;
                            hits.Add(new FilterHit(match.Index, match.Length, s));
                        }
                    }
                }
                catch (RegexMatchTimeoutException)
                {
                    errors[s] = "時間がかかりすぎるので止めました";
                    matchers[s] = null;
                    continue;
                }
                var ok = stages[s].Exclude ? !found : found;
                if (stillPassing && ok) passed++;
                else stillPassing = false;
            }
            results[i] = new LineFilterResult(passed, stillPassing, hits);
        }
        return new FilterResult { Lines = results, Errors = errors, ActiveStages = matchers.Count(m => m != null) };
    }

    /// <summary>段を正規表現にする。語が空、または書けていない正規表現なら null。</summary>
    public static Regex? Compile(FilterStage stage, out string? error)
    {
        error = null;
        if (string.IsNullOrEmpty(stage.Text)) return null;
        var options = RegexOptions.CultureInvariant | (stage.CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
        try
        {
            return new Regex(stage.Regex ? stage.Text : System.Text.RegularExpressions.Regex.Escape(stage.Text), options, Timeout);
        }
        catch (ArgumentException ex)
        {
            error = $"正規表現として読めません: {ex.Message}";
            return null;
        }
    }
}
