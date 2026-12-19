using System.Text.Json.Serialization;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Identidade deste nó na LAN (dados que aparecem em anúncios e em <c>/info</c>).</summary>
public sealed record LanNodeIdentity(string Alias, string DeviceModel, string DeviceType, string Fingerprint)
{
    public static LanNodeIdentity Create(string alias, string deviceModel) =>
        new(alias, deviceModel, "desktop", LanProtocol.NewFingerprint());

    public LanDeviceInfo ToInfo(int port, bool download, bool? announce = null) =>
        new(Alias, LanProtocol.ProtocolVersion, DeviceModel, DeviceType, Fingerprint, port, LanProtocol.Scheme, download, announce);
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

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LanDeviceInfo))]
[JsonSerializable(typeof(LanPrepareUploadRequest))]
[JsonSerializable(typeof(LanPrepareUploadResponse))]
[JsonSerializable(typeof(LanSeedCatalogEntry[]))]
internal sealed partial class LanJsonContext : JsonSerializerContext
{
}
