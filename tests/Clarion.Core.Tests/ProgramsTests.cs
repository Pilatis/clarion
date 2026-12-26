using Clarion.Core.Programs;
using Clarion.Core.Tests.Fakes;

namespace Clarion.Core.Tests;

public class ProgramsTests
{
    private const string ProgramFiles = @"C:\Program Files";
    private const string Roaming = @"C:\Users\Lu\AppData\Roaming";
    private const string Local = @"C:\Users\Lu\AppData\Local";
    private static readonly DateTime s_when = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly string[] s_roots = [ProgramFiles, Roaming, Local];

    private static UninstallKey Key(string name, params (string Name, object? Value)[] values)
    {
        var dict = values.ToDictionary(v => v.Name, v => v.Value);
        return new UninstallKey(name, ProgramScope.Machine, dict);
    }

    private static InstalledProgram Program(string name, string? publisher = null, string? location = null, string key = "k") =>
        new(key, ProgramScope.Machine, name, publisher, "1.0", null, null, location, null, "unins000.exe", false);

    [Fact]
    public void Reader_skips_system_components_updates_and_entries_without_uninstaller()
    {
        var list = InstalledProgramReader.Read(
        [
            Key("a", ("DisplayName", "Spotify"), ("UninstallString", @"C:\x\Spotify.exe /uninstall"), ("EstimatedSize", 2048), ("InstallDate", "20261120")),
            Key("b", ("DisplayName", "Componente"), ("UninstallString", "x"), ("SystemComponent", 1)),
            Key("c", ("DisplayName", "Atualização"), ("UninstallString", "x"), ("ParentKeyName", "Office")),
            Key("d", ("DisplayName", "Security Update for Windows (KB5012345)"), ("UninstallString", "x")),
            Key("e", ("DisplayName", "Sem desinstalador")),
        ]);

        var spotify = Assert.Single(list);
        Assert.Equal("Spotify", spotify.Name);
        Assert.Equal(2048L * 1024, spotify.SizeBytes);
        Assert.Equal(new DateOnly(2026, 11, 20), spotify.InstallDate);
    }

    [Fact]
    public void Windows_installer_programs_uninstall_with_x_instead_of_repair()
    {
        const string guid = "{12345678-1234-1234-1234-123456789ABC}";
        var program = InstalledProgramReader.Parse(Key(guid, ("DisplayName", "App"), ("UninstallString", "MsiExec.exe /I" + guid), ("WindowsInstaller", 1)));

        Assert.Equal("MsiExec.exe /X" + guid, program!.UninstallCommand);
    }

    [Theory]
    [InlineData("\"C:\\App\\app.exe\",0", @"C:\App\app.exe")]
    [InlineData(@"C:\App\app.ico", @"C:\App\app.ico")]
    public void Icon_index_is_removed(string raw, string expected) => Assert.Equal(expected, InstalledProgramReader.CleanIcon(raw));

    [Fact]
    public void Finds_install_folder_and_appdata_folders_named_after_the_program()
    {
        var fs = new FakeFileSystem()
            .AddFile(@"C:\Program Files\Mozilla Firefox\leftover.dll", 500, s_when)
            .AddFile(@"C:\Users\Lu\AppData\Roaming\Mozilla\Firefox\profiles.ini", 100, s_when)
            .AddFile(@"C:\Users\Lu\AppData\Roaming\Mozilla\Thunderbird\keep.ini", 100, s_when)
            .AddFile(@"C:\Users\Lu\AppData\Local\Outro\keep.txt", 10, s_when);

        var found = new LeftoverFinder(fs).Find(Program("Mozilla Firefox (x64) 133.0.3", "Mozilla", @"C:\Program Files\Mozilla Firefox"), s_roots, []);

        Assert.Equal(
            [@"C:\Program Files\Mozilla Firefox", @"C:\Users\Lu\AppData\Roaming\Mozilla\Firefox"],
            found.Select(f => f.Path).ToArray());
        Assert.Equal(500, found[0].SizeBytes);
    }

    [Fact]
    public void Never_points_at_publisher_roots_windows_folders_or_folders_other_programs_use()
    {
        var fs = new FakeFileSystem()
            .AddFile(@"C:\Program Files\Microsoft\x.dll", 1, s_when)
            .AddFile(@"C:\Program Files\Common Files\x.dll", 1, s_when)
            .AddFile(@"C:\Users\Lu\AppData\Local\Python\Python311\python.exe", 1, s_when)
            .AddFile(@"C:\Users\Lu\AppData\Local\Python\Python312\python.exe", 1, s_when);
        var other = Program("Python 3.11.4 (64-bit)", location: @"C:\Users\Lu\AppData\Local\Python\Python311", key: "other");

        var found = new LeftoverFinder(fs).Find(Program("Python 3.12.1 (64-bit)", "Python Software Foundation", @"C:\Program Files"), s_roots, [other]);

        Assert.Empty(found);
    }

    [Fact]
    public void Names_are_compared_without_version_case_or_punctuation()
    {
        var variants = LeftoverFinder.NameVariants(Program("7-Zip 24.08 (x64)", "Igor Pavlov"));

        Assert.Contains(LeftoverFinder.Key("7-Zip"), variants);
        Assert.Equal("7zip", LeftoverFinder.Key("7-Zip"));
    }
}
