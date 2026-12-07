using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using ClipNest.Platform.Native;

namespace ClipNest.Platform.Shell;

/// <summary>
/// System icons for files, folders and shortcuts as cached PNG files (one per extension; per path for .exe/.lnk/
/// .url/.ico, whose icons differ per file). SHGetFileInfo needs COM: call on a <see cref="StaThread"/>.
/// </summary>
public sealed unsafe class ShellIcons(string cacheDir, ImageProcessor images)
{
    private const int Size = 32;
    private readonly ConcurrentDictionary<string, string?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public string? IconFor(string path, bool isDirectory)
    {
        var ext = isDirectory ? "<folder>" : Path.GetExtension(path).ToLowerInvariant();
        var perPath = !isDirectory && ext is ".exe" or ".lnk" or ".url" or ".ico" or "";
        var key = perPath ? path : ext;
        if (_cache.TryGetValue(key, out var cached)) return cached;
        var built = Build(path, isDirectory, perPath, key);
        _cache[key] = built;
        return built;
    }

    private string? Build(string path, bool isDirectory, bool perPath, string key)
    {
        var file = Path.Combine(cacheDir, "shell-" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key.ToLowerInvariant())))[..16] + ".png");
        if (!perPath && File.Exists(file)) return file;
        Directory.CreateDirectory(cacheDir);

        var info = default(ShellNative.SHFILEINFOW);
        var flags = ShellNative.SHGFI_ICON | ShellNative.SHGFI_LARGEICON;
        uint attributes = 0;
        if (!perPath)
        {
            flags |= ShellNative.SHGFI_USEFILEATTRIBUTES; // the file need not exist: the icon comes from the extension
            attributes = isDirectory ? ShellNative.FILE_ATTRIBUTE_DIRECTORY : ShellNative.FILE_ATTRIBUTE_NORMAL;
        }
        if (ShellNative.SHGetFileInfoW(path, attributes, &info, (uint)sizeof(ShellNative.SHFILEINFOW), flags) == 0 || info.hIcon == 0) return null;
        try
        {
            var bgra = AppInfoProvider.IconPixels(info.hIcon, Size);
            if (bgra is null) return null;
            File.WriteAllBytes(file, images.EncodePng(bgra, Size, Size));
            return file;
        }
        catch (Exception e)
        {
            Log.Warn($"Icon for {path}: {e.Message}");
            return null;
        }
        finally
        {
            User32.DestroyIcon(info.hIcon);
        }
    }
}
