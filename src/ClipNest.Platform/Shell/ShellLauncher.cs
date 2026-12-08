using System.ComponentModel;
using System.Diagnostics;
using ClipNest.Core.Launcher;
using ClipNest.Platform.Native;

namespace ClipNest.Platform.Shell;

public static unsafe class ShellLauncher
{
    /// <returns>False when it failed or the UAC prompt was declined.</returns>
    public static bool Open(string target, string? arguments = null, string? workingDirectory = null, bool asAdmin = false)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(target, arguments ?? "")
            {
                UseShellExecute = true,
                Verb = asAdmin ? "runas" : "",
                WorkingDirectory = workingDirectory ?? "",
            });
            return true;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) // ERROR_CANCELLED: UAC declined
        {
            return false;
        }
        catch (Exception e)
        {
            Log.Warn($"Open {target}: {e.Message}");
            return false;
        }
    }

    /// <summary>Always quoted (Explorer splits <c>/select,</c> on commas); a drive root like <c>C:\</c> gets its trailing backslash doubled so it cannot swallow the closing quote.</summary>
    public static string RevealArguments(string path) => "/select," + CommandLine.Quote(path, force: true);

    /// <summary>Always quoted: wt treats <c>;</c> as a command separator.</summary>
    public static string TerminalArguments(string folder) => "-d " + CommandLine.Quote(folder, force: true);

    public static void Reveal(string path) => Open("explorer.exe", RevealArguments(path));

    public static void OpenPackagedApp(string aumid) => Open("explorer.exe", "shell:AppsFolder\\" + aumid);

    /// <summary>Windows Terminal when installed, otherwise a Command Prompt, opened in <paramref name="folder"/>.</summary>
    public static void TerminalHere(string folder)
    {
        var wt = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
        if (File.Exists(wt)) Open(wt, TerminalArguments(folder));
        else Open("cmd.exe", null, folder);
    }

    /// <summary>The Properties dialog. Call on the UI thread (the sheet needs an STA with a message loop).</summary>
    public static void Properties(string path) => Invoke(path, "properties");

    /// <summary>The "Open with" dialog.</summary>
    public static void OpenWith(string path) => Invoke(path, "openas");

    private static void Invoke(string path, string verb)
    {
        fixed (char* file = path)
        fixed (char* v = verb)
        {
            var info = new ShellNative.SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(ShellNative.SHELLEXECUTEINFOW),
                fMask = ShellNative.SEE_MASK_INVOKEIDLIST,
                lpVerb = v,
                lpFile = file,
                nShow = 1, // SW_SHOWNORMAL
            };
            if (!ShellNative.ShellExecuteExW(ref info)) Log.Warn($"ShellExecuteEx {verb} {path}: {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}");
        }
    }
}
