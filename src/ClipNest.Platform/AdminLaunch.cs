using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace ClipNest.Platform;

/// <summary>
/// "Run as administrator" without a UAC prompt every time. A Task Scheduler task with highest privileges starts
/// ClipNest at sign-in and whenever a normal launch hands over to it. (Windows skips elevated programs listed under
/// the Run key, so the task also replaces that.) Creating or deleting the task needs elevation; running it does not.
/// An elevated ClipNest sees keys typed into other elevated windows, so Win+V and pasting work there too.
/// </summary>
public static class AdminLaunch
{
    private const int TimeoutMs = 15_000;

    public static bool IsElevated => Environment.IsPrivilegedProcess;

    internal static string TaskName => $"ClipNest Elevated - {Environment.UserName}";

    /// <summary>Starts ClipNest through the task. False when the task doesn't exist or can't run.</summary>
    public static bool RunTask() => SchTasks($"/Run /TN \"{TaskName}\"", logFailure: false) == 0;

    /// <summary>Creates or replaces the task (needs elevation).</summary>
    public static bool CreateTask(string exePath, bool atSignIn)
    {
        var xml = Path.Combine(Path.GetTempPath(), $"ClipNest-task-{Environment.ProcessId}.xml");
        try
        {
            File.WriteAllText(xml, TaskXml(exePath, WindowsIdentity.GetCurrent().Name, atSignIn), Encoding.Unicode);
            return SchTasks($"/Create /TN \"{TaskName}\" /XML \"{xml}\" /F", logFailure: true) == 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("Writing the elevated task", e);
            return false;
        }
        finally
        {
            try { File.Delete(xml); } catch (IOException) { }
        }
    }

    /// <summary>Removes the task if there is one (needs elevation).</summary>
    public static void DeleteTask() => SchTasks($"/Delete /TN \"{TaskName}\" /F", logFailure: false);

    /// <summary>Starts a program elevated through the UAC prompt. False when the user declined or it failed.</summary>
    public static bool StartElevated(string exePath, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo(exePath, arguments) { UseShellExecute = true, Verb = "runas" })?.Dispose();
            return true;
        }
        catch (Win32Exception e)
        {
            Log.Warn($"Elevated start declined or failed: {e.NativeErrorCode}");
            return false;
        }
    }

    internal static string TaskXml(string exePath, string user, bool atSignIn)
    {
        var u = SecurityElement.Escape(user);
        var triggers = atSignIn ? $"<LogonTrigger><Enabled>true</Enabled><UserId>{u}</UserId></LogonTrigger>" : "";
        // Priority 4 = normal (the default 7 is below normal); no time limit, no battery rules: it is a tray app.
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Starts ClipNest with administrator rights without a UAC prompt.</Description></RegistrationInfo>
              <Triggers>{triggers}</Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{u}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>false</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{SecurityElement.Escape(exePath)}</Command>
                  <Arguments>{StartupRegistration.AutostartArgument}</Arguments>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    private static int SchTasks(string arguments, bool logFailure)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (p is null) return -1;
            var stdout = p.StandardOutput.ReadToEndAsync();
            var stderr = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(TimeoutMs))
            {
                p.Kill();
                Log.Warn($"schtasks timed out: {arguments}");
                return -1;
            }
            stdout.Wait();
            if (p.ExitCode != 0 && logFailure) Log.Warn($"schtasks failed ({p.ExitCode}): {arguments} {stderr.Trim()}");
            return p.ExitCode;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            Log.Error("schtasks", e);
            return -1;
        }
    }
}
