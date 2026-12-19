using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;
using static WinProvision.Platform.LanDistribution.LanRequestGuards;

namespace WinProvision.Platform.LanDistribution;

/// <summary>Modo Seed: registro dos arquivos, catálogo (<c>/seeds</c>) e entrega (<c>/download</c>). Thread-safe.</summary>
internal sealed class LanSeedHandler(LanServerOptions options, LanPinGuard pin)
{
    private readonly Lock _sync = new();
    private readonly Dictionary<string, LanSeedFile> _seeds = new(StringComparer.Ordinal);

    public Task<OperationResult<LanSeedFile>> RegisterSeedAsync(string fileId, string fullPath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(fileId) || fileId.Length > 128)
            return Task.FromResult(OperationResults.Fail<LanSeedFile>(OperationErrorCode.InvalidArgument, "identificador de seed inválido."));

        return RegisterCoreAsync(fileId, fullPath, ct);
    }

    /// <summary>
    /// Registra um arquivo endereçado pelo conteúdo: o identificador é o próprio SHA-256. É o que o cache LAN do
    /// download consulta (<c>fileId</c> = hash esperado). O hash é calculado uma única vez.
    /// </summary>
    public Task<OperationResult<LanSeedFile>> RegisterContentSeedAsync(string fullPath, CancellationToken ct) =>
        RegisterCoreAsync(null, fullPath, ct);

    private async Task<OperationResult<LanSeedFile>> RegisterCoreAsync(string? fileId, string fullPath, CancellationToken ct)
    {
        if (!options.AllowSeed)
            return OperationResults.Fail<LanSeedFile>(OperationErrorCode.NotSupported, "modo Seed desabilitado nas opções.");

        var full = Path.GetFullPath(fullPath);
        if (!File.Exists(full))
            return OperationResults.Fail<LanSeedFile>(OperationErrorCode.PackageNotFound, "arquivo de seed inexistente.");

        var name = Path.GetFileName(full);
        if (!LanProtocol.IsSafeFileName(name))
            return OperationResults.Fail<LanSeedFile>(OperationErrorCode.InvalidArgument, "nome de arquivo de seed inválido.");

        var sha256 = await FileHashing.Sha256FileAsync(full, ct).ConfigureAwait(false);
        var id = fileId ?? sha256;
        var seed = new LanSeedFile(id, name, full, new FileInfo(full).Length, sha256);
        lock (_sync)
        {
            _seeds[id] = seed;
        }

        return OperationResults.Ok(seed, "arquivo registrado para seed.");
    }

    /// <summary>Lista os seeds registrados. Não expõe caminhos locais, apenas identificador, nome, tamanho e SHA-256.</summary>
    public Task HandleSeedsAsync(LanHttpRequest request, Stream stream, CancellationToken ct)
    {
        RequireMethod(request, "GET");
        RequireSeedAccess(request);

        LanSeedCatalogEntry[] catalog;
        lock (_sync)
        {
            catalog = _seeds.Values
                .Select(seed => new LanSeedCatalogEntry(seed.FileId, seed.FileName, seed.Size, seed.Sha256))
                .OrderBy(entry => entry.FileName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        return LanHttpResponse.WriteJsonAsync(stream, 200, catalog, LanJsonContext.Default.LanSeedCatalogEntryArray, ct);
    }

    public async Task HandleDownloadAsync(LanHttpRequest request, Stream stream, CancellationToken ct)
    {
        RequireMethod(request, "GET");
        RequireSeedAccess(request);

        var fileId = RequireQuery(request, "fileId");
        LanSeedFile? seed;
        lock (_sync)
        {
            _seeds.TryGetValue(fileId, out seed);
        }

        if (seed is null || !File.Exists(seed.FullPath))
            throw new LanHttpException(404, "arquivo não disponível para seed");
        if (new FileInfo(seed.FullPath).Length != seed.Size)
            throw new LanHttpException(409, "arquivo semeado foi alterado; registre-o novamente");

        await LanHttpResponse.WriteHeadAsync(stream, 200, "application/octet-stream", seed.Size, ct).ConfigureAwait(false);
        await using var file = new FileStream(seed.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, LanFileStore.BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await file.CopyToAsync(stream, LanFileStore.BufferSize, ct).ConfigureAwait(false);
    }

    private void RequireSeedAccess(LanHttpRequest request)
    {
        if (!options.AllowSeed)
            throw new LanHttpException(403, "modo Seed desabilitado neste dispositivo");
        pin.Require(request);
    }
}
