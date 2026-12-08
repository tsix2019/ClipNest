using ClipNest.Platform;
using Microsoft.UI.Xaml;

namespace ClipNest.App;

public partial class App : Application
{
    private AppHost? _host;
    private readonly string? _font;

    public App()
    {
        InitializeComponent();
        // Match the application theme to an explicit choice: some control states (the NavigationView
        // selection in Settings) resolve against the application theme instead of the window's, and a
        // light application theme under a dark window shows a white, unreadable selected item.
        var settings = AppHost.PeekSettings();
        _font = settings.FontFamily;
        switch (ThemeManager.Normalize(settings.Theme))
        {
            case ThemeManager.Dark:
                RequestedTheme = ApplicationTheme.Dark;
                break;
            case ThemeManager.Light:
                RequestedTheme = ApplicationTheme.Light;
                break;
        }
        UnhandledException += (_, e) =>
        {
            Log.Error("Unhandled", e.Exception);
            e.Handled = true; // a background app should survive a bad clipboard item
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("UnobservedTask", e.Exception);
            e.SetObserved();
        };
    }

    /// <summary>
    /// Started by Windows at sign-in: the Run key adds --autostart (GitHub build); the Store build's startup task
    /// passes no arguments, so ask the app model how we were activated.
    /// </summary>
    private static bool StartedAtSignIn()
    {
        if (Environment.GetCommandLineArgs().Contains(StartupRegistration.AutostartArgument)) return true;
        if (!AppEnvironment.IsPackaged) return false;
        try
        {
            return Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().GetActivatedEventArgs().Kind
                == Microsoft.Windows.AppLifecycle.ExtendedActivationKind.StartupTask;
        }
        catch (Exception e)
        {
            Log.Warn($"Reading the activation kind: {e.GetType().Name}: {e.Message}");
            return false;
        }
    }

    public static AppHost Host => ((App)Current)._host!;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // Not in the constructor: changing application resources there takes the process down.
        AppFonts.Initialize(this, _font);
        _host = new AppHost(autostart: StartedAtSignIn());
        _host.Start();
    }
}
