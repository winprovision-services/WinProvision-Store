using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Bootstrap;

/// <summary>
/// Contract implemented by each engine's Bootstrap specialist: verifies that the engine is usable and provisions it when missing.
/// Specialists never call other specialists; the engine Orchestrator decides when to call this.
/// </summary>
public interface IEngineBootstrap
{
    string EngineId { get; }

    Task<OperationResult<bool>> CheckHealthAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> ProvisionAsync(
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
