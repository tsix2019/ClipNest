using System.Text;
using System.Text.RegularExpressions;

namespace ClipNest.Core.Ai;

[Flags]
public enum InlineStyle
{
    None = 0,
    Bold = 1,
    Italic = 2,
    Code = 4,
    Link = 8,
    Strike = 16,
}

/// <summary>A run of text with one style; <see cref="Url"/> is set for links.</summary>
public sealed record MdInline(string Text, InlineStyle Style, string? Url = null);

public enum MdBlockKind
{
    Paragraph,
    Heading,
    Bullet,
    Numbered,
    Quote,
    Code,
    Rule,
}

/// <param name="Level">Heading level (1–6) or list nesting depth (0 = top).</param>
/// <param name="Number">The item number of a numbered list.</param>
/// <param name="Code">The text of a code block.</param>
/// <param name="Language">The language tag of a code block.</param>
public sealed record MdBlock(MdBlockKind Kind, IReadOnlyList<MdInline> Inlines, int Level = 0, int Number = 0, string Code = "", string Language = "");

/// <summary>
/// A small Markdown reader for chat answers: headings, paragraphs, bullet and numbered lists (nested by indent),
/// quotes, fenced code, rules; inline bold, italic, strike, code and links. Unknown syntax stays as text.
/// </summary>
public static partial class Markdown
{
    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"^(\s*)[-*+]\s+(.*)$")]
    private static partial Regex BulletLine();

    [GeneratedRegex(@"^(\s*)(\d{1,9})[.)]\s+(.*)$")]
    private static partial Regex NumberedLine();

    [GeneratedRegex(@"^\s{0,3}([-*_])(\s*\1){2,}\s*$")]
    private static partial Regex RuleLine();

    public static List<MdBlock> Parse(string text)
    {
        var blocks = new List<MdBlock>();
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var paragraph = new StringBuilder();

        void FlushParagraph()
        {
            if (paragraph.Length == 0) return;
            blocks.Add(new MdBlock(MdBlockKind.Paragraph, ParseInlines(paragraph.ToString())));
            paragraph.Clear();
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.TrimStart();

            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                FlushParagraph();
                var fence = trimmed[..3];
                var language = trimmed[3..].Trim();
                var code = new StringBuilder();
                for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith(fence, StringComparison.Ordinal); i++)
                {
                    if (code.Length > 0) code.Append('\n');
                    code.Append(lines[i]);
                }
                blocks.Add(new MdBlock(MdBlockKind.Code, [], Code: code.ToString(), Language: language));
                continue;
            }
            if (trimmed.Length == 0)
            {
                FlushParagraph();
                continue;
            }
            if (RuleLine().IsMatch(line))
            {
                FlushParagraph();
                blocks.Add(new MdBlock(MdBlockKind.Rule, []));
                continue;
            }
            if (HeadingLine().Match(trimmed) is { Success: true } h)
            {
                FlushParagraph();
                blocks.Add(new MdBlock(MdBlockKind.Heading, ParseInlines(h.Groups[2].Value.TrimEnd('#', ' ')), h.Groups[1].Length));
                continue;
            }
            if (BulletLine().Match(line) is { Success: true } b)
            {
                FlushParagraph();
                blocks.Add(new MdBlock(MdBlockKind.Bullet, ParseInlines(b.Groups[2].Value), Depth(b.Groups[1].Value)));
                continue;
            }
            if (NumberedLine().Match(line) is { Success: true } n)
            {
                FlushParagraph();
                blocks.Add(new MdBlock(MdBlockKind.Numbered, ParseInlines(n.Groups[3].Value), Depth(n.Groups[1].Value),
                    int.Parse(n.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)));
                continue;
            }
            if (trimmed.StartsWith('>'))
            {
                FlushParagraph();
                blocks.Add(new MdBlock(MdBlockKind.Quote, ParseInlines(trimmed.TrimStart('>').TrimStart())));
                continue;
            }
            // A paragraph continues over single line breaks (kept as line breaks: chat answers use them on purpose).
            if (paragraph.Length > 0) paragraph.Append('\n');
            paragraph.Append(trimmed);
        }
        FlushParagraph();
        return blocks;
    }

    private static int Depth(string indent)
    {
        var spaces = indent.Sum(c => c == '\t' ? 4 : 1);
        return Math.Min(spaces / 2, 4);
    }

    /// <summary>Inline markup: **bold**, __bold__, *italic*, _italic_, ~~strike~~, `code`, [text](url).</summary>
    public static List<MdInline> ParseInlines(string text)
    {
        var result = new List<MdInline>();
        Parse(text, InlineStyle.None, result);
        return Merge(result);
    }

    private static void Parse(string s, InlineStyle style, List<MdInline> output)
    {
        var plain = new StringBuilder();
        void Flush()
        {
            if (plain.Length == 0) return;
            output.Add(new MdInline(plain.ToString(), style));
            plain.Clear();
        }

        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (c == '\\' && i + 1 < s.Length && "\\`*_~[]()#".Contains(s[i + 1]))
            {
                plain.Append(s[i + 1]);
                i += 2;
                continue;
            }
            if (c == '`')
            {
                var end = s.IndexOf('`', i + 1);
                if (end > i + 1)
                {
                    Flush();
                    output.Add(new MdInline(s[(i + 1)..end], style | InlineStyle.Code));
                    i = end + 1;
                    continue;
                }
            }
            if (c == '[')
            {
                var close = s.IndexOf("](", i + 1, StringComparison.Ordinal);
                var paren = close < 0 ? -1 : s.IndexOf(')', close + 2);
                if (close > i && paren > close)
                {
                    Flush();
                    var url = s[(close + 2)..paren].Trim();
                    var label = new List<MdInline>();
                    Parse(s[(i + 1)..close], style | InlineStyle.Link, label);
                    output.AddRange(label.Select(l => l with { Url = url }));
                    i = paren + 1;
                    continue;
                }
            }
            if (TryDelimited(s, i, "**", out var inner, out var next) || TryDelimited(s, i, "__", out inner, out next))
            {
                Flush();
                Parse(inner, style | InlineStyle.Bold, output);
                i = next;
                continue;
            }
            if (TryDelimited(s, i, "~~", out inner, out next))
            {
                Flush();
                Parse(inner, style | InlineStyle.Strike, output);
                i = next;
                continue;
            }
            if ((c == '*' || (c == '_' && (i == 0 || !char.IsLetterOrDigit(s[i - 1])))) && TryDelimited(s, i, c.ToString(), out inner, out next))
            {
                Flush();
                Parse(inner, style | InlineStyle.Italic, output);
                i = next;
                continue;
            }
            plain.Append(c);
            i++;
        }
        Flush();
    }

    /// <summary>Text between <paramref name="marker"/> at <paramref name="i"/> and its closing marker on the same line.</summary>
    private static bool TryDelimited(string s, int i, string marker, out string inner, out int next)
    {
        inner = "";
        next = i;
        if (string.CompareOrdinal(s, i, marker, 0, marker.Length) != 0) return false;
        var start = i + marker.Length;
        if (start >= s.Length || char.IsWhiteSpace(s[start])) return false;
        var end = s.IndexOf(marker, start, StringComparison.Ordinal);
        if (end <= start || char.IsWhiteSpace(s[end - 1])) return false;
        var newline = s.IndexOf('\n', start);
        if (newline >= 0 && newline < end) return false;
        inner = s[start..end];
        next = end + marker.Length;
        return true;
    }

    private static List<MdInline> Merge(List<MdInline> runs)
    {
        var merged = new List<MdInline>();
        foreach (var r in runs)
        {
            if (r.Text.Length == 0) continue;
            if (merged.Count > 0 && merged[^1].Style == r.Style && merged[^1].Url == r.Url)
                merged[^1] = merged[^1] with { Text = merged[^1].Text + r.Text };
            else
                merged.Add(r);
        }
        return merged;
    }

    /// <summary>The text without markup (copying an answer as plain text).</summary>
    public static string PlainText(IEnumerable<MdInline> inlines) => string.Concat(inlines.Select(i => i.Text));
}
