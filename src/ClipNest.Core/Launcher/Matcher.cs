namespace ClipNest.Core.Launcher;

/// <summary>A name prepared once for repeated matching: lower-case form, word starts and pinyin readings.</summary>
public sealed class MatchTarget
{
    /// <summary>Only the first characters take part in matching (file names can be long).</summary>
    public const int MaxLength = 256;

    public MatchTarget(string text)
    {
        Text = text;
        var n = Math.Min(text.Length, MaxLength);
        Lower = new char[n];
        WordStart = new bool[n];
        Readings = new string[]?[n];
        for (var i = 0; i < n; i++)
        {
            var c = text[i];
            Lower[i] = char.ToLowerInvariant(c);
            Readings[i] = Pinyin.Readings(c);
            WordStart[i] = i == 0 || IsWordStart(text[i - 1], c);
        }
    }

    public string Text { get; }
    internal char[] Lower { get; }
    internal bool[] WordStart { get; }
    internal string[]?[] Readings { get; }

    private static bool IsWordStart(char prev, char c)
    {
        if (Pinyin.IsHan(c)) return true;
        if (!char.IsLetterOrDigit(c)) return false;
        if (!char.IsLetterOrDigit(prev) || Pinyin.IsHan(prev)) return true;
        if (char.IsUpper(c) && char.IsLower(prev)) return true;
        return char.IsDigit(c) != char.IsDigit(prev);
    }
}

/// <param name="Score">Higher is better; only comparable between results of the same query.</param>
/// <param name="Positions">Matched character indexes in <see cref="MatchTarget.Text"/>, ascending (for highlighting).</param>
public sealed record MatchResult(double Score, int[] Positions);

public static class Matcher
{
    private const double Neg = double.NegativeInfinity;
    private const int MaxTermLength = 64;

    /// <summary>All space-separated terms must match, in any order. Null when one does not.</summary>
    public static MatchResult? Match(string query, MatchTarget target)
    {
        var terms = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0) return new MatchResult(0, []);

        double total = 0;
        var positions = new SortedSet<int>();
        foreach (var term in terms)
        {
            if (MatchTerm(term, target) is not { } r) return null;
            total += r.Score;
            positions.UnionWith(r.Positions);
        }

        var whole = string.Join(' ', terms);
        var lower = new string(target.Lower);
        if (lower == whole) total += 100;
        else if (lower.StartsWith(whole, StringComparison.Ordinal)) total += 50;
        return new MatchResult(total, [.. positions]);
    }

    /// <summary>
    /// Best alignment of one term against the target by dynamic programming over
    /// (characters seen, query characters used, previous character matched).
    /// </summary>
    private static (double Score, List<int> Positions)? MatchTerm(string term, MatchTarget t)
    {
        var n = t.Lower.Length;
        var m = term.Length;
        if (m > MaxTermLength || n == 0) return null;

        var size = (n + 1) * (m + 1) * 2;
        var score = new double[size];
        Array.Fill(score, Neg);
        var from = new int[size];
        var took = new bool[size];
        int Idx(int i, int j, int c) => ((i * (m + 1)) + j) * 2 + c;

        void Relax(int to, double value, int prev, bool matched)
        {
            if (value <= score[to]) return;
            score[to] = value;
            from[to] = prev;
            took[to] = matched;
        }

        score[Idx(0, 0, 0)] = 0;
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= m; j++)
            {
                for (var c = 0; c < 2; c++)
                {
                    var at = Idx(i, j, c);
                    var v = score[at];
                    if (double.IsNegativeInfinity(v)) continue;

                    var skipCost = j == 0 ? 0.05 : j < m ? 1 : 0;
                    Relax(Idx(i + 1, j, 0), v - skipCost, at, false);
                    if (j == m) continue;

                    var bonus = (i == 0 ? 8 : 0) + (t.WordStart[i] ? 6 : 0) + (c == 1 ? 5 : 0);
                    if (t.Lower[i] == term[j]) Relax(Idx(i + 1, j + 1, 1), v + 1 + bonus, at, true);

                    if (t.Readings[i] is not { } readings) continue;
                    foreach (var r in readings)
                    {
                        var k = 0;
                        while (k < r.Length && j + k < m && r[k] == term[j + k]) k++;
                        for (var len = 1; len <= k; len++)
                            Relax(Idx(i + 1, j + len, 1), v + len + bonus + (len == r.Length ? 1 : 0), at, true);
                    }
                }
            }
        }

        var end0 = Idx(n, m, 0);
        var end1 = Idx(n, m, 1);
        var end = score[end1] >= score[end0] ? end1 : end0;
        if (double.IsNegativeInfinity(score[end])) return null;

        var positions = new List<int>(m);
        var start = Idx(0, 0, 0);
        for (var s = end; s != start; s = from[s])
        {
            if (took[s]) positions.Add(s / ((m + 1) * 2) - 1);
        }
        positions.Reverse();
        return (score[end], positions);
    }
}
