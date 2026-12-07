using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClipNest.Core.Capture;

namespace ClipNest.Core.Ai;

/// <summary>A paragraph of OCR lines that is translated as one piece.</summary>
public sealed record OcrParagraph(IReadOnlyList<OcrLine> Lines)
{
    public RectI Box => Lines.Aggregate(default(RectI), (r, l) => r.Union(l.Box));

    /// <summary>The paragraph as one string (CJK lines joined without spaces, others with one).</summary>
    public string Text
    {
        get
        {
            var sb = new StringBuilder();
            foreach (var line in Lines)
            {
                var t = line.Text;
                if (sb.Length > 0 && t.Length > 0 && !(OcrText.IsCjk(sb[^1]) && OcrText.IsCjk(t[0]))) sb.Append(' ');
                sb.Append(t);
            }
            return sb.ToString();
        }
    }
}

/// <summary>Screenshot translation: grouping lines into paragraphs, the prompt, and reading the reply.</summary>
public static partial class Translation
{
    /// <summary>
    /// Groups lines into paragraphs: a line joins the previous one when it starts close below it (gap under one line
    /// height), they overlap horizontally, and their heights are similar (same font size).
    /// </summary>
    public static List<OcrParagraph> Group(IReadOnlyList<OcrLine> lines)
    {
        var blocks = new List<List<OcrLine>>();
        foreach (var line in lines.OrderBy(l => l.Box.Y).ThenBy(l => l.Box.X))
        {
            var box = line.Box;
            List<OcrLine>? target = null;
            foreach (var block in blocks)
            {
                var last = block[^1].Box;
                var gap = box.Y - last.Bottom;
                var similarHeight = Math.Abs(box.Height - last.Height) <= Math.Max(3, last.Height / 3);
                var overlaps = box.X < last.Right && last.X < box.Right;
                var alignedLeft = Math.Abs(box.X - last.X) <= Math.Max(8, last.Height);
                if (gap >= -last.Height / 2 && gap <= last.Height * 0.9 && similarHeight && (alignedLeft || overlaps))
                {
                    target = block;
                    break;
                }
            }
            if (target is null) blocks.Add([line]);
            else target.Add(line);
        }
        return blocks.Select(b => new OcrParagraph(b)).ToList();
    }

    /// <summary>"auto" picks English for mostly-CJK text and Simplified Chinese otherwise.</summary>
    public static string TargetLanguage(string setting, string sample)
    {
        if (!string.Equals(setting, "auto", StringComparison.OrdinalIgnoreCase) && setting.Length > 0) return setting;
        var letters = sample.Count(char.IsLetter);
        var cjk = sample.Count(OcrText.IsCjk);
        return letters > 0 && cjk * 2 >= letters ? "English" : "Simplified Chinese";
    }

    public static IReadOnlyList<ChatMessage> Prompt(IReadOnlyList<string> paragraphs, string targetLanguage)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < paragraphs.Count; i++) sb.Append(i + 1).Append(". ").AppendLine(paragraphs[i].Replace('\n', ' '));
        return
        [
            ChatMessage.System(
                "You translate text recognized from a screenshot. Translate every numbered item into " + targetLanguage +
                ". Keep names, numbers, code and URLs unchanged. Reply with only a JSON array of strings, one per item, " +
                "in the same order, with no explanation and no code fence."),
            ChatMessage.User(sb.ToString()),
        ];
    }

    [GeneratedRegex(@"^\s*(\d+)[.)、:：]\s*(.*)$", RegexOptions.Multiline)]
    private static partial Regex NumberedLine();

    /// <summary>
    /// Reads the model's reply: a JSON array of strings (optionally inside a code fence), or as a fallback
    /// numbered lines. Returns null when it does not have <paramref name="count"/> items.
    /// </summary>
    public static string[]? ParseReply(string reply, int count)
    {
        var text = reply.Trim();
        var fence = text.IndexOf("```", StringComparison.Ordinal);
        if (fence >= 0)
        {
            var start = text.IndexOf('\n', fence);
            var end = text.LastIndexOf("```", StringComparison.Ordinal);
            if (start > 0 && end > start) text = text[(start + 1)..end].Trim();
        }
        var open = text.IndexOf('[');
        var close = text.LastIndexOf(']');
        if (open >= 0 && close > open)
        {
            try
            {
                using var doc = JsonDocument.Parse(text[open..(close + 1)]);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    var items = doc.RootElement.EnumerateArray()
                        .Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : e.ToString())
                        .ToArray();
                    if (items.Length == count) return items;
                }
            }
            catch (JsonException)
            {
            }
        }
        var numbered = new string?[count];
        var found = 0;
        foreach (Match m in NumberedLine().Matches(reply))
        {
            var n = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (n < 1 || n > count || numbered[n - 1] is not null) continue;
            numbered[n - 1] = m.Groups[2].Value.Trim();
            found++;
        }
        return found == count ? numbered.Select(x => x!).ToArray() : null;
    }

    /// <summary>
    /// The background color around a box: the median of the pixels on a ring just outside it (text sits on a mostly
    /// flat background, and the median ignores the odd glyph that touches the ring).
    /// </summary>
    public static (byte R, byte G, byte B) Background(ReadOnlySpan<byte> bgra, int width, int height, RectI box)
    {
        var ring = box.Inflate(2).Intersect(new RectI(0, 0, width, height));
        var rs = new List<byte>();
        var gs = new List<byte>();
        var bs = new List<byte>();
        for (var y = ring.Y; y < ring.Bottom; y++)
        {
            var edgeRow = y == ring.Y || y == ring.Bottom - 1;
            for (var x = ring.X; x < ring.Right; x++)
            {
                if (!edgeRow && x != ring.X && x != ring.Right - 1) continue;
                var i = (y * width + x) * 4;
                bs.Add(bgra[i]);
                gs.Add(bgra[i + 1]);
                rs.Add(bgra[i + 2]);
            }
        }
        if (rs.Count == 0) return (255, 255, 255);
        static byte Median(List<byte> v)
        {
            v.Sort();
            return v[v.Count / 2];
        }
        return (Median(rs), Median(gs), Median(bs));
    }
}
