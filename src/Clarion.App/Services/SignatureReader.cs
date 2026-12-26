using System.Runtime.InteropServices;
using Clarion.Core.Security;

namespace Clarion.App.Services;

/// <summary>
/// Confere a assinatura digital de um arquivo com o próprio Windows (WinVerifyTrust). Não abre janela,
/// não executa o arquivo e não usa a internet.
/// </summary>
public static unsafe partial class SignatureReader
{
    private const uint UiNone = 2;
    private const uint RevokeNone = 0;
    private const uint ChoiceFile = 1;
    private const uint ActionVerify = 1;
    private const uint ActionClose = 2;
    private const uint CacheOnly = 0x1000;

    private static readonly Guid s_authenticode = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    public static SignatureState Read(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            fixed (char* file = path)
            {
                var info = new FileInfoData { Size = (uint)sizeof(FileInfoData), Path = file };
                var data = new TrustData
                {
                    Size = (uint)sizeof(TrustData),
                    UiChoice = UiNone,
                    RevocationChecks = RevokeNone,
                    UnionChoice = ChoiceFile,
                    File = &info,
                    StateAction = ActionVerify,
                    ProviderFlags = CacheOnly,
                };
                var action = s_authenticode;
                var result = WinVerifyTrust(-1, &action, &data);
                data.StateAction = ActionClose;
                _ = WinVerifyTrust(-1, &action, &data);
                return Translate((uint)result);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return SignatureState.Unknown;
        }
    }

    private static SignatureState Translate(uint result) => result switch
    {
        0 => SignatureState.Trusted,
        0x80096010 => SignatureState.Broken, // o conteúdo não bate com a assinatura
        0x800B0100 or 0x800B0001 or 0x800B0003 => SignatureState.None, // sem assinatura ou tipo que não tem
        0x800B0109 or 0x800B0111 or 0x800B010C => SignatureState.None, // assinante desconhecido ou recusado
        _ => SignatureState.Unknown,
    };

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(nint window, Guid* action, TrustData* data);

    // WINTRUST_FILE_INFO
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoData
    {
        public uint Size;
        public char* Path;
        public nint Handle;
        public Guid* KnownSubject;
    }

    // WINTRUST_DATA
    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint PolicyCallback;
        public nint SipClient;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public FileInfoData* File;
        public uint StateAction;
        public nint StateData;
        public char* UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public nint SignatureSettings;
    }
}
