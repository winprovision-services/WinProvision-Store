using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinProvision.Platform.AutoUpdate;

/// <summary>Uma linha do histórico de atualizações automáticas de pacotes.</summary>
public sealed record AutoUpdateHistoryEntry(
    DateTimeOffset At,
    string ProviderId,
    string PackageId,
    string Name,
    string FromVersion,
    string Status,
    string? Message);

/// <summary>Documento de <c>autoupdate-history.json</c>.</summary>
public sealed record AutoUpdateHistoryDocument(int SchemaVersion, List<AutoUpdateHistoryEntry> Entries);

/// <summary>Estado em cache da última consulta ao release. <see cref="ETag"/> permite responder 304 sem baixar o JSON.</summary>
public sealed partial record ReleaseCacheDocument(
    int SchemaVersion,
    string? ETag,
    string Version,
    string DownloadUrl,
    string? Sha256,
    long? SizeBytes,
    string? Notes = null);

/// <summary>Subconjunto do payload de <c>GET /repos/{dono}/{repo}/releases/latest</c> usado pelo WinProvision.</summary>
public sealed record GitHubReleaseDto(
    [property: JsonPropertyName("tag_name")] string? TagName,
    [property: JsonPropertyName("assets")] List<GitHubAssetDto>? Assets,
    [property: JsonPropertyName("body")] string? Body = null,
    [property: JsonPropertyName("draft")] bool Draft = false);

/// <summary>Um anexo do release.</summary>
public sealed record GitHubAssetDto(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("browser_download_url")] string? BrowserDownloadUrl,
    [property: JsonPropertyName("size")] long? Size);

/// <summary>
/// Contexto source-generated: serialização sem reflexão, compatível com NativeAOT. Todo tipo serializado precisa
/// estar listado aqui.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AutoUpdateHistoryDocument))]
[JsonSerializable(typeof(ReleaseCacheDocument))]
[JsonSerializable(typeof(GitHubReleaseDto))]
[JsonSerializable(typeof(GitHubReleaseDto[]))]
public sealed partial class AutoUpdateJsonContext : JsonSerializerContext
{
}
