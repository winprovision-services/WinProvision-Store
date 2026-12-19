using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Security;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Identidade deste nó na LAN (dados que aparecem em anúncios e em <c>/info</c>).</summary>
public sealed record LanNodeIdentity(string Alias, string DeviceModel, string DeviceType, string Fingerprint)
{
    public static LanNodeIdentity Create(string alias, string deviceModel) =>
        new(alias, deviceModel, "desktop", LanProtocol.NewFingerprint());

    /// <summary>Nó que recebe em HTTPS: certificado próprio, e o fingerprint anunciado é o SHA-256 dele.</summary>
    /// <remarks>
    /// Com <paramref name="path"/> e <paramref name="protector"/>, o certificado é guardado cifrado e reaproveitado:
    /// os outros dispositivos continuam reconhecendo este depois de reiniciar. Falha de leitura ou escrita gera um novo.
    /// </remarks>
    public static LanNodeIdentity CreateSecure(string alias, string deviceModel, string? path = null, IDataProtector? protector = null)
    {
        // Fora da thread STA da interface: o CryptoAPI ali trava a inicialização antes da janela.
        var certificate = Task.Run(() => LoadOrCreateCertificate(path, protector)).GetAwaiter().GetResult();
        return new(alias, deviceModel, "desktop", certificate.GetCertHashString(HashAlgorithmName.SHA256)) { Certificate = certificate };
    }

    /// <summary>Quando presente, o servidor atende TLS (além de HTTP) e os anúncios dizem <c>https</c>.</summary>
    public X509Certificate2? Certificate { get; init; }

    private static X509Certificate2 LoadOrCreateCertificate(string? path, IDataProtector? protector)
    {
        if (path is null || protector is null)
            return Load(CreatePfx());

        try
        {
            if (File.Exists(path) && protector.Unprotect(File.ReadAllBytes(path)) is { IsSuccess: true, Value: { } saved })
                return Load(saved);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
        }

        var pfx = CreatePfx();
        try
        {
            if (protector.Protect(pfx) is { IsSuccess: true, Value: { } sealedPfx })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                File.WriteAllBytes(path, sealedPfx);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return Load(pfx);
    }

    // O TLS do Windows não aceita chave efêmera: sempre carrega por PKCS#12.
    private static X509Certificate2 Load(byte[] pfx) => X509CertificateLoader.LoadPkcs12(pfx, null);

    private static byte[] CreatePfx()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=WinProvision LAN", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        return generated.Export(X509ContentType.Pfx);
    }

    public LanDeviceInfo ToInfo(int port, bool download, bool? announce = null) =>
        new(Alias, LanProtocol.ProtocolVersion, DeviceModel, DeviceType, Fingerprint, port,
            Certificate is null ? LanProtocol.Scheme : LanProtocol.SecureScheme, download, announce);
}

/// <summary>Objeto <c>info</c> do protocolo (anúncio UDP, <c>register</c> e <c>info</c>).</summary>
public sealed record LanDeviceInfo(
    [property: JsonPropertyName("alias")] string Alias,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("deviceModel")] string DeviceModel,
    [property: JsonPropertyName("deviceType")] string DeviceType,
    [property: JsonPropertyName("fingerprint")] string Fingerprint,
    [property: JsonPropertyName("port")] int Port,
    [property: JsonPropertyName("protocol")] string Protocol,
    [property: JsonPropertyName("download")] bool Download,
    [property: JsonPropertyName("announce")] bool? Announce);

/// <summary>Entrada do manifesto de <c>prepare-upload</c>. O SHA-256 é opcional no protocolo; o WinProvision sempre o envia.</summary>
public sealed record LanFileManifestEntry(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("fileType")] string FileType,
    [property: JsonPropertyName("sha256")] string? Sha256);

public sealed record LanPrepareUploadRequest(
    [property: JsonPropertyName("info")] LanDeviceInfo? Info,
    [property: JsonPropertyName("files")] Dictionary<string, LanFileManifestEntry>? Files);

public sealed record LanPrepareUploadResponse(
    [property: JsonPropertyName("sessionId")] string SessionId,
    [property: JsonPropertyName("files")] Dictionary<string, string> Files);

/// <summary>Arquivo disponível para download no modo Seed (instalador em cache).</summary>
public sealed record LanSeedFile(string FileId, string FileName, string FullPath, long Size, string Sha256);

/// <summary>Descrição esperada de um arquivo semeado; o download só é aceito se bater com ela.</summary>
public sealed record LanSeedDescriptor(string FileId, string FileName, long Size, string Sha256);

/// <summary>Pedido de recebimento à espera de aceite: quem envia e o que será gravado.</summary>
public sealed record LanIncomingRequest(string Alias, string Address, IReadOnlyList<LanIncomingFile> Files);

public sealed record LanIncomingFile(string FileName, long Size);

public sealed record LanSendResult(string SessionId, int FilesSent);

/// <summary>
/// Entrada do catálogo de seeds (<c>GET /seeds</c>, extensão do WinProvision). Não expõe caminho local:
/// apenas identificador, nome, tamanho e SHA-256 do arquivo que o peer disponibiliza.
/// </summary>
public sealed record LanSeedCatalogEntry(
    [property: JsonPropertyName("fileId")] string FileId,
    [property: JsonPropertyName("fileName")] string FileName,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("sha256")] string Sha256);

/// <summary>Corpo das respostas de erro, no formato do LocalSend.</summary>
internal sealed record LanErrorResponse([property: JsonPropertyName("message")] string Message);

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LanDeviceInfo))]
[JsonSerializable(typeof(LanPrepareUploadRequest))]
[JsonSerializable(typeof(LanPrepareUploadResponse))]
[JsonSerializable(typeof(LanSeedCatalogEntry[]))]
[JsonSerializable(typeof(LanErrorResponse))]
internal sealed partial class LanJsonContext : JsonSerializerContext
{
}
