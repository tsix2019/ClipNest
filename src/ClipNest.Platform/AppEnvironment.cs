using System.Runtime.InteropServices;

namespace ClipNest.Platform;

/// <summary>
/// How this copy of ClipNest was installed. The same binaries ship on GitHub (installer/zip, no package identity) and
/// in the Microsoft Store (MSIX, with package identity); everything that differs between the two asks
/// <see cref="IsPackaged"/> at run time.
/// </summary>
public static unsafe partial class AppEnvironment
{
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int GetCurrentPackageFullName(ref uint length, char* name);

    [LibraryImport("kernel32.dll")]
    private static unsafe partial int GetCurrentPackageFamilyName(ref uint length, char* name);

    private static readonly Lazy<string?> FullName = new(() => Query(GetCurrentPackageFullName));
    private static readonly Lazy<string?> FamilyName = new(() => Query(GetCurrentPackageFamilyName));

    /// <summary>True when running with package identity (the Microsoft Store / MSIX build).</summary>
    public static bool IsPackaged => FullName.Value is not null;

    /// <summary>The package full name, or null when not packaged.</summary>
    public static string? PackageFullName => FullName.Value;

    /// <summary>The package family name (Name_PublisherId), or null when not packaged.</summary>
    public static string? PackageFamilyName => FamilyName.Value;

    /// <summary>
    /// The package's own LocalState folder (ApplicationData.Current.LocalFolder). Null when not packaged. Removed by
    /// Windows when the package is uninstalled.
    /// </summary>
    public static string? PackageLocalFolder()
    {
        if (!IsPackaged) return null;
        try
        {
            return Windows.Storage.ApplicationData.Current.LocalFolder.Path;
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or UnauthorizedAccessException)
        {
            // Documented location of the same folder; only used if the WinRT call fails.
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", PackageFamilyName!, "LocalState");
        }
    }

    private unsafe delegate int NameQuery(ref uint length, char* name);

    private static unsafe string? Query(NameQuery query)
    {
        try
        {
            uint length = 0;
            var rc = query(ref length, null);
            if (rc == APPMODEL_ERROR_NO_PACKAGE || rc != ERROR_INSUFFICIENT_BUFFER || length == 0) return null;
            var buffer = new char[length];
            fixed (char* p = buffer)
            {
                if (query(ref length, p) != 0) return null;
            }
            return new string(buffer, 0, (int)Math.Max(0, length - 1)); // length includes the terminating null
        }
        catch (EntryPointNotFoundException)
        {
            return null; // Windows 7/8: no packages at all
        }
    }
}
