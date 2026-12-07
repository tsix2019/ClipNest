using System.Diagnostics;
using ClipNest.Platform.Native;

namespace ClipNest.Platform.Shell;

public static class SystemCommands
{
    public static void Lock() => ShellNative.LockWorkStation();

    public static void Sleep()
    {
        EnableShutdownPrivilege();
        if (!ShellNative.SetSuspendState(false, false, false)) Log.Warn("SetSuspendState failed");
    }

    public static void SignOut() => Run("shutdown.exe", "/l");

    public static void Restart() => Run("shutdown.exe", "/r /t 0");

    public static void ShutDown() => Run("shutdown.exe", "/s /t 0");

    /// <summary>Windows shows its own confirmation.</summary>
    public static void EmptyRecycleBin(nint owner) => ShellNative.SHEmptyRecycleBinW(owner, null, 0);

    private static void Run(string exe, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception e)
        {
            Log.Warn($"{exe} {args}: {e.Message}");
        }
    }

    private static void EnableShutdownPrivilege()
    {
        const uint TOKEN_ADJUST_PRIVILEGES = 0x20, TOKEN_QUERY = 0x8, SE_PRIVILEGE_ENABLED = 0x2;
        if (!Advapi32.OpenProcessToken(Kernel32.GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out var token)) return;
        try
        {
            if (!ShellNative.LookupPrivilegeValueW(null, "SeShutdownPrivilege", out var luid)) return;
            var state = new ShellNative.TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = SE_PRIVILEGE_ENABLED };
            ShellNative.AdjustTokenPrivileges(token, false, ref state, 0, 0, 0);
        }
        finally
        {
            Kernel32.CloseHandle(token);
        }
    }
}
