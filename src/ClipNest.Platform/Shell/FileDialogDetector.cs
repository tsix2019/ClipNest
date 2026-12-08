using ClipNest.Platform.Native;

namespace ClipNest.Platform.Shell;

/// <summary>Recognizes Open / Save As dialogs (common item dialog and the classic Explorer-style one).</summary>
public static class FileDialogDetector
{
    private const int OpenNameCombo = 1148, SaveNameCombo = 1001, ClassicNameEdit = 1152;

    public static bool IsFileDialog(nint hwnd)
    {
        // Hidden = still being built: the classic template (name box, search box) exists before the folder view.
        if (hwnd == 0 || ForegroundInfo.ClassName(hwnd) != "#32770" || !ShellNative.IsWindowVisible(hwnd)) return false;
        if (FindFileNameEdit(hwnd) == 0) return false;
        // Not any DirectUIHWND: the address bar's search box is one too, long before the folder view exists.
        return FindDescendant(hwnd, "DUIViewWndClassName") != 0 || FindDescendant(hwnd, "SHELLDLL_DefView") != 0;
    }

    public static nint FindFileNameEdit(nint dialog)
    {
        nint found = 0;
        Walk(dialog, child =>
        {
            if (ForegroundInfo.ClassName(child) != "Edit") return true;
            var combo = ShellNative.GetParent(child);
            if (ForegroundInfo.ClassName(combo) != "ComboBox") return true;
            var id = ShellNative.GetDlgCtrlID(combo);
            var outer = ShellNative.GetParent(combo);
            // Save dialogs on Windows 11 give the name combo no id (FloatNotifySink › ComboBox#0 › Edit#1001).
            var isNameBox = id is OpenNameCombo or SaveNameCombo
                || (ForegroundInfo.ClassName(outer) == "ComboBoxEx32" && ShellNative.GetDlgCtrlID(outer) == OpenNameCombo)
                || ForegroundInfo.ClassName(outer) == "FloatNotifySink";
            if (!isNameBox) return true;
            found = child;
            return false;
        });
        if (found != 0) return found;
        var classic = ShellNative.GetDlgItem(dialog, ClassicNameEdit);
        return classic != 0 && ForegroundInfo.ClassName(classic) == "Edit" ? classic : 0;
    }

    internal static nint FindDescendant(nint parent, string className)
    {
        nint found = 0;
        Walk(parent, child =>
        {
            if (ForegroundInfo.ClassName(child) != className) return true;
            found = child;
            return false;
        });
        return found;
    }

    /// <summary>Depth-first over all descendants; stops when <paramref name="visit"/> returns false.</summary>
    private static bool Walk(nint parent, Func<nint, bool> visit)
    {
        for (var child = ShellNative.FindWindowExW(parent, 0, null, null); child != 0; child = ShellNative.FindWindowExW(parent, child, null, null))
        {
            if (!visit(child) || !Walk(child, visit)) return false;
        }
        return true;
    }
}
