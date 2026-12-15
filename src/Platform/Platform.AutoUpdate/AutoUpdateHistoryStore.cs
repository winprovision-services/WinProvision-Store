using WinProvision.Contracts.Operations;

namespace WinProvision.Platform.AutoUpdate;

/// <summary>
/// Histórico das atualizações automáticas de pacotes em <c>autoupdate-history.json</c>, limitado às entradas mais
/// recentes para proteger o SSD. Corrompido ou ausente vira histórico vazio, sem interromper a atualização.
/// </summary>
public sealed class AutoUpdateHistoryStore(string path)
{
    public const int MaxEntries = 200;
    public const int CurrentSchemaVersion = 1;

    public string Path { get; } = path ?? throw new ArgumentNullException(nameof(path));

    public async Task<IReadOnlyList<AutoUpdateHistoryEntry>> LoadAsync(CancellationToken cancellationToken = default)
    {
        var document = await AutoUpdateStateFiles.TryReadAsync(
            Path, AutoUpdateJsonContext.Default.AutoUpdateHistoryDocument, cancellationToken).ConfigureAwait(false);
        return document?.Entries ?? [];
    }

    /// <summary>Anexa as entradas e mantém apenas as <see cref="MaxEntries"/> mais recentes.</summary>
    public async Task<OperationResult> AppendAsync(IEnumerable<AutoUpdateHistoryEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var merged = (await LoadAsync(cancellationToken).ConfigureAwait(false)).ToList();
        merged.AddRange(entries);
        if (merged.Count > MaxEntries)
            merged.RemoveRange(0, merged.Count - MaxEntries);

        try
        {
            var document = new AutoUpdateHistoryDocument(CurrentSchemaVersion, merged);
            await AutoUpdateStateFiles.WriteAtomicAsync(
                Path, document, AutoUpdateJsonContext.Default.AutoUpdateHistoryDocument, cancellationToken).ConfigureAwait(false);
            return OperationResult.Ok();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.Unknown, $"não foi possível gravar o histórico: {ex.Message}");
        }
    }
}
