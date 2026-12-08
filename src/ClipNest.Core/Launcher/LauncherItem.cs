namespace ClipNest.Core.Launcher;

public enum LauncherItemKind { App, Command, File, Folder, Clip, Web, Calculator, Ai, Custom }

/// <summary>One launcher result. Sources fill it; the App layer attaches actions by <see cref="Kind"/>.</summary>
public sealed class LauncherItem
{
    /// <summary>Stable identity for usage ranking: "app:…", "cmd:…", "file:…", "clip:…", "web:…", "custom:…".</summary>
    public required string Key { get; init; }
    public required LauncherItemKind Kind { get; init; }
    public required string Title { get; init; }
    public string Subtitle { get; init; } = "";

    /// <summary>PNG shown as the icon; null = <see cref="Glyph"/>.</summary>
    public string? IconPath { get; set; }

    /// <summary>Segoe Fluent Icons character used when there is no icon file.</summary>
    public string Glyph { get; init; } = "\uE7C3";

    public double Score { get; set; }

    /// <summary>Matched character indexes in <see cref="Title"/>.</summary>
    public int[] Highlights { get; set; } = [];

    /// <summary>File system path (apps, files, folders); null otherwise.</summary>
    public string? Path { get; init; }

    /// <summary>Source-specific data (a ClipItem, an AUMID, a command id…).</summary>
    public object? Payload { get; init; }
}
