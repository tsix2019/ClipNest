namespace ClipNest.Core.Settings;

/// <summary>First-run rules for choices that change Windows (sign-in start): nothing happens before the user agreed.</summary>
public static class FirstRun
{
    /// <summary>
    /// Whether the onboarding checkbox "start when I sign in" starts checked. A fresh install shows it checked (the
    /// user still has to confirm with Start); a settings file written by the installer shows the wizard's choice.
    /// </summary>
    public static bool StartupPreselected(bool settingsFileExisted, AppSettings settings) =>
        !settingsFileExisted || settings.LaunchAtStartup;

    /// <summary>Sign-in start is registered or removed only once onboarding is finished (Start or closed).</summary>
    public static bool MaySyncStartup(AppSettings settings) => settings.OnboardingDone;

    /// <summary>
    /// Onboarding closed with the X instead of Start: keep what is stored (off for a fresh install, the installer
    /// wizard's choice otherwise) and don't ask again.
    /// </summary>
    public static void Dismiss(AppSettings settings) => settings.OnboardingDone = true;

    /// <summary>Onboarding confirmed with Start.</summary>
    public static void Accept(AppSettings settings, bool launchAtStartup, bool fetchLinkTitles)
    {
        settings.LaunchAtStartup = launchAtStartup;
        settings.FetchLinkTitles = fetchLinkTitles;
        settings.OnboardingDone = true;
    }
}
