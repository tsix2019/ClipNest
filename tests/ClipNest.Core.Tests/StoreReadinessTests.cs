using ClipNest.Core;
using ClipNest.Core.Settings;

namespace ClipNest.Core.Tests;

public class StoreReadinessTests
{
    [Fact]
    public void Report_url_opens_a_labelled_issue_without_content()
    {
        var url = ContentReport.IssueUrl("AI chat");
        Assert.StartsWith("https://github.com/tsix2019/ClipNest/issues/new?labels=ai-content&title=", url);
        Assert.Contains("%5BAI%20content%5D%20AI%20chat", url);
        Assert.DoesNotContain("body=", url);
        Assert.True(Uri.TryCreate(url, UriKind.Absolute, out _));
    }

    [Fact]
    public void Fresh_install_preselects_startup_but_keeps_it_off_until_confirmed()
    {
        var s = new AppSettings();
        Assert.True(FirstRun.StartupPreselected(settingsFileExisted: false, s));
        Assert.False(s.LaunchAtStartup);
        Assert.False(FirstRun.MaySyncStartup(s));

        FirstRun.Dismiss(s); // closed with the X
        Assert.False(s.LaunchAtStartup);
        Assert.True(FirstRun.MaySyncStartup(s));
    }

    [Fact]
    public void Installer_choices_are_preselected()
    {
        var s = new AppSettings { LaunchAtStartup = false, FetchLinkTitles = false };
        Assert.False(FirstRun.StartupPreselected(settingsFileExisted: true, s));
        s.LaunchAtStartup = true;
        Assert.True(FirstRun.StartupPreselected(settingsFileExisted: true, s));
    }

    [Fact]
    public void Start_applies_both_choices()
    {
        var s = new AppSettings();
        FirstRun.Accept(s, launchAtStartup: true, fetchLinkTitles: false);
        Assert.True(s.LaunchAtStartup);
        Assert.False(s.FetchLinkTitles);
        Assert.True(s.OnboardingDone);
    }
}
