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

    /// <summary>A web address as the program: inserted text is URL-encoded instead of quoted.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsUrlTarget => Program.TrimStart().StartsWith("http://", StringComparison.OrdinalIgnoreCase)
        || Program.TrimStart().StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>cmd.exe and batch files re-parse their command line, so quoting alone cannot make text safe there.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsCmdTarget
    {
        get
        {
            var name = Path.GetFileName(Program.Trim().Trim('"'));
            return name.Equals("cmd", StringComparison.OrdinalIgnoreCase) || name.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Expands the arguments for launching: inserted {query}/{clipboard} text can never add arguments or shell syntax.
    /// Web addresses get the text URL-encoded; otherwise it becomes exactly one argument (quoted per CommandLineToArgvW,
    /// or escaped in place when the template already put the placeholder inside double quotes).
    /// Returns false (refuses) for cmd.exe / batch targets when the text holds cmd metacharacters or line breaks.
    /// </summary>
    public bool TryExpandForLaunch(string query, string clipboard, out string arguments)
    {
        arguments = "";
        var url = IsUrlTarget;
        if (IsCmdTarget && (HasCmdMeta(query) || HasCmdMeta(clipboard))) return false;
        var sb = new System.Text.StringBuilder(Arguments.Length + query.Length + clipboard.Length + 8);
        var inQuotes = false;
        var backslashes = 0; // consecutive template backslashes just before the current char
        var i = 0;
        while (i < Arguments.Length)
        {
            string? value = null;
            var length = 0;
            if (string.CompareOrdinal(Arguments, i, "{query}", 0, 7) == 0) { value = query; length = 7; }
            else if (string.CompareOrdinal(Arguments, i, "{clipboard}", 0, 11) == 0) { value = clipboard; length = 11; }
            if (value is null)
            {
                var c = Arguments[i++];
                if (c == '"' && backslashes % 2 == 0) inQuotes = !inQuotes;
                backslashes = c == '\\' ? backslashes + 1 : 0;
                sb.Append(c);
                continue;
            }
            i += length;
            backslashes = 0;
            if (url) sb.Append(Uri.EscapeDataString(value));
            else if (inQuotes) AppendEscaped(sb, value, i < Arguments.Length && Arguments[i] == '"');
            else
            {
                sb.Append('"');
                AppendEscaped(sb, value, closingQuoteFollows: true);
                sb.Append('"');
            }
        }
        arguments = sb.ToString();
        return true;
    }

    private static bool HasCmdMeta(string text) => text.AsSpan().IndexOfAny("&|<>^%!\"()\r\n\0") >= 0;

    private static void AppendEscaped(System.Text.StringBuilder sb, string value, bool closingQuoteFollows)
    {
        var backslashes = 0;
        foreach (var c in value)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }
            sb.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
            backslashes = 0;
            sb.Append(c);
        }
        sb.Append('\\', closingQuoteFollows ? backslashes * 2 : backslashes);
    }
}
