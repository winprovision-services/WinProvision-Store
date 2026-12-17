using WinProvision.Contracts.Updates;

namespace WinProvision.Platform.AutoUpdate;

/// <summary>
/// Cache de <c>update-cache.json</c>: último release consultado e seu ETag. Ausente ou corrompido vira "sem cache"
/// e a próxima consulta busca o release completo.
/// </summary>
public sealed class ReleaseCacheStore(string path)
{
    public const int CurrentSchemaVersion = 1;

    public string Path { get; } = path ?? throw new ArgumentNullException(nameof(path));

    public Task<ReleaseCacheDocument?> LoadAsync(CancellationToken cancellationToken = default) =>
        AutoUpdateStateFiles.TryReadAsync(Path, AutoUpdateJsonContext.Default.ReleaseCacheDocument, cancellationToken);

    public Task SaveAsync(ReleaseCacheDocument document, CancellationToken cancellationToken = default) =>
        AutoUpdateStateFiles.WriteAtomicAsync(Path, document, AutoUpdateJsonContext.Default.ReleaseCacheDocument, cancellationToken);
}

public sealed partial record ReleaseCacheDocument
{
    /// <summary>Reconstrói o release a partir do cache, para responder 304 sem baixar o JSON.</summary>
    public AppRelease ToRelease() => new(Version, new Uri(DownloadUrl), Sha256, SizeBytes, Notes);
}
