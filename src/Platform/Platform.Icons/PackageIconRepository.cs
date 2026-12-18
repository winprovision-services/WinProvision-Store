// Repositório de ícones do WinProvision (índice v3 no CDN). Baixa o índice no máximo uma vez por dia e cada ícone
// só quando pedido, guardando-o no BoundedIconCache. Nenhum identificador de pacote é enviado ao servidor além do
// nome do próprio arquivo de ícone.
using System.Text.Json;

namespace WinProvision.Platform.Icons;

public sealed class PackageIconRepository : IDisposable
{
    public static readonly Uri DefaultBaseUrl = new("https://cdn.winprovisionstore.com.br/v3/");

    private const int MaxIndexBytes = 8 * 1024 * 1024;
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(5);

    private readonly BoundedIconCache _cache;
    private readonly string _indexFile;
    private readonly Uri _baseUrl;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PackageIconIndex? _index;
    private DateTime _retryAfter;

    public PackageIconRepository(BoundedIconCache cache, string indexFile, HttpMessageHandler? handler = null, Uri? baseUrl = null)
    {
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        ArgumentException.ThrowIfNullOrWhiteSpace(indexFile);
        _indexFile = indexFile;
        _baseUrl = baseUrl ?? DefaultBaseUrl;
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(30);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("WinProvision-Store");
    }

    /// <summary>Caminho local do ícone do pacote; nulo quando não há ícone ou não há rede.</summary>
    public async Task<string?> GetPathAsync(string providerId, string packageId, string? source, CancellationToken cancellationToken = default)
    {
        var index = await LoadIndexAsync(cancellationToken).ConfigureAwait(false);
        var relative = index?.Find(providerId, packageId, source);
        if (relative is null)
            return null;

        // O nome do arquivo leva o hash do conteúdo: o que já está em cache nunca fica desatualizado.
        return _cache.TryGetPath(relative) ?? await DownloadFileAsync(relative, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Caminho local de um arquivo do CDN fora do índice de pacotes (ex.: ícones do Office). O nome não leva hash,
    /// então baixa de novo para pegar uma troca no CDN; o cache só serve quando o download falha.
    /// </summary>
    public async Task<string?> GetFileAsync(string relative, CancellationToken cancellationToken = default) =>
        await DownloadFileAsync(relative, cancellationToken).ConfigureAwait(false) ?? _cache.TryGetPath(relative);

    private async Task<string?> DownloadFileAsync(string relative, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync(new Uri(_baseUrl, relative), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > _cache.MaxEntryBytes)
                return null;

            await using var content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var stored = await _cache.StoreAsync(relative, content, cancellationToken).ConfigureAwait(false);
            return stored.IsSuccess ? stored.Value : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }

    private async Task<PackageIconIndex?> LoadIndexAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_index is not null || DateTime.UtcNow < _retryAfter)
                return _index;

            if (!File.Exists(_indexFile) || DateTime.UtcNow - File.GetLastWriteTimeUtc(_indexFile) > RefreshInterval)
                await DownloadIndexAsync(cancellationToken).ConfigureAwait(false);

            if (File.Exists(_indexFile))
                _index = PackageIconIndex.Parse(await File.ReadAllBytesAsync(_indexFile, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Arquivo corrompido ou inacessível: descarta para baixar de novo na próxima tentativa.
            try { File.Delete(_indexFile); }
            catch (Exception delete) when (delete is IOException or UnauthorizedAccessException) { }
        }
        finally
        {
            if (_index is null && DateTime.UtcNow >= _retryAfter)
                _retryAfter = DateTime.UtcNow + RetryInterval;
            _gate.Release();
        }

        return _index;
    }

    private async Task DownloadIndexAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _http.GetAsync(new Uri(_baseUrl, "index.json"), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxIndexBytes)
                return;

            await response.Content.LoadIntoBufferAsync(MaxIndexBytes, cancellationToken).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            Directory.CreateDirectory(Path.GetDirectoryName(_indexFile)!);
            await File.WriteAllBytesAsync(_indexFile + ".tmp", bytes, cancellationToken).ConfigureAwait(false);
            File.Move(_indexFile + ".tmp", _indexFile, overwrite: true);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            // Sem rede: segue com o índice antigo, se houver.
        }
    }
}
