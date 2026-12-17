// Resolução de Product ID por package family name derivada de UniGetUI.PackageEngine.Managers.MicrosoftStore/Internal/MicrosoftStoreCatalog.cs (LookupProductId, BuildFamilyLookupUrl, ParseFamilyLookupResponse, DownloadString).
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI/blob/main/LICENSE
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using WinProvision.Providers.MicrosoftStore.Interop;

namespace WinProvision.Providers.MicrosoftStore.Catalog;

/// <summary>
/// Descobre o Product ID da Store (<c>9...</c>) de um app MSIX a partir do package family name, pelo catálogo público
/// <c>displaycatalog.mp.microsoft.com</c>. <c>store updates</c> lista só o nome, e sem o ID a atualização não tem como ser pedida.
/// Resultados (inclusive "não existe") ficam em cache por <see cref="NotFoundLifetime"/>; falhas de rede, por <see cref="FailureLifetime"/>.
/// Usa <see cref="JsonNode"/> (sem reflexão), compatível com NativeAOT.
/// </summary>
public sealed class StoreProductIdLookup
{
    private const int MaxConcurrentDownloads = 4;
    internal static readonly TimeSpan FoundLifetime = TimeSpan.FromHours(6);
    internal static readonly TimeSpan NotFoundLifetime = TimeSpan.FromHours(6);
    internal static readonly TimeSpan FailureLifetime = TimeSpan.FromMinutes(30);

    private static readonly Lazy<HttpClient> SharedHttpClient = new(() => new HttpClient { Timeout = TimeSpan.FromSeconds(12) });

    private readonly ConcurrentDictionary<string, (string? ProductId, DateTimeOffset Expires)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(MaxConcurrentDownloads, MaxConcurrentDownloads);
    private readonly Func<Uri, CancellationToken, Task<string?>> _download;
    private readonly TimeProvider _clock;

    /// <param name="download">Baixa a URL e devolve o corpo, ou nulo no 404. Padrão: HTTP real; substituível nos testes.</param>
    public StoreProductIdLookup(Func<Uri, CancellationToken, Task<string?>>? download = null, TimeProvider? clock = null)
    {
        _download = download ?? DownloadStringAsync;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Product ID do app, ou nulo quando o catálogo não o conhece, não responde ou o chamador cancela.</summary>
    public async Task<string?> LookupAsync(string packageFamilyName, CancellationToken cancellationToken = default)
    {
        if (!StoreIdentity.IsPackageFamilyName(packageFamilyName))
            return null;

        var family = packageFamilyName.Trim();
        var now = _clock.GetUtcNow();
        if (_cache.TryGetValue(family, out var cached) && cached.Expires > now)
            return cached.ProductId;

        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var json = await _download(BuildUrl(family), cancellationToken).ConfigureAwait(false);
                var productId = json is null ? null : ParseResponse(json);
                _cache[family] = (productId, now + (productId is null ? NotFoundLifetime : FoundLifetime));
                return productId;
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            _cache[family] = (null, now + FailureLifetime);
            return null;
        }
    }

    internal static Uri BuildUrl(string packageFamilyName)
    {
        var locale = CultureInfo.CurrentUICulture.Name;
        if (string.IsNullOrWhiteSpace(locale))
            locale = "en-US";

        // "IV" (região invariante, p.ex. com InvariantGlobalization) não é mercado: o catálogo responde vazio.
        var market = "US";
        try
        {
            var region = RegionInfo.CurrentRegion.TwoLetterISORegionName;
            if (region.Length == 2 && region.All(char.IsAsciiLetter) && !region.Equals("IV", StringComparison.OrdinalIgnoreCase))
                market = region.ToUpperInvariant();
        }
        catch (ArgumentException)
        {
        }

        return new Uri(
            $"https://displaycatalog.mp.microsoft.com/v7.0/products/lookup?alternateId=PackageFamilyName&value={Uri.EscapeDataString(packageFamilyName)}&market={Uri.EscapeDataString(market)}&languages={Uri.EscapeDataString(locale)}&fieldsTemplate=browse");
    }

    /// <summary>Primeiro <c>Products[].ProductId</c> válido do JSON do catálogo; nulo se ilegível ou vazio.</summary>
    internal static string? ParseResponse(string json)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }

        if (root?["Products"] is not JsonArray products)
            return null;

        foreach (var product in products)
        {
            if (product is JsonObject obj
                && obj["ProductId"] is JsonValue value
                && value.TryGetValue<string>(out var productId)
                && StoreIdentity.IsProductId(productId))
            {
                return productId.Trim().ToUpperInvariant();
            }
        }

        return null;
    }

    private static async Task<string?> DownloadStringAsync(Uri url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await SharedHttpClient.Value.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }
}
