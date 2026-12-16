// Porte adaptado de UniGetUI.Core.IconStore/IconDatabase.cs e dos ids de ícone de Package.GenerateIconId
// — Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI.
// Ver THIRD-PARTY-NOTICES.md. Base de ícones e capturas no formato do UniGetUI, baixada no máximo uma vez por dia e guardada em cache.
using System.Text.Json;

namespace WinProvision.Platform.Icons;

/// <summary>URLs do ícone e das capturas de um pacote.</summary>
public sealed record PackageMedia(string? IconUrl, IReadOnlyList<string> ScreenshotUrls);

public static class PackageMediaDatabase
{
    /// <summary>Endereço da base própria do WinProvision; enquanto for nulo, não há ícones nem capturas remotos.</summary>
    private static readonly Uri? DatabaseUrl = null;

    private const int MaxImageBytes = 8 * 1024 * 1024;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(24);
    private static readonly HttpClient Http = CreateClient();
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Dictionary<string, PackageMedia>? _entries;

    private static string CacheFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinProvision", "Cache", "package-media.json");

    /// <summary>Procura o pacote pelos mesmos ids que o UniGetUI usa. Sem rede nem cache, não devolve URLs.</summary>
    public static async Task<PackageMedia> FindAsync(string providerId, string packageId, string? source, CancellationToken cancellationToken = default)
    {
        var entries = await LoadAsync(cancellationToken).ConfigureAwait(false);
        string? icon = null;
        IReadOnlyList<string> screenshots = [];
        foreach (var key in LookupIds(providerId, packageId, source))
        {
            if (!entries.TryGetValue(key, out var media))
                continue;
            icon ??= media.IconUrl;
            if (screenshots.Count == 0)
                screenshots = media.ScreenshotUrls;
        }

        return new PackageMedia(icon, screenshots);
    }

    /// <summary>Baixa uma imagem HTTPS com limite de tamanho; nulo quando falhar.</summary>
    public static async Task<byte[]?> DownloadImageAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;

        try
        {
            using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxImageBytes)
                return null;

            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return bytes.Length <= MaxImageBytes ? bytes : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>Tamanho informado pelo servidor do instalador (HEAD); nulo quando desconhecido.</summary>
    public static async Task<long?> ContentLengthAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, uri);
            using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? response.Content.Headers.ContentLength : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    public static IReadOnlyList<string> LookupIds(string providerId, string packageId, string? source)
    {
        ArgumentNullException.ThrowIfNull(providerId);
        ArgumentNullException.ThrowIfNull(packageId);

        var (manager, iconId) = providerId switch
        {
            "winget" => ("Winget", source == "msstore" || !packageId.Contains('.', StringComparison.Ordinal)
                ? packageId
                : packageId[(packageId.IndexOf('.', StringComparison.Ordinal) + 1)..]),
            "choco" => ("Chocolatey", packageId
                .Replace(".install", "", StringComparison.OrdinalIgnoreCase)
                .Replace(".portable", "", StringComparison.OrdinalIgnoreCase)),
            "winps" => ("PowerShell", packageId),
            "pwsh" => ("PowerShell7", packageId),
            _ => (providerId, packageId),
        };

        iconId = iconId.ToLowerInvariant()
            .Replace('_', '-').Replace('.', '-').Replace(' ', '-').Replace('/', '-').Replace(',', '-');

        return manager == "Winget"
            ? [manager + "." + packageId, packageId, iconId]
            : [manager + "." + packageId, iconId];
    }

    public static Dictionary<string, PackageMedia> Parse(ReadOnlyMemory<byte> json)
    {
        var entries = new Dictionary<string, PackageMedia>(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("icons_and_screenshots", out var packages))
            return entries;

        foreach (var package in packages.EnumerateObject())
        {
            var icon = package.Value.TryGetProperty("icon", out var value) ? value.GetString() : null;
            var images = new List<string>();
            if (package.Value.TryGetProperty("images", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var image in list.EnumerateArray())
                {
                    if (image.GetString() is { Length: > 0 } url)
                        images.Add(url);
                }
            }

            entries[package.Name] = new PackageMedia(string.IsNullOrEmpty(icon) ? null : icon, images);
        }

        return entries;
    }

    private static async Task<Dictionary<string, PackageMedia>> LoadAsync(CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_entries is not null)
                return _entries;

            if (DatabaseUrl is not { } databaseUrl)
                return [];

            var file = CacheFile;
            if (!File.Exists(file) || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > RefreshInterval)
            {
                try
                {
                    var bytes = await Http.GetByteArrayAsync(databaseUrl, cancellationToken).ConfigureAwait(false);
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    await File.WriteAllBytesAsync(file + ".tmp", bytes, cancellationToken).ConfigureAwait(false);
                    File.Move(file + ".tmp", file, overwrite: true);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
                {
                    // Sem rede: usa o cache antigo, se houver.
                }
            }

            if (!File.Exists(file))
                return [];

            _entries = Parse(await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false));
            return _entries;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return [];
        }
        finally
        {
            Gate.Release();
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WinProvision-Store");
        return client;
    }
}
