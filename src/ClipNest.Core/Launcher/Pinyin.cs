using System.Text;

namespace ClipNest.Core.Launcher;

/// <summary>Mandarin readings of CJK characters (Unihan kMandarin), for pinyin and initials matching.</summary>
public static class Pinyin
{
    private static readonly Lazy<Dictionary<char, string[]>> Table = new(Load);

    public static bool IsHan(char c) => c is >= '一' and <= '鿿';

    /// <summary>Readings without tones, most common first; null for non-Han characters.</summary>
    public static string[]? Readings(char c) =>
        IsHan(c) && Table.Value.TryGetValue(c, out var r) ? r : null;

    /// <summary>
    /// "微信 Setup.exe" → "微信 setup.exe wx setup.exe weixin setup.exe": the lower-case name, then the name with
    /// every Han character replaced by its first reading's initial, then by its full first reading. Names without
    /// Han characters are returned lower-cased once.
    /// </summary>
    public static string SearchKey(string name)
    {
        var lower = name.ToLowerInvariant();
        if (!lower.Any(IsHan)) return lower;
        var initials = new StringBuilder(lower.Length);
        var full = new StringBuilder(lower.Length * 3);
        foreach (var c in lower)
        {
            if (Readings(c) is { Length: > 0 } r)
            {
                initials.Append(r[0][0]);
                full.Append(r[0]);
            }
            else
            {
                initials.Append(c);
                full.Append(c);
            }
        }
        return $"{lower} {initials} {full}";
    }

    private static Dictionary<char, string[]> Load()
    {
        var lists = new Dictionary<char, List<string>>(21000);
        using var stream = typeof(Pinyin).Assembly.GetManifestResourceStream("ClipNest.Core.Launcher.pinyin.txt")
            ?? throw new InvalidOperationException("pinyin.txt resource missing");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        // "[primary]" comes first, so each character's most common reading is added before its other readings.
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] is '#' or '[') continue;
            var tab = line.IndexOf('\t');
            if (tab <= 0) continue;
            var syllable = line[..tab];
            for (var i = tab + 1; i < line.Length; i++)
            {
                var c = line[i];
                if (!lists.TryGetValue(c, out var list)) lists[c] = list = new List<string>(1);
                if (!list.Contains(syllable)) list.Add(syllable);
            }
        }
        var table = new Dictionary<char, string[]>(lists.Count);
        foreach (var (c, list) in lists) table[c] = [.. list];
        return table;
    }
}
