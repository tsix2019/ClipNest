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

    public string ExpandArguments(string query, string clipboard) => Substitute(Arguments, query, clipboard);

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
    /// Builds what to launch. Inserted {query}/{clipboard} text can never add arguments or shell syntax:
    /// web addresses become ONE url with the text URL-encoded (placeholders may sit in the path or the query);
    /// otherwise the argument template is split into argv tokens first, the text is substituted into the token
    /// values, and every token is re-quoted, so the text always stays inside its own argument.
    /// Returns false (refuses) for cmd.exe / batch targets when the text holds cmd metacharacters or line breaks.
    /// </summary>
    public bool TryBuildLaunch(string query, string clipboard, out string target, out string? arguments)
    {
        target = Program;
        arguments = null;
        if (IsUrlTarget)
        {
            target = Substitute(Program.Trim() + Arguments, Uri.EscapeDataString(query), Uri.EscapeDataString(clipboard));
            return true;
        }
        if (IsCmdTarget && (HasCmdMeta(query) || HasCmdMeta(clipboard))) return false;
        var parts = new List<string>();
        foreach (var token in CommandLine.Split(Arguments))
        {
            if ((token == "{query}" && query.Length == 0) || (token == "{clipboard}" && clipboard.Length == 0)) continue;
            parts.Add(CommandLine.Quote(Substitute(token, query, clipboard)));
        }
        arguments = string.Join(' ', parts);
        return true;
    }

    private static string Substitute(string template, string query, string clipboard)
    {
        // Single pass so substituted text is never expanded again.
        var sb = new System.Text.StringBuilder(template.Length + query.Length + clipboard.Length);
        var i = 0;
        while (i < template.Length)
        {
            if (string.CompareOrdinal(template, i, "{query}", 0, 7) == 0) { sb.Append(query); i += 7; }
            else if (string.CompareOrdinal(template, i, "{clipboard}", 0, 11) == 0) { sb.Append(clipboard); i += 11; }
            else sb.Append(template[i++]);
        }
        return sb.ToString();
    }

    private static bool HasCmdMeta(string text) => text.AsSpan().IndexOfAny("&|<>^%!\"()\r\n\0") >= 0;
}

/// <summary>Windows command line rules (CommandLineToArgvW / the C runtime) for splitting and quoting arguments.</summary>
public static class CommandLine
{
    /// <summary>Splits arguments (without a program name) the way CommandLineToArgvW does.</summary>
    public static List<string> Split(string text)
    {
        var list = new List<string>();
        var sb = new System.Text.StringBuilder();
        var inQuotes = false;
        var started = false; // an empty "" is still an argument
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\\')
            {
                var n = 0;
                while (i < text.Length && text[i] == '\\') { n++; i++; }
                started = true;
                if (i < text.Length && text[i] == '"')
                {
                    sb.Append('\\', n / 2);
                    if (n % 2 == 1) { sb.Append('"'); i++; } // an odd run escapes the quote
                }
                else sb.Append('\\', n);
            }
            else if (c == '"')
            {
                started = true;
                if (inQuotes && i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i += 2; } // "" inside quotes
                else { inQuotes = !inQuotes; i++; }
            }
            else if (!inQuotes && (c == ' ' || c == '\t'))
            {
                if (started) { list.Add(sb.ToString()); sb.Clear(); started = false; }
                i++;
            }
            else
            {
                started = true;
                sb.Append(c);
                i++;
            }
        }
        if (started) list.Add(sb.ToString());
        return list;
    }

    /// <summary>One argument as command-line text: quoted when empty or holding white space or quotes (like .NET's PasteArguments).</summary>
    public static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.AsSpan().IndexOfAny(" \t\n\v\"") < 0) return argument;
        var sb = new System.Text.StringBuilder(argument.Length + 2).Append('"');
        var backslashes = 0;
        foreach (var c in argument)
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
        return sb.Append('\\', backslashes * 2).Append('"').ToString();
    }

    public static string Join(IEnumerable<string> arguments) => string.Join(' ', arguments.Select(Quote));
}
