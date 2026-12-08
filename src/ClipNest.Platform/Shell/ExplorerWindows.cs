using ClipNest.Platform.Native;

namespace ClipNest.Platform.Shell;

/// <param name="Window">The top-level Explorer window (CabinetWClass).</param>
/// <param name="ActiveTab">The selected tab of that window (always true before Windows 11 tabs).</param>
public sealed record ExplorerFolder(string Path, nint Window, bool ActiveTab);

/// <summary>Folders open in File Explorer, read through IShellWindows. Must run on an STA thread.</summary>
public static unsafe class ExplorerWindows
{
    public static IReadOnlyList<ExplorerFolder> List()
    {
        var found = new List<(ExplorerFolder Folder, int Z)>();
        var clsid = Com.CLSID_ShellWindows;
        var iid = Com.IID_IShellWindows;
        nint windows = 0;
        if (ShellNative.CoCreateInstance(&clsid, 0, Com.CLSCTX_ALL, &iid, &windows) < 0 || windows == 0) return [];
        try
        {
            var count = 0;
            if (((delegate* unmanaged[Stdcall]<nint, int*, int>)Com.Slot(windows, 7))(windows, &count) < 0) return []; // get_Count
            var zOrder = ZOrder();
            for (var i = 0; i < count; i++)
            {
                var index = new Com.Variant { vt = 3 /* VT_I4 */, value = i };
                nint dispatch = 0;
                var hr = ((delegate* unmanaged[Stdcall]<nint, Com.Variant, nint*, int>)Com.Slot(windows, 8))(windows, index, &dispatch); // Item
                if (hr != 0 || dispatch == 0) continue;
                try
                {
                    if (Read(dispatch) is { } folder)
                        found.Add((folder, zOrder.TryGetValue(folder.Window, out var z) ? z : int.MaxValue));
                }
                finally
                {
                    Com.Release(dispatch);
                }
            }
        }
        finally
        {
            Com.Release(windows);
        }
        return found.OrderBy(f => f.Z).ThenByDescending(f => f.Folder.ActiveTab).Select(f => f.Folder).ToList();
    }

    private static ExplorerFolder? Read(nint dispatch)
    {
        nint provider = 0, browser = 0, view = 0, folderView = 0, persist = 0, pidl = 0;
        try
        {
            provider = Com.QueryInterface(dispatch, Com.IID_IServiceProvider);
            if (provider == 0) return null;
            var sid = Com.SID_STopLevelBrowser;
            var iidBrowser = Com.IID_IShellBrowser;
            // IServiceProvider::QueryService
            if (((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, nint*, int>)Com.Slot(provider, 3))(provider, &sid, &iidBrowser, &browser) < 0 || browser == 0)
                return null;

            nint tab = 0;
            ((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Slot(browser, 3))(browser, &tab); // IOleWindow::GetWindow
            if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Slot(browser, 15))(browser, &view) < 0 || view == 0) // QueryActiveShellView
                return null;

            folderView = Com.QueryInterface(view, Com.IID_IFolderView);
            if (folderView == 0) return null;
            var iidPersist = Com.IID_IPersistFolder2;
            if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Com.Slot(folderView, 5))(folderView, &iidPersist, &persist) < 0 || persist == 0) // GetFolder
                return null;
            if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Slot(persist, 5))(persist, &pidl) < 0 || pidl == 0) // GetCurFolder
                return null;

            var buffer = stackalloc char[1024];
            if (!ShellNative.SHGetPathFromIDListEx(pidl, buffer, 1024, 0)) return null; // This PC, Libraries, Control Panel…
            var path = new string(buffer);
            if (path.Length == 0) return null;

            var root = tab != 0 ? ShellNative.GetAncestor(tab, ShellNative.GA_ROOT) : 0;
            // Windows 11: every tab is a ShellTabWindowClass child; FindWindowEx returns the top (selected) one.
            var selected = root != 0 ? ShellNative.FindWindowExW(root, 0, "ShellTabWindowClass", null) : 0;
            var active = selected == 0 || selected == tab || root == tab;
            return new ExplorerFolder(path, root, active);
        }
        finally
        {
            if (pidl != 0) ShellNative.CoTaskMemFree(pidl);
            Com.Release(persist);
            Com.Release(folderView);
            Com.Release(view);
            Com.Release(browser);
            Com.Release(provider);
        }
    }

    /// <summary>Top-level windows by Z order (0 = front-most).</summary>
    private static Dictionary<nint, int> ZOrder()
    {
        var order = new Dictionary<nint, int>();
        var z = 0;
        for (var h = ShellNative.GetTopWindow(0); h != 0 && z < 4096; h = ShellNative.GetWindow(h, ShellNative.GW_HWNDNEXT))
            order[h] = z++;
        return order;
    }
}
