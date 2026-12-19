// Implementação própria do protocolo LocalSend v2 (localsend/protocol, Apache License 2.0).
// Nenhum código-fonte foi copiado; a atribuição está em THIRD-PARTY-NOTICES.md (BLOCO-26).
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Constantes, rotas e validações compartilhadas do protocolo LocalSend v2 (serve em HTTP; fala HTTP ou HTTPS com os peers).</summary>
public static class LanProtocol
{
    public const int DefaultPort = 53317;
    public const string MulticastAddress = "224.0.0.167";
    public const string ProtocolVersion = "2.0";
    public const string Scheme = "http";

    /// <summary>Padrão do LocalSend no celular: certificado próprio, identificado pelo fingerprint anunciado.</summary>
    public const string SecureScheme = "https";
    public const string ApiPrefix = "/api/localsend/v2";

    public const string InfoPath = ApiPrefix + "/info";
    public const string RegisterPath = ApiPrefix + "/register";
    public const string PrepareUploadPath = ApiPrefix + "/prepare-upload";
    public const string UploadPath = ApiPrefix + "/upload";
    public const string CancelPath = ApiPrefix + "/cancel";
    public const string DownloadPath = ApiPrefix + "/download";

    /// <summary>Catálogo de seeds (extensão do WinProvision; peers LocalSend comuns respondem 404).</summary>
    public const string SeedsPath = ApiPrefix + "/seeds";

    public const int MaxAnnouncementBytes = 1024;
    public const int MaxControlBodyBytes = 1024 * 1024;
    public const int MaxFilesPerSession = 256;
    public const int MaxFileNameLength = 255;
    public const long DefaultMaxFileBytes = 16L * 1024 * 1024 * 1024;

    private static readonly HashSet<string> ReservedNames = BuildReservedNames();

    /// <summary>Gera um fingerprint aleatório de 256 bits para identificar este nó na LAN.</summary>
    public static string NewFingerprint() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    /// <summary>
    /// Aceita apenas nomes de arquivo simples: sem separadores, sem <c>..</c>, sem caracteres inválidos do Windows,
    /// sem nomes reservados (CON, NUL, COM1...). Impede <i>path traversal</i> antes de qualquer escrita em disco.
    /// </summary>
    public static bool IsSafeFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > MaxFileNameLength)
            return false;
        if (name is "." or "..")
            return false;
        if (name.StartsWith(' ') || name.EndsWith(' ') || name.EndsWith('.'))
            return false;
        if (name.Contains('/') || name.Contains('\\') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;

        var dot = name.IndexOf('.');
        var stem = dot < 0 ? name : name[..dot];
        return !ReservedNames.Contains(stem);
    }

    /// <summary>Valida os campos de um peer (anúncio, registro ou resposta de <c>info</c>).</summary>
    public static OperationResult<LanDeviceInfo> ValidatePeer(LanDeviceInfo? info)
    {
        if (info is null)
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.InvalidArgument, "dispositivo LAN ausente.");
        if (string.IsNullOrWhiteSpace(info.Alias) || info.Alias.Length > 64)
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.InvalidArgument, "alias LAN inválido.");
        if (string.IsNullOrWhiteSpace(info.Version) || !info.Version.StartsWith("2.", StringComparison.Ordinal))
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.InvalidArgument, "versão de protocolo LAN não suportada.");
        if (info.Protocol is not (Scheme or SecureScheme))
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.InvalidArgument, "protocolo LAN não suportado.");
        if (string.IsNullOrWhiteSpace(info.Fingerprint) || info.Fingerprint.Length > 128)
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.InvalidArgument, "fingerprint LAN inválido.");
        if (info.Port is < 1 or > 65535)
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.InvalidArgument, "porta LAN inválida.");
        if (info.DeviceModel is { Length: > 64 } || info.DeviceType is { Length: > 32 })
            return OperationResults.Fail<LanDeviceInfo>(OperationErrorCode.InvalidArgument, "modelo de dispositivo LAN muito longo.");

        return OperationResults.Ok(info);
    }

    /// <summary>Base HTTP de um peer. IPv6 recebe colchetes.</summary>
    public static Uri BuildBaseUri(IPAddress address, int port, string scheme = Scheme)
    {
        var host = address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{address}]" : address.ToString();
        return new Uri($"{scheme}://{host}:{port}/");
    }

    private static HashSet<string> BuildReservedNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CON", "PRN", "AUX", "NUL" };
        for (var i = 1; i <= 9; i++)
        {
            names.Add($"COM{i}");
            names.Add($"LPT{i}");
        }
        return names;
    }
}
