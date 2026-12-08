using System.Security.Cryptography;
using System.Text;
using Windows.ApplicationModel.Core;
using Windows.Management.Deployment;
using Windows.Storage.Streams;

namespace ClipNest.Platform.Shell;

public sealed record AppEntry(string Name, string? Path, string? AppUserModelId, string? LogoPath);

/// <summary>Launchable apps: Start-menu shortcuts (launched as the shortcut itself) and packaged (Store/MSIX) apps.</summary>
public static class AppCatalog
{
    private static readonly string[] SkipWords = ["uninstall", "卸载", "readme", "release notes"];

    public static IReadOnlyList<string> StartMenuFolders { get; } =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), "Programs"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs"),
    ];

    /// <summary>The user's Start menu wins over the all-users one when names collide.</summary>
    public static IReadOnlyList<AppEntry> ScanShortcuts()
    {
        var byName = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in StartMenuFolders)
        {
            if (!Directory.Exists(folder)) continue;
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(folder, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                    .Where(f => f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
            catch (Exception e)
            {
                Log.Warn($"Start menu scan {folder}: {e.Message}");
                continue;
            }
            foreach (var file in files)
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (SkipWords.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
                byName.TryAdd(name, new AppEntry(name, file, null, null));
            }
        }
        return byName.Values.ToList();
    }

    public static async Task<IReadOnlyList<AppEntry>> ScanPackagesAsync(string logoDir)
    {
        Directory.CreateDirectory(logoDir);
        var list = new List<AppEntry>();
        IEnumerable<Windows.ApplicationModel.Package> packages;
        try
        {
            packages = new PackageManager().FindPackagesForUser("");
        }
        catch (Exception e)
        {
            Log.Warn("Package scan: " + e.Message);
            return list;
        }
        foreach (var package in packages)
        {
            try
            {
                if (package.IsFramework || package.IsResourcePackage || package.IsBundle) continue;
                foreach (var entry in await package.GetAppListEntriesAsync())
                {
                    var aumid = entry.AppUserModelId;
                    var name = entry.DisplayInfo.DisplayName;
                    if (string.IsNullOrWhiteSpace(aumid) || string.IsNullOrWhiteSpace(name)) continue;
                    list.Add(new AppEntry(name, null, aumid, await SaveLogoAsync(entry, aumid, logoDir)));
                }
            }
            catch (Exception e)
            {
                Log.Warn($"Package {package.Id.FullName}: {e.Message}");
            }
        }
        return list;
    }

    private static async Task<string?> SaveLogoAsync(AppListEntry entry, string aumid, string logoDir)
    {
        var file = Path.Combine(logoDir, "pkg-" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(aumid)))[..16] + ".png");
        if (File.Exists(file)) return file;
        try
        {
            using var stream = await entry.DisplayInfo.GetLogo(new Windows.Foundation.Size(48, 48)).OpenReadAsync();
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            var bytes = new byte[stream.Size];
            reader.ReadBytes(bytes);
            await File.WriteAllBytesAsync(file, bytes);
            return file;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
