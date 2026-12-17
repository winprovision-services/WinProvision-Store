using WinProvision.Contracts.Operations;
using WinProvision.Orchestration;
using WinProvision.Providers.Chocolatey.Orchestrator;
using WinProvision.Providers.MicrosoftStore.Orchestrator;
using WinProvision.Providers.PowerShell.Orchestrator;
using WinProvision.Providers.PowerShell7.Orchestrator;
using WinProvision.Providers.WinGet.Orchestrator;

namespace WinProvision.Cli.Runtime;

/// <summary>
/// Adaptador que expõe o bootstrap de cada motor pelo identificador canônico. A CLI não conhece os especialistas:
/// só fala com os <c>*Orchestrator</c>.
/// </summary>
public sealed class ProviderEngines(
    ProviderRegistry registry,
    Lazy<WinGetOrchestrator> winGet,
    Lazy<StoreOrchestrator> store,
    Lazy<ChocolateyOrchestrator> chocolatey,
    Lazy<WindowsPowerShellOrchestrator> windowsPowerShell,
    Lazy<PowerShell7Orchestrator> powerShell7) : ICliEngines
{
    public Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken)
    {
        var resolved = registry.Resolve(providerId);
        if (!resolved.IsSuccess || resolved.Value is null)
        {
            return Task.FromResult(OperationResults.Fail<bool>(
                OperationErrorCode.ProviderUnavailable,
                resolved.Message ?? $"Provedor '{providerId}' indisponível."));
        }

        return resolved.Value.CheckHealthAsync(cancellationToken);
    }

    public Task<OperationResult> ProvisionAsync(string providerId, IProgress<OperationProgress>? progress, CancellationToken cancellationToken) =>
        providerId switch
        {
            ProviderIds.WinGet => winGet.Value.ProvisionAsync(progress, cancellationToken),
            ProviderIds.MicrosoftStore => store.Value.ProvisionAsync(progress, cancellationToken),
            ProviderIds.Chocolatey => chocolatey.Value.ProvisionAsync(progress, cancellationToken),
            ProviderIds.WindowsPowerShell => windowsPowerShell.Value.ProvisionAsync(progress, cancellationToken),
            ProviderIds.PowerShell7 => powerShell7.Value.ProvisionAsync(progress, cancellationToken),
            _ => Task.FromResult(OperationResult.Fail(
                OperationErrorCode.ProviderUnavailable,
                $"Provedor '{providerId}' não possui bootstrap.")),
        };
}
