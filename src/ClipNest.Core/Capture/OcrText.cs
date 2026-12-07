using System.Text;
using System.Text.RegularExpressions;

namespace ClipNest.Core.Capture;

/// <summary>A recognized word and where it is in the image (pixels).</summary>
public sealed record OcrWord(string Text, RectI Box);

/// <summary>A recognized line: its words in reading order.</summary>
public sealed record OcrLine(IReadOnlyList<OcrWord> Words)
{
    public RectI Box => Words.Aggregate(default(RectI), (r, w) => r.Union(w.Box));

    public string Text => OcrText.Join(Words.Select(w => w.Text));
}

/// <summary>Turning OCR words back into text, selecting ranges of them, and finding text that should be hidden.</summary>
public static partial class OcrText
{
    public static bool IsCjk(char c) =>
        c is >= '぀' and <= 'ヿ' or >= '㐀' and <= '鿿' or >= '豈' and <= '﫿'
            or >= '가' and <= '힯' or >= '＀' and <= '￯' or >= '　' and <= '〿';

    /// <summary>Joins words with spaces, except between two CJK characters (the OCR engine splits those).</summary>
    public static string Join(IEnumerable<string> words)
    {
        var sb = new StringBuilder();
        foreach (var w in words)
        {
            if (w.Length == 0) continue;
            if (sb.Length > 0 && !(IsCjk(sb[^1]) && IsCjk(w[0]))) sb.Append(' ');
            sb.Append(w);
        }
        return sb.ToString();
    }

    /// <summary>All lines as text, one per line.</summary>
    public static string Join(IReadOnlyList<OcrLine> lines) => string.Join('\n', lines.Select(l => l.Text));

    /// <summary>A word position: line index and word index.</summary>
    public readonly record struct WordRef(int Line, int Word) : IComparable<WordRef>
    {
        public int CompareTo(WordRef other) => Line != other.Line ? Line.CompareTo(other.Line) : Word.CompareTo(other.Word);
    }

    /// <summary>The word at <paramref name="p"/>, or the nearest word on the line under it.</summary>
    public static WordRef? WordAt(IReadOnlyList<OcrLine> lines, PointI p, int slack = 4)
    {
        for (var li = 0; li < lines.Count; li++)
        {
            var line = lines[li];
            var box = line.Box.Inflate(slack);
            if (!box.Contains(p)) continue;
            var best = -1;
            var bestDistance = double.MaxValue;
            for (var wi = 0; wi < line.Words.Count; wi++)
            {
                var b = line.Words[wi].Box;
                if (b.Inflate(slack).Contains(p)) return new WordRef(li, wi);
                var d = Math.Abs(p.X - b.Center.X);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = wi;
                }
            }
            if (best >= 0) return new WordRef(li, best);
        }
        return null;
    }

    /// <summary>Words from <paramref name="a"/> to <paramref name="b"/> (either order), inclusive.</summary>
    public static IEnumerable<(WordRef Ref, OcrWord Word)> Range(IReadOnlyList<OcrLine> lines, WordRef a, WordRef b)
    {
        var (from, to) = a.CompareTo(b) <= 0 ? (a, b) : (b, a);
        for (var li = from.Line; li <= to.Line && li < lines.Count; li++)
        {
            var words = lines[li].Words;
            var first = li == from.Line ? from.Word : 0;
            var last = li == to.Line ? to.Word : words.Count - 1;
            for (var wi = first; wi <= last && wi < words.Count; wi++) yield return (new WordRef(li, wi), words[wi]);
        }
    }

    /// <summary>The text of a word range, lines separated by newlines.</summary>
    public static string RangeText(IReadOnlyList<OcrLine> lines, WordRef a, WordRef b) =>
        string.Join('\n', Range(lines, a, b).GroupBy(x => x.Ref.Line).Select(g => Join(g.Select(x => x.Word.Text))));

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+")]
    private static partial Regex Email();

    // Phone numbers: mainland mobile, or international / grouped digits (at least 8 digits in total).
    [GeneratedRegex(@"(?<![\d])(\+?\d[\d \-]{6,}\d)(?![\d])")]
    private static partial Regex Phone();

    // Chinese resident ID (18 characters) and bank card numbers (16–19 digits).
    [GeneratedRegex(@"(?<![\dA-Za-z])(\d{17}[\dXx]|\d{16,19})(?![\dA-Za-z])")]
    private static partial Regex IdOrCard();

    /// <summary>
    /// Boxes of words that look private: emails, phone numbers, ID and card numbers, and credentials (keys, tokens).
    /// A match spanning several words covers all of them.
    /// </summary>
    public static List<RectI> FindSensitive(IReadOnlyList<OcrLine> lines, Func<string, bool>? looksSecret = null)
    {
        var result = new List<RectI>();
        foreach (var line in lines)
        {
            // Line text with a map from each character to its word.
            var sb = new StringBuilder();
            var owner = new List<int>();
            for (var wi = 0; wi < line.Words.Count; wi++)
            {
                var w = line.Words[wi].Text;
                if (w.Length == 0) continue;
                if (sb.Length > 0 && !(IsCjk(sb[^1]) && IsCjk(w[0])))
                {
                    sb.Append(' ');
                    owner.Add(-1);
                }
                sb.Append(w);
                for (var i = 0; i < w.Length; i++) owner.Add(wi);
            }
            var text = sb.ToString();
            var hit = new HashSet<int>();
            foreach (var (regex, minDigits) in new[] { (Email(), 0), (Phone(), 8), (IdOrCard(), 0) })
            {
                foreach (Match m in regex.Matches(text))
                {
                    if (m.Value.Count(char.IsDigit) < minDigits) continue;
                    for (var i = m.Index; i < m.Index + m.Length; i++)
                    {
                        if (owner[i] >= 0) hit.Add(owner[i]);
                    }
                }
            }
            if (looksSecret is not null)
            {
                for (var wi = 0; wi < line.Words.Count; wi++)
                {
                    if (line.Words[wi].Text.Length >= 16 && looksSecret(line.Words[wi].Text)) hit.Add(wi);
                }
            }
            // Neighbouring hit words become one box.
            RectI current = default;
            var last = -2;
            foreach (var wi in hit.Order())
            {
                if (wi != last + 1 && !current.IsEmpty)
                {
                    result.Add(current);
                    current = default;
                }
                current = current.Union(line.Words[wi].Box);
                last = wi;
            }
            if (!current.IsEmpty) result.Add(current);
        }
        return result;
    }
}
