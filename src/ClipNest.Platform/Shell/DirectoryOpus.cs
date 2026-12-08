using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;

namespace ClipNest.Platform.Shell;

/// <summary>Folders open in Directory Opus, via its documented "dopusrt.exe /info &lt;file&gt;,paths" command.</summary>
public static partial class DirectoryOpus
{
    public static IReadOnlyList<string> ActiveTabs()
    {
        var processes = Process.GetProcessesByName("dopus");
        if (processes.Length == 0) return [];
        string? exe;
        try
        {
            exe = ProcessInfo.ExePathOf((uint)processes[0].Id);
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }
        if (exe is null) return [];
        var rt = Path.Combine(Path.GetDirectoryName(exe)!, "dopusrt.exe");
        if (!File.Exists(rt)) return [];

        var tmp = Path.Combine(Path.GetTempPath(), $"clipnest-dopus-{Environment.ProcessId}.xml");
        try
        {
            using var run = Process.Start(new ProcessStartInfo(rt, $"/info \"{tmp}\",paths") { UseShellExecute = false, CreateNoWindow = true });
            if (run is null || !run.WaitForExit(1500) || !File.Exists(tmp)) return [];
            return Parse(File.ReadAllText(tmp));
        }
        catch (Exception e)
        {
            Log.Warn("Directory Opus: " + e.Message);
            return [];
        }
        finally
        {
            try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Active tab of the active lister first, then other active tabs, then the rest.</summary>
    internal static IReadOnlyList<string> Parse(string xml) =>
        PathElement().Matches(xml)
            .Select(m => (Path: WebUtility.HtmlDecode(m.Groups["path"].Value.Trim()), Attrs: m.Groups["attrs"].Value))
            .Select(p => (p.Path, Rank: (p.Attrs.Contains("active_lister=\"1\"") ? 0 : 2) + (p.Attrs.Contains("active_tab=\"1\"") ? 0 : 1)))
            .OrderBy(p => p.Rank)
            .Select(p => p.Path)
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    [GeneratedRegex("<path(?<attrs>[^>]*)>(?<path>[^<]+)</path>")]
    private static partial Regex PathElement();
}
