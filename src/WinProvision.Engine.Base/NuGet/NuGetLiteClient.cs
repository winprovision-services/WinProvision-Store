using System.Text.Json;
using System.Xml;
using WinProvision.Contracts.Operations;
using WinProvision.Engine.Base.Versioning;

namespace WinProvision.Engine.Base.NuGet;

/// <summary>The three NuGet feed shapes the lite client understands.</summary>
public enum NuGetFeedKind
{
    /// <summary>A folder containing <c>{id}.{version}.nupkg</c> files.</summary>
    LocalFolder = 0,

    /// <summary>OData V2 feed (for example nuget.org/api/v2): <c>FindPackagesById()</c>.</summary>
    V2 = 1,

    /// <summary>V3 feed: service index → PackageBaseAddress flat container.</summary>
    V3 = 2
}

/// <summary>A feed location and its shape.</summary>
public sealed record NuGetFeed(string Location, NuGetFeedKind Kind);

/// <summary>
/// Lightweight NuGet client: lists the available versions of a package from a V3 feed, a V2 feed or a local folder.
/// It does not download packages (that is the Core download service's job) and does not hold feed credentials.
/// The HTTP client is injected so tests can use a fake handler and no network.
/// </summary>
public sealed class NuGetLiteClient
{
    private const string V2DataServicesNamespace = "http://schemas.microsoft.com/ado/2007/08/dataservices";
    private const string PackageBaseAddressType = "PackageBaseAddress/3.0.0";

    private readonly HttpClient _http;

    public NuGetLiteClient(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _http = httpClient;
    }

    /// <summary>Returns the package's versions, highest first. Fails with <see cref="OperationErrorCode.InvalidArgument"/> for a malformed id.</summary>
    public async Task<OperationResult<IReadOnlyList<string>>> GetVersionsAsync(
        NuGetFeed feed,
        string packageId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(feed);

        if (!IsValidPackageId(packageId))
            return OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.InvalidArgument, $"Invalid NuGet package id '{packageId}'.");

        try
        {
            var versions = feed.Kind switch
            {
                NuGetFeedKind.LocalFolder => ReadLocalFolder(feed.Location, packageId),
                NuGetFeedKind.V2 => await ReadV2Async(feed.Location, packageId, cancellationToken).ConfigureAwait(false),
                NuGetFeedKind.V3 => await ReadV3Async(feed.Location, packageId, cancellationToken).ConfigureAwait(false),
                _ => null
            };

            if (versions is null)
                return OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.InvalidArgument, $"Unsupported NuGet feed kind '{feed.Kind}'.");

            return OperationResults.Ok<IReadOnlyList<string>>(VersionComparer.SortDescending(versions));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OperationResults.Cancelled<IReadOnlyList<string>>();
        }
        catch (HttpRequestException ex)
        {
            return OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.NetworkUnavailable, ex.Message);
        }
        catch (TaskCanceledException ex)
        {
            // HttpClient timeouts surface as TaskCanceledException without a cancelled caller token.
            return OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.Timeout, ex.Message);
        }
        catch (IOException ex)
        {
            return OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.CatalogError, ex.Message);
        }
        catch (JsonException ex)
        {
            return OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.CatalogError, $"Malformed NuGet JSON: {ex.Message}");
        }
        catch (XmlException ex)
        {
            return OperationResults.Fail<IReadOnlyList<string>>(OperationErrorCode.CatalogError, $"Malformed NuGet XML: {ex.Message}");
        }
    }

    /// <summary>NuGet ids: letters, digits, dots, dashes and underscores, starting with a letter or digit.</summary>
    public static bool IsValidPackageId(string? packageId)
    {
        if (string.IsNullOrEmpty(packageId) || !char.IsLetterOrDigit(packageId[0]))
            return false;

        foreach (var ch in packageId)
        {
            if (!(char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_'))
                return false;
        }

        return true;
    }

    private static List<string>? ReadLocalFolder(string folder, string packageId)
    {
        if (!Directory.Exists(folder))
            return null;

        var prefix = packageId + ".";
        var versions = new List<string>();
        foreach (var file in Directory.EnumerateFiles(folder, prefix + "*.nupkg"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var candidate = name[prefix.Length..];

            // The id could be a prefix of another id ("Foo" vs "Foo.Bar"); a version must start with a digit.
            if (candidate.Length > 0 && char.IsAsciiDigit(candidate[0]))
                versions.Add(candidate);
        }

        return versions;
    }

    private async Task<IEnumerable<string>> ReadV2Async(string baseUrl, string packageId, CancellationToken cancellationToken)
    {
        var url = $"{baseUrl.TrimEnd('/')}/FindPackagesById()?id='{packageId}'";
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        // Streamed: each <d:Version> is read as it arrives, so the feed body is never buffered whole.
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            Async = true,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null
        });

        var versions = new List<string>();
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            if (reader.NodeType == XmlNodeType.Element
                && reader.LocalName == "Version"
                && reader.NamespaceURI == V2DataServicesNamespace)
            {
                var text = await reader.ReadElementContentAsStringAsync().ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(text))
                    versions.Add(text.Trim());
            }
        }

        return versions;
    }

    private async Task<IEnumerable<string>> ReadV3Async(string serviceIndexUrl, string packageId, CancellationToken cancellationToken)
    {
        var index = await GetJsonAsync(serviceIndexUrl, NuGetLiteJsonContext.Default.NuGetServiceIndex, cancellationToken).ConfigureAwait(false);

        var baseAddress = index?.Resources?
            .FirstOrDefault(r => string.Equals(r.Type, PackageBaseAddressType, StringComparison.Ordinal))?.Id;

        if (string.IsNullOrWhiteSpace(baseAddress))
            return [];

        var listingUrl = $"{baseAddress.TrimEnd('/')}/{packageId.ToLowerInvariant()}/index.json";
        var listing = await GetJsonAsync(listingUrl, NuGetLiteJsonContext.Default.NuGetVersionIndex, cancellationToken).ConfigureAwait(false);

        return listing?.Versions ?? [];
    }

    private async Task<T?> GetJsonAsync<T>(string url, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
        where T : class
    {
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync(stream, typeInfo, cancellationToken).ConfigureAwait(false);
    }
}
