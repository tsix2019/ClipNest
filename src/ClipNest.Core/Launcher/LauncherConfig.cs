namespace ClipNest.Core.Launcher;

/// <summary>A web search reachable as "<keyword> <query>". <see cref="Url"/> contains "{q}".</summary>
public sealed class WebSearchEngine
{
    public string Keyword { get; set; } = "";
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValid => Keyword.Trim().Length > 0 && !Keyword.Contains(' ') && Url.Contains("{q}", StringComparison.Ordinal)
        && Uri.TryCreate(Url.Replace("{q}", "x", StringComparison.Ordinal), UriKind.Absolute, out var u) && u.Scheme is "http" or "https";

    public string BuildUrl(string query) => Url.Replace("{q}", Uri.EscapeDataString(query.Trim()), StringComparison.Ordinal);

    public static List<WebSearchEngine> Defaults() =>
    [
        new() { Keyword = "g", Name = "Google", Url = "https://www.google.com/search?q={q}" },
        new() { Keyword = "bd", Name = "百度", Url = "https://www.baidu.com/s?wd={q}" },
        new() { Keyword = "bing", Name = "Bing", Url = "https://www.bing.com/search?q={q}" },
        new() { Keyword = "gh", Name = "GitHub", Url = "https://github.com/search?q={q}" },
        new() { Keyword = "wiki", Name = "Wikipedia", Url = "https://www.wikipedia.org/search-redirect.php?search={q}" },
    ];
}

/// <summary>A user-defined launcher command: runs <see cref="Program"/> with expanded <see cref="Arguments"/>.</summary>
public sealed class CustomCommand
{
    public string Name { get; set; } = "";
    public string Program { get; set; } = "";

    /// <summary>May contain {query} (text typed after the command name) and {clipboard} (current clipboard text).</summary>
    public string Arguments { get; set; } = "";

    /// <summary>Optional global hotkey ("" = none).</summary>
    public string Hotkey { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValid => Name.Trim().Length > 0 && Program.Trim().Length > 0;

    public string ExpandArguments(string query, string clipboard)
    {
        // Single pass so substituted text is never expanded again.
        var sb = new System.Text.StringBuilder(Arguments.Length + query.Length + clipboard.Length);
        var i = 0;
        while (i < Arguments.Length)
        {
            if (string.CompareOrdinal(Arguments, i, "{query}", 0, 7) == 0) { sb.Append(query); i += 7; }
            else if (string.CompareOrdinal(Arguments, i, "{clipboard}", 0, 11) == 0) { sb.Append(clipboard); i += 11; }
            else sb.Append(Arguments[i++]);
        }
        return sb.ToString();
    }
}
