using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.Icons;

/// <summary>
/// Cache de ícones de pacotes (Store/WinGet) em disco com teto rígido de tamanho e remoção LRU (BLOCO-28).
/// Os arquivos recebem nomes gerados a partir do SHA-256 da chave, nunca a chave crua, então uma chave maliciosa não
/// consegue escapar da raiz do cache. Escritas passam por um arquivo <c>.part-*</c> e só entram no índice depois de
/// completas, dentro do limite por entrada.
/// </summary>
public sealed class BoundedIconCache
{
    public const long DefaultMaxBytes = 50L * 1024 * 1024;
    public const long DefaultMaxEntryBytes = 2 * 1024 * 1024; // o ícone do Word no CDN passa de 1 MiB
    public const int MaxCacheKeyLength = 512;

    private const string EntryExtension = ".icon";
    private const string PartPrefix = ".part-";
    private const int BufferSize = 81920;

    private readonly string _root;
    private readonly long _maxBytes;
    private readonly long _maxEntryBytes;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private long _totalBytes;

    private sealed record Entry(long Size, DateTimeOffset LastUsed);

    public BoundedIconCache(
        string root,
        long maxBytes = DefaultMaxBytes,
        long maxEntryBytes = DefaultMaxEntryBytes,
        TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEntryBytes);
        if (maxEntryBytes > maxBytes)
            throw new ArgumentOutOfRangeException(nameof(maxEntryBytes), "O limite por entrada não pode exceder o limite total.");

        _root = Path.GetFullPath(root);
        _maxBytes = maxBytes;
        _maxEntryBytes = maxEntryBytes;
        _clock = clock ?? TimeProvider.System;
        Directory.CreateDirectory(_root);

        lock (_gate)
        {
            foreach (var file in Directory.EnumerateFiles(_root))
            {
                var info = new FileInfo(file);
                if (info.Name.StartsWith(PartPrefix, StringComparison.Ordinal))
                {
                    TryDeleteFile(file);
                    continue;
                }

                if (info.Name.EndsWith(EntryExtension, StringComparison.Ordinal))
                {
                    _entries[info.Name] = new Entry(info.Length, new DateTimeOffset(info.LastWriteTimeUtc));
                    _totalBytes += info.Length;
                }
            }

            EvictUntilFitsLocked(incoming: 0);
        }
    }

    /// <summary>Bytes ocupados pelas entradas indexadas. Nunca excede <see cref="MaxBytes"/>.</summary>
    public long TotalBytes
    {
        get { lock (_gate) return _totalBytes; }
    }

    public long MaxBytes => _maxBytes;

    public long MaxEntryBytes => _maxEntryBytes;

    public int EntryCount
    {
        get { lock (_gate) return _entries.Count; }
    }

    /// <summary>Apaga todas as entradas do cache e devolve quantos bytes foram liberados.</summary>
    public long Clear()
    {
        lock (_gate)
        {
            var before = _totalBytes;
            foreach (var name in _entries.Keys.ToArray())
                RemoveEntryLocked(name);

            return before - _totalBytes;
        }
    }

    /// <summary>Devolve o caminho do item em cache e o marca como usado recentemente; <c>null</c> se ausente.</summary>
    public string? TryGetPath(string cacheKey)
    {
        if (!IsValidKey(cacheKey))
            return null;

        var name = EntryName(cacheKey);
        lock (_gate)
        {
            if (!_entries.TryGetValue(name, out var entry))
                return null;

            var path = Path.Combine(_root, name);
            var now = _clock.GetUtcNow();
            try
            {
                File.SetLastWriteTimeUtc(path, now.UtcDateTime);
            }
            catch (IOException)
            {
                // Arquivo removido por fora: a entrada deixa de existir.
                RemoveEntryLocked(name);
                return null;
            }

            _entries[name] = entry with { LastUsed = now };
            return path;
        }
    }

    /// <summary>
    /// Grava o conteúdo sob <paramref name="cacheKey"/>, removendo as entradas menos usadas até caber no teto total.
    /// Falha (sem deixar arquivos) se o conteúdo exceder o limite por entrada.
    /// </summary>
    public async Task<OperationResult<string>> StoreAsync(string cacheKey, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!IsValidKey(cacheKey))
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument, "Chave de cache inválida.");

        var name = EntryName(cacheKey);
        var partPath = Path.Combine(_root, PartPrefix + Guid.NewGuid().ToString("N"));
        long written;
        try
        {
            written = await CopyBoundedAsync(content, partPath, _maxEntryBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(partPath);
            return OperationResults.Cancelled<string>("Gravação do cache de ícones cancelada.");
        }
        catch (IOException ex)
        {
            TryDeleteFile(partPath);
            return OperationResults.Fail<string>(OperationErrorCode.Unknown, $"Falha ao gravar o cache de ícones: {ex.Message}");
        }

        if (written < 0)
        {
            TryDeleteFile(partPath);
            return OperationResults.Fail<string>(OperationErrorCode.InvalidArgument,
                $"Ícone excede o limite de {_maxEntryBytes} bytes por entrada.");
        }

        lock (_gate)
        {
            var finalPath = Path.Combine(_root, name);
            RemoveEntryLocked(name);
            EvictUntilFitsLocked(written);
            if (_totalBytes + written > _maxBytes)
            {
                TryDeleteFile(partPath);
                return OperationResults.Fail<string>(OperationErrorCode.Unknown, "Cache de ícones sem espaço: entradas não puderam ser removidas.");
            }

            try
            {
                File.Move(partPath, finalPath, overwrite: true);
                var now = _clock.GetUtcNow();
                File.SetLastWriteTimeUtc(finalPath, now.UtcDateTime);
                _entries[name] = new Entry(written, now);
                _totalBytes += written;
                return OperationResults.Ok(finalPath);
            }
            catch (IOException ex)
            {
                TryDeleteFile(partPath);
                return OperationResults.Fail<string>(OperationErrorCode.Unknown, $"Falha ao efetivar o ícone em cache: {ex.Message}");
            }
        }
    }

    private void EvictUntilFitsLocked(long incoming)
    {
        if (_totalBytes + incoming <= _maxBytes)
            return;

        var victims = _entries
            .OrderBy(pair => pair.Value.LastUsed)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key)
            .ToArray();

        foreach (var victim in victims)
        {
            if (_totalBytes + incoming <= _maxBytes)
                break;

            RemoveEntryLocked(victim);
        }
    }

    private void RemoveEntryLocked(string name)
    {
        if (!_entries.TryGetValue(name, out var entry))
            return;

        var path = Path.Combine(_root, name);
        if (File.Exists(path) && !TryDeleteFile(path))
            return; // Arquivo preso: continua indexado e contabilizado para não estourar o teto.

        _entries.Remove(name);
        _totalBytes -= entry.Size;
    }

    private static async Task<long> CopyBoundedAsync(Stream source, string destination, long maxBytes, CancellationToken cancellationToken)
    {
        await using var target = new FileStream(
            destination,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            BufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            long total = 0;
            while (true)
            {
                var read = await source.ReadAsync(buffer.AsMemory(0, BufferSize), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                    return total;

                total += read;
                if (total > maxBytes)
                    return -1;

                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static bool TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsValidKey(string? cacheKey) =>
        !string.IsNullOrWhiteSpace(cacheKey) && cacheKey.Length <= MaxCacheKeyLength;

    private static string EntryName(string cacheKey) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(cacheKey))) + EntryExtension;
}
