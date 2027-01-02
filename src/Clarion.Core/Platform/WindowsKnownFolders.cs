using Env = System.Environment;

namespace Clarion.Core.Platform;

/// <summary>Resolve as pastas conhecidas a partir do ambiente do usuário atual.</summary>
public sealed class WindowsKnownFolders : IKnownFolders
{
    public string UserProfile { get; } = Env.GetFolderPath(Env.SpecialFolder.UserProfile);

    public string UserTemp { get; } = Path.GetTempPath();

    public string LocalAppData { get; } = Env.GetFolderPath(Env.SpecialFolder.LocalApplicationData);

    public string RoamingAppData { get; } = Env.GetFolderPath(Env.SpecialFolder.ApplicationData);

    public string ProgramData { get; } = Env.GetFolderPath(Env.SpecialFolder.CommonApplicationData);

    public string WindowsDirectory { get; } = Env.GetFolderPath(Env.SpecialFolder.Windows);

    public IReadOnlyList<string> ProtectedFolders { get; } =
    [
        Env.GetFolderPath(Env.SpecialFolder.UserProfile),
        Env.GetFolderPath(Env.SpecialFolder.MyDocuments),
        Env.GetFolderPath(Env.SpecialFolder.Desktop),
        Env.GetFolderPath(Env.SpecialFolder.MyPictures),
        Env.GetFolderPath(Env.SpecialFolder.MyMusic),
        Env.GetFolderPath(Env.SpecialFolder.MyVideos),
        Path.Combine(Env.GetFolderPath(Env.SpecialFolder.UserProfile), "Downloads"),
        Env.GetFolderPath(Env.SpecialFolder.LocalApplicationData),
        Env.GetFolderPath(Env.SpecialFolder.ApplicationData),
        Env.GetFolderPath(Env.SpecialFolder.CommonApplicationData),
        Env.GetFolderPath(Env.SpecialFolder.Windows),
        Env.GetFolderPath(Env.SpecialFolder.System),
        Env.GetFolderPath(Env.SpecialFolder.ProgramFiles),
        Env.GetFolderPath(Env.SpecialFolder.ProgramFilesX86),
    ];
}
