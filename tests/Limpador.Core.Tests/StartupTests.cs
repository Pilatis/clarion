using Limpador.Core.Startup;

namespace Limpador.Core.Tests;

public class StartupApprovalTests
{
    [Fact]
    public void Missing_value_means_enabled() => Assert.True(StartupApproval.IsEnabled(null));

    [Theory]
    [InlineData(0x02, true)]
    [InlineData(0x06, true)]
    [InlineData(0x03, false)]
    [InlineData(0x07, false)]
    public void Reads_first_byte(byte first, bool enabled)
    {
        var value = new byte[12];
        value[0] = first;
        Assert.Equal(enabled, StartupApproval.IsEnabled(value));
    }

    [Fact]
    public void Disabled_value_keeps_the_date()
    {
        var now = new DateTime(2026, 12, 13, 17, 0, 0, DateTimeKind.Utc);
        var value = StartupApproval.Create(false, now);

        Assert.Equal(12, value.Length);
        Assert.False(StartupApproval.IsEnabled(value));
        Assert.Equal(now.ToFileTimeUtc(), BitConverter.ToInt64(value, 4));
        Assert.True(StartupApproval.IsEnabled(StartupApproval.Create(true, now)));
    }
}

public class CommandLineTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\Steam\\steam.exe\" -silent", "C:\\Program Files\\Steam\\steam.exe")]
    [InlineData("C:\\Program Files\\App\\app.exe --min", "C:\\Program Files\\App\\app.exe")]
    [InlineData("C:\\tools\\run.cmd", "C:\\tools\\run.cmd")]
    [InlineData("rundll32.exe shell32.dll,Control_RunDLL", "rundll32.exe")]
    public void Extracts_the_executable(string command, string expected) =>
        Assert.Equal(expected, CommandLine.ExtractExecutable(command));

    [Fact]
    public void Empty_command_has_no_executable() => Assert.Null(CommandLine.ExtractExecutable("  "));
}
