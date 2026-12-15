// Linha da barra de operações, alimentada pelo histórico do MultiProviderOrchestrator.
using CommunityToolkit.Mvvm.ComponentModel;
using WinProvision.Contracts.Operations;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shell;

public sealed partial class OperationItemViewModel : ObservableObject
{
    public OperationItemViewModel(OperationHistoryEntry entry)
    {
        Timestamp = entry.Timestamp;
        Title = $"{entry.Action} {entry.PackageId}";
        Subtitle = $"{entry.ProviderId} · {entry.Timestamp.LocalDateTime:HH:mm:ss}";
        LiveLine = entry.Message ?? string.Empty;
        StatusText = DescribeStatus(entry.Status);
        StatusKind = ClassifyStatus(entry.Status);
    }

    public DateTimeOffset Timestamp { get; }

    public string Title { get; }

    public string Subtitle { get; }

    public string LiveLine { get; }

    public string StatusText { get; }

    /// <summary>Classe visual do cartão: "succeeded", "failed" ou "canceled".</summary>
    public string StatusKind { get; }

    public bool IsSucceeded => StatusKind == "succeeded";

    public bool IsFailed => StatusKind == "failed";

    public bool IsCanceled => StatusKind == "canceled";

    private static string DescribeStatus(OperationStatus status) => status switch
    {
        OperationStatus.Success => "Concluída",
        OperationStatus.PartialSuccess => "Concluída parcialmente",
        OperationStatus.NeedsReboot => "Concluída (reinício necessário)",
        OperationStatus.RequiresElevation => "Requer elevação",
        OperationStatus.Cancelled => "Cancelada",
        OperationStatus.Failed => "Falhou",
        _ => "Desconhecido",
    };

    private static string ClassifyStatus(OperationStatus status) => status switch
    {
        OperationStatus.Success or OperationStatus.PartialSuccess or OperationStatus.NeedsReboot => "succeeded",
        OperationStatus.Cancelled => "canceled",
        _ => "failed",
    };
}
