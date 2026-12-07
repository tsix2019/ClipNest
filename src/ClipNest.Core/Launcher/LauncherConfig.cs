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
public enum LaunchRefusal { None, UnsafeText, ProgramNotFound, TooLongOrNul }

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

    /// <summary>The longest command line / URL we hand to the system (CreateProcess limit is 32,767 characters).</summary>
    public const int MaxCommandLength = 32000;

    /// <summary>
    /// Builds what to launch. Inserted {query}/{clipboard} text can never add arguments or shell syntax:
    /// web addresses become ONE url with the text URL-encoded (placeholders may sit in the path or the query);
    /// otherwise the argument template is split into argv tokens first, the text is substituted into the token
    /// values, and every token is re-quoted, so the text always stays inside its own argument.
    /// Returns false (refuses) when the text holds NUL, when the result is longer than <see cref="MaxCommandLength"/>, or
    /// when the text holds cmd metacharacters / line breaks and the program does not resolve to a plain .exe or .com
    /// (cmd.exe, batch files, scripts and anything unresolvable re-parse their command line).
    /// </summary>
    /// <param name="resolveProgram">Resolves the program the way ShellExecute would (full path, or null when not found).</param>
    public bool TryBuildLaunch(string query, string clipboard, Func<string, string?>? resolveProgram, out string target, out string? arguments) =>
        TryBuildLaunch(query, clipboard, resolveProgram, out target, out arguments, out _);

    /// <param name="refusal">Why nothing can be run when this returns false.</param>
    public bool TryBuildLaunch(string query, string clipboard, Func<string, string?>? resolveProgram, out string target, out string? arguments, out LaunchRefusal refusal)
    {
        target = Program;
        arguments = null;
        refusal = LaunchRefusal.None;
        if (IsUrlTarget)
        {
            target = Substitute(Program.Trim() + Arguments, Uri.EscapeDataString(query), Uri.EscapeDataString(clipboard));
            if (target.Length <= MaxCommandLength) return true;
            refusal = LaunchRefusal.TooLongOrNul;
            return false;
        }
        if (query.Contains('\0') || clipboard.Contains('\0')) // would cut the command line short
        {
            refusal = LaunchRefusal.TooLongOrNul;
            return false;
        }
        if (HasCmdMeta(query) || HasCmdMeta(clipboard))
        {
            var resolved = resolveProgram?.Invoke(Program.Trim().Trim('"'));
            if (string.IsNullOrEmpty(resolved))
            {
                refusal = LaunchRefusal.ProgramNotFound;
                return false;
            }
            if (!IsPlainExecutable(resolveProgram))
            {
                refusal = LaunchRefusal.UnsafeText;
                return false;
            }
        }
        var parts = new List<string>();
        foreach (var (token, quoted) in CommandLine.SplitTokens(Arguments))
        {
            // An unquoted lone placeholder with no value vanishes; a quoted one stays as "" so flags keep their values.
            if (!quoted && ((token == "{query}" && query.Length == 0) || (token == "{clipboard}" && clipboard.Length == 0))) continue;
            parts.Add(CommandLine.Quote(Substitute(token, query, clipboard)));
        }
        arguments = string.Join(' ', parts);
        if (Program.Length + arguments.Length <= MaxCommandLength) return true;
        refusal = LaunchRefusal.TooLongOrNul;
        return false;
    }

    private bool IsPlainExecutable(Func<string, string?>? resolveProgram)
    {
        if (resolveProgram?.Invoke(Program.Trim().Trim('"')) is not { Length: > 0 } path) return false;
        var name = Path.GetFileName(path);
        if (name.Equals("cmd.exe", StringComparison.OrdinalIgnoreCase)) return false;
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".com", StringComparison.OrdinalIgnoreCase);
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

    private static bool HasCmdMeta(string text) => text.AsSpan().IndexOfAny("&|<>^%!\"()\r\n") >= 0;
}

/// <summary>Windows command line rules (CommandLineToArgvW / the C runtime) for splitting and quoting arguments.</summary>
public static class CommandLine
{
    /// <summary>Splits arguments (without a program name) the way CommandLineToArgvW does.</summary>
    public static List<string> Split(string text) => SplitTokens(text).Select(t => t.Value).ToList();

    /// <summary>Like <see cref="Split"/>; <c>Quoted</c> says whether the argument contained a quoted section (even an empty "").</summary>
    public static List<(string Value, bool Quoted)> SplitTokens(string text)
    {
        var list = new List<(string, bool)>();
        var quoted = false;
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
                quoted = true;
                if (inQuotes && i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i += 2; } // "" inside quotes
                else { inQuotes = !inQuotes; i++; }
            }
            else if (!inQuotes && (c == ' ' || c == '\t'))
            {
                if (started) { list.Add((sb.ToString(), quoted)); sb.Clear(); started = false; quoted = false; }
                i++;
            }
            else
            {
                started = true;
                sb.Append(c);
                i++;
            }
        }
        if (started) list.Add((sb.ToString(), quoted));
        return list;
    }

    /// <summary>
    /// One argument as command-line text: quoted when empty or holding white space or quotes (like .NET's PasteArguments).
    /// <paramref name="force"/> always quotes, for programs that split on other characters themselves (Explorer on commas, wt on semicolons);
    /// trailing backslashes are still doubled.
    /// </summary>
    public static string Quote(string argument, bool force = false)
    {
        if (!force && argument.Length > 0 &&argument.AsSpan().IndexOfAny(" \t\n\v\"") < 0) return argument;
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

    public static string Join(IEnumerable<string> arguments) => string.Join(' ', arguments.Select(a => Quote(a)));
}
