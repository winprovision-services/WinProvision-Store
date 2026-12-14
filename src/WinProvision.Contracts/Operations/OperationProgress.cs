namespace WinProvision.Contracts.Operations;

/// <summary>
/// Standardized progress payload reported by modules to their orchestrator.
/// </summary>
public sealed record OperationProgress(
    string Stage,
    double? Percentage = null,
    string? Message = null,
    long? BytesProcessed = null,
    long? TotalBytes = null);
