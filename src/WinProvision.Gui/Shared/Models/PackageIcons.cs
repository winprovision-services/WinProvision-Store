// Ícones das listas de pacotes. Mesmo desenho do UniGetUI (PackageWrapper.LoadIconAsync): carrega só o que a lista
// exibe, decodifica já reduzido, limita downloads simultâneos e mantém um LRU pequeno de bitmaps.
// — Copyright (c) 2025 Martí Climent — MIT License. Ver THIRD-PARTY-NOTICES.md.
using Avalonia.Media.Imaging;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui.Shared.Models;

/// <summary>Usado apenas na thread da interface; só o download e a decodificação saem dela.</summary>
public sealed class PackageIcons(PackageIconRepository repository)
{
    /// <summary>64 px na grade (o maior modo) a 150% de escala.</summary>
    private const int DecodeWidth = 96;

    /// <summary>Teto de ~5 MB de pixels; cobre com folga as linhas visíveis.</summary>
    private const int Capacity = 128;

    private const int MaxFailures = 512;
    private const long FailureRetryMilliseconds = 5 * 60 * 1000;

    private readonly SemaphoreSlim _downloads = new(6, 6);
    private readonly Dictionary<string, LinkedListNode<(string Key, Bitmap Bitmap, string Path)>> _bitmaps = new(StringComparer.Ordinal);
    private readonly LinkedList<(string Key, Bitmap Bitmap, string Path)> _order = new();
    private readonly Dictionary<string, long> _failures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Task<Bitmap?>> _loading = new(StringComparer.Ordinal);

    // Poucos e fixos (ícones do Office): ficam fora do LRU das listas de pacotes.
    private readonly Dictionary<string, Task<Bitmap?>> _files = new(StringComparer.Ordinal);

    /// <summary>
    /// Bitmap de um arquivo do CDN pelo caminho relativo; nulo quando não há. Pedidos repetidos dividem o mesmo
    /// download: a página recria as linhas várias vezes e gravações simultâneas do mesmo arquivo falhavam.
    /// </summary>
    public async Task<Bitmap?> LoadFileAsync(string relative)
    {
        if (!_files.TryGetValue(relative, out var task))
        {
            _files[relative] = task = Task.Run(async () =>
                await repository.GetFileAsync(relative) is { } file ? Decode(file) : null);
        }

        var bitmap = await task;
        if (bitmap is null)
            _files.Remove(relative);
        return bitmap;
    }

    /// <summary>Definido na composição do aplicativo; nulo nos testes e no designer.</summary>
    public static PackageIcons? Current { get; set; }

    /// <summary>Bitmap já em memória, sem disparar carregamento.</summary>
    public Bitmap? TryGet(PackageRow row)
    {
        if (!_bitmaps.TryGetValue(row.RowKey, out var node))
            return null;

        _order.Remove(node);
        _order.AddFirst(node);
        row.IconPath = node.Value.Path;
        return node.Value.Bitmap;
    }

    public Task<Bitmap?> LoadAsync(PackageRow row)
    {
        if (TryGet(row) is { } cached)
            return Task.FromResult<Bitmap?>(cached);
        if (_failures.TryGetValue(row.RowKey, out var failedAt) && Environment.TickCount64 - failedAt < FailureRetryMilliseconds)
            return Task.FromResult<Bitmap?>(null);
        if (_loading.TryGetValue(row.RowKey, out var running))
            return running;

        var task = LoadNewAsync(row);
        if (!task.IsCompleted)
            _loading[row.RowKey] = task;
        return task;
    }

    private async Task<Bitmap?> LoadNewAsync(PackageRow row)
    {
        await _downloads.WaitAsync();
        try
        {
            var identity = row.Identity;
            var (bitmap, path) = await Task.Run(async () =>
            {
                var file = await repository.GetPathAsync(identity.ProviderId, identity.PackageId, identity.Source);
                return (file is null ? null : Decode(file), file);
            });

            if (bitmap is null)
            {
                if (_failures.Count >= MaxFailures)
                    _failures.Clear();
                _failures[row.RowKey] = Environment.TickCount64;
                return null;
            }

            Remember(row.RowKey, bitmap, path!);
            row.IconPath = path;
            return bitmap;
        }
        finally
        {
            _loading.Remove(row.RowKey);
            _downloads.Release();
        }
    }

    private void Remember(string key, Bitmap bitmap, string path)
    {
        _bitmaps[key] = _order.AddFirst((key, bitmap, path));

        // Sem Dispose: uma linha visível pode ainda desenhar o bitmap; o coletor libera quando ninguém o usar.
        while (_order.Count > Capacity && _order.Last is { } last)
        {
            _order.RemoveLast();
            _bitmaps.Remove(last.Value.Key);
        }
    }

    private static Bitmap? Decode(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Bitmap.DecodeToWidth(stream, DecodeWidth);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NullReferenceException)
        {
            return null;
        }
    }
}
