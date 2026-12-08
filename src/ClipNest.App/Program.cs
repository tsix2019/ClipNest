using ClipNest.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace ClipNest.App;

public static class Program
{
    private static SingleInstance? _instance;

    /// <summary>"--restart-after &lt;pid&gt;": the previous instance is still shutting down; wait for it.</summary>
    private static void WaitForRestartedInstance()
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, "--restart-after");
        if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], out var pid)) return;
        try
        {
            using var old = System.Diagnostics.Process.GetProcessById(pid);
            old.WaitForExit(10_000);
        }
        catch (ArgumentException)
        {
            // already gone
        }
    }

    /// <summary>
    /// One instance per data folder: a portable or test copy with its own CLIPNEST_DATA runs next to the
    /// installed one instead of just poking it.
    /// </summary>
    private static string InstanceName()
    {
        var data = Environment.GetEnvironmentVariable("CLIPNEST_DATA");
        if (string.IsNullOrEmpty(data)) return "ClipNest.SingleInstance";
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(data).ToUpperInvariant()));
        return "ClipNest.SingleInstance." + Convert.ToHexString(hash, 0, 8);
    }

    /// <summary>
    /// "Run as administrator" is on but we were started without admin rights (Start menu, Run key): start the
    /// elevated copy through the scheduled task — or, when there is no task yet, through one UAC prompt — and leave.
    /// False: keep running here (setting off, or the user declined the prompt).
    /// </summary>
    private static bool HandOffToElevated(string[] args)
    {
        Log.Initialize(Path.Combine(AppHost.ResolveDataDirectory(), "logs"));
        var autostart = args.Contains(StartupRegistration.AutostartArgument);
        if (AdminLaunch.RunTask())
        {
            // The task starts it quietly (as at sign-in); a launch by hand should still open the panel.
            if (!autostart && !SingleInstance.SignalWhenRunning(args.Contains("--toggle"), TimeSpan.FromSeconds(20)))
                Log.Warn("The elevated ClipNest did not come up in time");
            return true;
        }
        Log.Info("No elevated task yet; asking for admin rights");
        return AdminLaunch.StartElevated(Environment.ProcessPath ?? "ClipNest.exe", autostart ? StartupRegistration.AutostartArgument : "");
    }

    [STAThread]
    private static int Main()
    {
        WaitForRestartedInstance();
        var args = Environment.GetCommandLineArgs();
        _instance = SingleInstance.TryAcquire(InstanceName());
        if (_instance is null)
        {
            // Already running: ask it to show the panel and leave.
            SingleInstance.SignalExisting(toggle: args.Contains("--toggle"));
            return 0;
        }
        // CanRunAsAdmin is false in the Store build: no scheduled task, no hand-off.
        if (!AdminLaunch.IsElevated && AppHost.CanRunAsAdmin && AppHost.PeekSettings().RunAsAdmin)
        {
            // Let go of the instance lock first, or the elevated copy would think we are the running one.
            _instance.Dispose();
            if (HandOffToElevated(args)) return 0;
            _instance = SingleInstance.TryAcquire(InstanceName());
            if (_instance is null)
            {
                SingleInstance.SignalExisting(toggle: args.Contains("--toggle"));
                return 0;
            }
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        AppHost.OfferLegacyImport(); // Store build only; before App reads the settings
        Application.Start(_ =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });

        _instance.Dispose();
        return 0;
    }
}
