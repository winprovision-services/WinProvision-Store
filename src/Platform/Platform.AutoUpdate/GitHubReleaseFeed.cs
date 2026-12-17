using System.Net;
using System.Text.Json;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Updates;
using WinProvision.Core.Tools;

namespace WinProvision.Platform.AutoUpdate;

/// <summary>Resposta de uma consulta ao release. Com <see cref="NotModified"/>, o chamador reutiliza o cache.</summary>
public sealed record ReleaseFetch(bool NotModified, AppRelease? Release, string? ETag);

/// <summary>Fonte do release mais recente do WinProvision.</summary>
public interface IReleaseFeed
{
    /// <param name="etag">ETag da última resposta guardada; enviado como <c>If-None-Match</c>.</param>
    Task<OperationResult<ReleaseFetch>> FetchLatestAsync(string? etag, CancellationToken cancellationToken = default);
}

/// <summary>
/// Consulta <c>releases/latest</c> da API do GitHub com cache por <c>ETag</c> (resposta 304 não consome cota nem banda).
/// Um release só é aceito com o anexo <c>WinProvisionStore-X.Y.Z-x64.msi</c> e o SHA-256 no anexo de mesmo nome
/// terminado em <c>.sha256</c>; sem o
/// hash o release é entregue com <see cref="AppRelease.Sha256"/> nulo e a instalação é recusada.
/// </summary>
public sealed class GitHubReleaseFeed(
    HttpClient http,
    Uri latestReleaseUrl,
    Func<CancellationToken, Task<bool>>? includePrerelease = null) : IReleaseFeed
{
    /// <summary>Repositório oficial, usado quando nenhuma URL foi configurada.</summary>
    public const string DefaultUrl = "https://api.github.com/repos/winprovision-services/WinProvision-Store/releases/latest";

    private const string InstallerPrefix = "WinProvisionStore-";
    private const string InstallerSuffix = "-x64.msi";
    private const string ChecksumSuffix = ".sha256";
    public const int MaxMetadataBytes = 1024 * 1024;
    private const int MaxListBytes = 4 * MaxMetadataBytes;
    private const string LatestSuffix = "/releases/latest";
    private const int MaxChecksumBytes = 4096;

    public async Task<OperationResult<ReleaseFetch>> FetchLatestAsync(string? etag, CancellationToken cancellationToken = default)
    {
        // Pré-lançamentos não aparecem em "latest": nesse caso consulta a lista. Outras URLs são usadas como estão.
        var list = latestReleaseUrl.AbsoluteUri.EndsWith(LatestSuffix, StringComparison.OrdinalIgnoreCase)
            && includePrerelease is not null && await includePrerelease(cancellationToken).ConfigureAwait(false);
        var url = list ? new Uri(latestReleaseUrl.AbsoluteUri[..^"/latest".Length] + "?per_page=20") : latestReleaseUrl;

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("WinProvision-AutoUpdate");
        if (!string.IsNullOrEmpty(etag))
            request.Headers.TryAddWithoutValidation("If-None-Match", etag);

        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotModified)
                return OperationResults.Ok(new ReleaseFetch(NotModified: true, Release: null, ETag: etag));

            if (!response.IsSuccessStatusCode)
                return OperationResults.Fail<ReleaseFetch>(OperationErrorCode.NetworkUnavailable,
                    $"o serviço de releases respondeu HTTP {(int)response.StatusCode}.");

            var bytes = await ReadLimitedAsync(response, list ? MaxListBytes : MaxMetadataBytes, cancellationToken).ConfigureAwait(false);
            var dto = list
                ? Newest(JsonSerializer.Deserialize(bytes, AutoUpdateJsonContext.Default.GitHubReleaseDtoArray))
                : JsonSerializer.Deserialize(bytes, AutoUpdateJsonContext.Default.GitHubReleaseDto);
            if (dto?.TagName is not { Length: > 0 } tag)
                return OperationResults.Fail<ReleaseFetch>(OperationErrorCode.CatalogError, "release sem tag_name.");

            var assets = dto.Assets ?? [];
            var binary = assets.FirstOrDefault(IsInstaller);
            if (binary?.BrowserDownloadUrl is not { Length: > 0 } binaryUrl || !Uri.TryCreate(binaryUrl, UriKind.Absolute, out var downloadUri))
                return OperationResults.Fail<ReleaseFetch>(OperationErrorCode.CatalogError, "release sem o instalador MSI.");

            var checksum = assets.FirstOrDefault(a => string.Equals(a.Name, binary.Name + ChecksumSuffix, StringComparison.OrdinalIgnoreCase));
            var sha256 = checksum?.BrowserDownloadUrl is { Length: > 0 } shaUrl
                ? await FetchChecksumAsync(shaUrl, cancellationToken).ConfigureAwait(false)
                : null;

            var release = new AppRelease(tag.TrimStart('v', 'V'), downloadUri, sha256, binary.Size, dto.Body);
            return OperationResults.Ok(new ReleaseFetch(NotModified: false, Release: release, ETag: response.Headers.ETag?.ToString()));
        }
        catch (HttpRequestException ex)
        {
            return OperationResults.Fail<ReleaseFetch>(OperationErrorCode.NetworkUnavailable, $"falha ao consultar releases: {ex.Message}");
        }
        catch (JsonException ex)
        {
            return OperationResults.Fail<ReleaseFetch>(OperationErrorCode.CatalogError, $"resposta de release inválida: {ex.Message}");
        }
    }

    private static bool IsInstaller(GitHubAssetDto asset) => asset.Name is { } name
        && name.StartsWith(InstallerPrefix, StringComparison.OrdinalIgnoreCase)
        && name.EndsWith(InstallerSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>A maior versão da lista que tem instalador; rascunhos ficam de fora.</summary>
    private static GitHubReleaseDto? Newest(GitHubReleaseDto[]? releases) => releases?
        .Where(r => !r.Draft && r.Assets?.Any(IsInstaller) == true)
        .MaxBy(r => System.Version.TryParse(r.TagName?.TrimStart('v', 'V'), out var version) ? version : new System.Version(0, 0));

    private async Task<string?> FetchChecksumAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return null;

        using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return null;

        var bytes = await ReadLimitedAsync(response, MaxChecksumBytes, cancellationToken).ConfigureAwait(false);
        var text = System.Text.Encoding.UTF8.GetString(bytes);
        var token = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return FileHashing.IsSha256Hex(token) ? token!.ToLowerInvariant() : null;
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, int limit, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is { } declared && declared > limit)
            throw new HttpRequestException($"resposta acima do limite de {limit} bytes.");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > limit)
                throw new HttpRequestException($"resposta acima do limite de {limit} bytes.");

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}

/// <summary>
/// Usado quando a URL de releases não foi configurada. Falha com instrução clara em vez de inventar um repositório.
/// </summary>
public sealed class UnconfiguredReleaseFeed : IReleaseFeed
{
    public Task<OperationResult<ReleaseFetch>> FetchLatestAsync(string? etag, CancellationToken cancellationToken = default) =>
        Task.FromResult(OperationResults.Fail<ReleaseFetch>(OperationErrorCode.NotSupported,
            "URL de releases não configurada: defina a variável de ambiente WINPROVISION_RELEASE_API ou a configuração update.releaseApiUrl com a URL HTTPS de releases/latest."));
}
