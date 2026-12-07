using System.Xml.Linq;
using ClipNest.Platform;

namespace ClipNest.Platform.Tests;

public class AdminLaunchTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    [Fact]
    public void Task_runs_the_exe_elevated_at_sign_in()
    {
        var doc = XDocument.Parse(AdminLaunch.TaskXml(@"C:\Apps\Clip & Nest\ClipNest.exe", @"PC\A&B", atSignIn: true));
        var task = doc.Root!;

        Assert.Equal(@"C:\Apps\Clip & Nest\ClipNest.exe", task.Descendants(Ns + "Command").Single().Value);
        Assert.Equal(StartupRegistration.AutostartArgument, task.Descendants(Ns + "Arguments").Single().Value);
        Assert.Equal("HighestAvailable", task.Descendants(Ns + "RunLevel").Single().Value);
        Assert.Equal(@"PC\A&B", task.Descendants(Ns + "LogonTrigger").Single().Element(Ns + "UserId")!.Value);
        Assert.Equal("PT0S", task.Descendants(Ns + "ExecutionTimeLimit").Single().Value);
        Assert.Equal("false", task.Descendants(Ns + "DisallowStartIfOnBatteries").Single().Value);
    }

    [Fact]
    public void Task_without_sign_in_only_runs_on_demand()
    {
        var doc = XDocument.Parse(AdminLaunch.TaskXml(@"C:\ClipNest.exe", "user", atSignIn: false));
        Assert.Empty(doc.Descendants(Ns + "LogonTrigger"));
        Assert.Equal("true", doc.Descendants(Ns + "AllowStartOnDemand").Single().Value);
    }
}
