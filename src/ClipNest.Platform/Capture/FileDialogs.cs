using ClipNest.Platform.Native;

namespace ClipNest.Platform.Capture;

/// <summary>Native message boxes (usable from any thread and any window).</summary>
public static class NativeDialogs
{
    /// <summary>A Yes/No question; true for Yes.</summary>
    public static bool Confirm(nint owner, string text, string caption) =>
        Native.User32.MessageBoxW(owner, text, caption, 0x4 /* MB_YESNO */ | 0x40 /* MB_ICONINFORMATION */ | 0x40000 /* MB_TOPMOST */) == 6;

    /// <summary>An information message with an OK button.</summary>
    public static void Info(nint owner, string text, string caption) =>
        Native.User32.MessageBoxW(owner, text, caption, 0x40 /* MB_ICONINFORMATION */ | 0x40000 /* MB_TOPMOST */);
}

/// <summary>The classic Save As dialog (works from a plain Win32 owner such as the capture overlay).</summary>
public static unsafe class FileDialogs
{
    /// <param name="filters">(description, pattern) pairs, e.g. ("PNG", "*.png").</param>
    /// <param name="filterIndex">1-based filter shown first; returns the one picked.</param>
    /// <returns>The chosen path, or null when cancelled.</returns>
    public static string? SaveFile(nint owner, string initialDirectory, string fileName, IReadOnlyList<(string Description, string Pattern)> filters,
        string defaultExtension, ref int filterIndex)
    {
        var filter = string.Concat(filters.Select(f => $"{f.Description} ({f.Pattern})\0{f.Pattern}\0")) + "\0";
        var buffer = new char[1024];
        fileName.AsSpan(0, Math.Min(fileName.Length, buffer.Length - 1)).CopyTo(buffer);
        fixed (char* file = buffer)
        fixed (char* filterPtr = filter)
        fixed (char* dir = initialDirectory)
        fixed (char* ext = defaultExtension)
        {
            var ofn = new Comdlg32.OPENFILENAMEW
            {
                lStructSize = (uint)sizeof(Comdlg32.OPENFILENAMEW),
                hwndOwner = owner,
                lpstrFilter = filterPtr,
                nFilterIndex = (uint)Math.Max(1, filterIndex),
                lpstrFile = file,
                nMaxFile = (uint)buffer.Length,
                lpstrInitialDir = dir,
                lpstrDefExt = ext,
                Flags = Comdlg32.OFN_OVERWRITEPROMPT | Comdlg32.OFN_PATHMUSTEXIST | Comdlg32.OFN_NOCHANGEDIR | Comdlg32.OFN_EXPLORER,
            };
            if (!Comdlg32.GetSaveFileNameW(ref ofn)) return null;
            filterIndex = (int)ofn.nFilterIndex;
            return new string(file);
        }
    }
}
