using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace WinProvision.Core.Security;

/// <summary>
/// Confere a assinatura Authenticode de um arquivo com <c>WinVerifyTrust</c> (sem consulta de revogação na rede) e o
/// publicador do certificado. Usado antes de executar um binário que não vem de <c>Tools/</c>.
/// </summary>
public static unsafe partial class AuthenticodeVerifier
{
    private const uint WtdUiNone = 2;
    private const uint WtdChoiceFile = 1;
    private const uint WtdStateActionVerify = 1;
    private const uint WtdStateActionClose = 2;
    private const uint WtdCacheOnlyUrlRetrieval = 0x1000;

    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    public static bool IsSignedBy(string path, string organization)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(organization);

        if (!File.Exists(path) || !HasValidSignature(path))
            return false;

        try
        {
#pragma warning disable SYSLIB0057 // Não há substituto em X509CertificateLoader para ler o signatário de um PE.
            using var certificate = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            return certificate.Subject.Contains($"O=\"{organization}\"", StringComparison.Ordinal);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static bool HasValidSignature(string path)
    {
        fixed (char* filePath = path)
        {
            var file = new FileInfoData { Size = (uint)sizeof(FileInfoData), FilePath = filePath };
            var data = new TrustData
            {
                Size = (uint)sizeof(TrustData),
                UiChoice = WtdUiNone,
                UnionChoice = WtdChoiceFile,
                File = &file,
                StateAction = WtdStateActionVerify,
                ProviderFlags = WtdCacheOnlyUrlRetrieval
            };
            var action = GenericVerifyV2;
            var result = WinVerifyTrust(-1, &action, &data);
            data.StateAction = WtdStateActionClose;
            _ = WinVerifyTrust(-1, &action, &data);
            return result == 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoData
    {
        public uint Size;
        public char* FilePath;
        public nint FileHandle;
        public Guid* KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint PolicyCallbackData;
        public nint SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public FileInfoData* File;
        public uint StateAction;
        public nint StateData;
        public nint UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public nint SignatureSettings;
    }

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(nint window, Guid* action, TrustData* data);
}
