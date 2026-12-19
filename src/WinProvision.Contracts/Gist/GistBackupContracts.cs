using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Gist;

public static class GistBackupLimits
{
    public const int MaxGistBackupSlots = 3;
}

public enum GistBackupKind
{
    Settings,
    Collections,
    Full,
}

/// <summary>Um backup independente: cada slot é um Gist secreto próprio.</summary>
public sealed record GistBackupSlot(
    int SlotNumber,
    string GistId,
    string Name,
    GistBackupKind Kind,
    DateTimeOffset UpdatedAt,
    string AppVersion,
    long SizeBytes,
    string Sha256);

/// <param name="SettingsJson">Pacote de configurações (formato de exportação do app), quando o tipo o inclui.</param>
/// <param name="PackagesJson">Coleção de pacotes <c>.ubundle</c>, quando o tipo a inclui.</param>
public sealed record GistBackupPayload(GistBackupKind Kind, string? SettingsJson, string? PackagesJson);

public interface IGistBackupService
{
    Task<OperationResult<IReadOnlyList<GistBackupSlot>>> ListSlotsAsync(CancellationToken cancellationToken = default);

    /// <summary>Cria um Gist secreto num slot livre. Falha quando os três já estão em uso.</summary>
    Task<OperationResult<GistBackupSlot>> CreateBackupAsync(string name, GistBackupKind kind, CancellationToken cancellationToken = default);

    /// <summary>Regrava só o slot informado, mantendo nome e tipo.</summary>
    Task<OperationResult<GistBackupSlot>> UpdateSlotAsync(int slotNumber, CancellationToken cancellationToken = default);

    /// <summary>
    /// Valida o backup e aplica as configurações (com rollback). A coleção de pacotes é devolvida para o usuário revisar.
    /// </summary>
    Task<OperationResult<GistBackupPayload>> RestoreSlotAsync(int slotNumber, CancellationToken cancellationToken = default);

    Task<OperationResult> DeleteSlotAsync(int slotNumber, CancellationToken cancellationToken = default);
}
