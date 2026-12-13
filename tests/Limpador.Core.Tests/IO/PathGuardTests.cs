using Limpador.Core.IO;

namespace Limpador.Core.Tests.IO;

public class PathGuardTests
{
    private static readonly string[] s_protected = [@"C:\Users\ana", @"C:\Users\ana\Documents", @"C:\Windows"];

    [Theory]
    [InlineData(@"C:\Temp", @"C:\Temp\a.txt", true)]
    [InlineData(@"C:\Temp\", @"C:\Temp\sub\a.txt", true)]
    [InlineData(@"C:\Temp", @"c:\temp\A.TXT", true)]
    [InlineData(@"C:\Temp", @"C:\Temp", false)]
    [InlineData(@"C:\Temp", @"C:\TempOutra\a.txt", false)]
    [InlineData(@"C:\Temp", @"C:\Temp\..\Windows\win.ini", false)]
    [InlineData(@"C:\Temp", @"C:\Outra\a.txt", false)]
    [InlineData("C:/Temp", @"C:\Temp\a.txt", true)]
    public void IsWithin_aceita_somente_caminhos_dentro_da_raiz(string root, string path, bool expected) =>
        Assert.Equal(expected, PathGuard.IsWithin(root, path));

    [Theory]
    [InlineData(@"C:\Users\ana\AppData\Local\Temp", true)]
    [InlineData(@"C:\Windows\Temp", true)]
    [InlineData(@"C:\", false)]
    [InlineData("C:", false)]
    [InlineData(@"C:\Users", false)]
    [InlineData(@"C:\Users\ana", false)]
    [InlineData(@"C:\Users\ana\Documents", false)]
    [InlineData(@"C:\Windows", false)]
    [InlineData(@"C:\Users\ana\AppData\..\Documents", false)]
    [InlineData("", false)]
    public void IsSafeRoot_bloqueia_raizes_perigosas(string root, bool expected) =>
        Assert.Equal(expected, PathGuard.IsSafeRoot(root, s_protected));
}
