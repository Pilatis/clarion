using System.Xml.Linq;
using Clarion.Core.Platform;

namespace Clarion.Core.Tests;

public class AdminLaunchTests
{
    private static readonly string[] s_protected = [@"C:\Program Files", @"C:\Program Files (x86)"];

    [Theory]
    [InlineData(@"C:\Program Files\Clarion\Clarion.exe", true)]
    [InlineData(@"C:\Program Files (x86)\Clarion\Clarion.exe", true)]
    [InlineData(@"C:\Users\Lu\AppData\Local\Programs\Clarion\Clarion.exe", false)]
    [InlineData(@"C:\Program Files Falso\Clarion.exe", false)]
    [InlineData(@"D:\Usuario\Clarion\Clarion.exe", false)]
    public void Only_skips_the_prompt_in_folders_that_need_admin_to_change(string path, bool expected)
    {
        Assert.Equal(expected, AdminLaunch.IsProtectedLocation(path, s_protected));
    }

    [Fact]
    public void Task_runs_elevated_without_time_limit_and_at_normal_priority()
    {
        var xml = AdminLaunch.TaskXml(@"C:\Program Files\Clarion\Clarion.exe", "", "S-1-5-21-1", atLogon: false);
        var doc = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        Assert.Equal("HighestAvailable", doc.Descendants(ns + "RunLevel").Single().Value);
        Assert.Equal("PT0S", doc.Descendants(ns + "ExecutionTimeLimit").Single().Value);
        Assert.Equal("4", doc.Descendants(ns + "Priority").Single().Value);
        Assert.Equal("false", doc.Descendants(ns + "DisallowStartIfOnBatteries").Single().Value);
        Assert.Empty(doc.Descendants(ns + "LogonTrigger"));
        Assert.Equal(@"C:\Program Files\Clarion", doc.Descendants(ns + "WorkingDirectory").Single().Value);
    }

    [Fact]
    public void Logon_task_starts_minimized_for_the_user()
    {
        var xml = AdminLaunch.TaskXml(@"C:\Program Files\Clarion\Clarion.exe", AdminLaunch.MinimizedArgument, @"PC\Lu & Cia", atLogon: true);
        var doc = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        Assert.Equal(@"PC\Lu & Cia", doc.Descendants(ns + "LogonTrigger").Single().Element(ns + "UserId")!.Value);
        Assert.Equal("--minimized", doc.Descendants(ns + "Arguments").Single().Value);
    }

    [Fact]
    public void Reads_back_which_program_a_task_opens()
    {
        var xml = AdminLaunch.TaskXml(@"C:\Program Files\Clarion\Clarion.exe", "", "S-1", atLogon: false);

        Assert.Equal(@"C:\Program Files\Clarion\Clarion.exe", AdminLaunch.CommandOf(xml));
        Assert.True(AdminLaunch.PointsTo(xml, @"c:\program files\clarion\CLARION.exe"));
        Assert.False(AdminLaunch.PointsTo(xml, @"C:\Users\Lu\AppData\Local\Programs\Clarion\Clarion.exe"));
        Assert.Null(AdminLaunch.CommandOf("<Task />"));
    }
}
