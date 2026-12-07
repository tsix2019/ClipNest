using ClipNest.Platform.Native;

namespace ClipNest.Platform.Shell;

public enum DialogJumpOutcome { Jumped, NoFileNameBox, Blocked, Failed }

/// <summary>
/// Moves an Open/Save dialog to a folder the way a user would: type the folder into the file-name box and press OK
/// (a folder there makes the dialog navigate instead of closing), then put the file name back.
/// </summary>
public static class FileDialogNavigator
{
    private const uint TimeoutMs = 1000;

    public static Task<DialogJumpOutcome> JumpToAsync(nint dialog, string folder) => GoAsync(dialog, folder, null);

    public static Task<DialogJumpOutcome> SelectFileAsync(nint dialog, string file) =>
        Path.IsPathFullyQualified(file) && Path.GetDirectoryName(file) is { } folder
            ? GoAsync(dialog, folder, Path.GetFileName(file))
            : Task.FromResult(DialogJumpOutcome.Failed);

    private static async Task<DialogJumpOutcome> GoAsync(nint dialog, string folder, string? fileName)
    {
        if (!ShellNative.IsWindow(dialog)) return DialogJumpOutcome.Failed;
        if (!ProcessInfo.IsCurrentProcessElevated && ProcessInfo.IsElevated(dialog)) return DialogJumpOutcome.Blocked;
        var edit = FileDialogDetector.FindFileNameEdit(dialog);
        if (edit == 0) return DialogJumpOutcome.NoFileNameBox;
        // A missing folder would make the dialog show its own modal "path does not exist" error.
        if (!Directory.Exists(folder)) return DialogJumpOutcome.Failed;

        var original = GetText(edit) ?? "";
        var typed = folder.EndsWith('\\') ? folder : folder + "\\";
        if (!SetText(edit, typed)) return Fail();
        if (ShellNative.SendMessageTimeoutW(dialog, ShellNative.WM_COMMAND, ShellNative.IDOK, ShellNative.GetDlgItem(dialog, ShellNative.IDOK),
                ShellNative.SMTO_ABORTIFHUNG, TimeoutMs, out _) == 0)
            return Fail();
        if (!ShellNative.IsWindow(dialog)) return DialogJumpOutcome.Failed;

        // The dialog empties (or rewrites) the box once it has navigated; null = no answer (closed or hung), not navigated.
        bool Navigated() => GetText(edit) is { } text && text != typed;
        var navigated = Navigated();
        for (var i = 0; i < 40 && !navigated; i++)
        {
            await Task.Delay(25);
            navigated = Navigated();
        }
        if (!navigated) return Fail();

        var restore = fileName ?? original;
        if (restore.Length > 0 && !SetText(edit, restore) && fileName is not null) return DialogJumpOutcome.Failed;
        return DialogJumpOutcome.Jumped;

        // Best effort: put the user's file name back instead of leaving the typed folder in the box.
        DialogJumpOutcome Fail()
        {
            if (ShellNative.IsWindow(edit)) SetText(edit, original);
            return DialogJumpOutcome.Failed;
        }
    }

    internal static unsafe string? GetText(nint edit)
    {
        if (ShellNative.SendMessageTimeoutW(edit, ShellNative.WM_GETTEXTLENGTH, 0, 0, ShellNative.SMTO_ABORTIFHUNG, TimeoutMs, out var len) == 0) return null;
        var buffer = new char[(int)len + 1];
        fixed (char* p = buffer)
        {
            if (ShellNative.SendMessageTimeoutW(edit, ShellNative.WM_GETTEXT, buffer.Length, (nint)p, ShellNative.SMTO_ABORTIFHUNG, TimeoutMs, out var copied) == 0) return null;
            return new string(p, 0, (int)copied);
        }
    }

    internal static unsafe bool SetText(nint edit, string text)
    {
        fixed (char* p = text)
        {
            return ShellNative.SendMessageTimeoutW(edit, ShellNative.WM_SETTEXT, 0, (nint)p, ShellNative.SMTO_ABORTIFHUNG, TimeoutMs, out var ok) != 0 && ok != 0;
        }
    }
}
