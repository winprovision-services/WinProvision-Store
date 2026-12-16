using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Providers;
using WinProvision.Providers.Chocolatey.Orchestrator;
using WinProvision.Providers.MicrosoftStore.Orchestrator;
using WinProvision.Providers.PowerShell.Orchestrator;
using WinProvision.Providers.PowerShell7.Orchestrator;
using WinProvision.Providers.WinGet.Orchestrator;

namespace WinProvision.Orchestration;

/// <summary>Identificadores canônicos dos provedores, lidos diretamente de cada <c>*Orchestrator</c>.</summary>
public static class ProviderIds
{
    public const string WinGet = WinGetOrchestrator.Id;
    public const string MicrosoftStore = StoreOrchestrator.Id;
    public const string Chocolatey = ChocolateyOrchestrator.Id;
    public const string WindowsPowerShell = WindowsPowerShellOrchestrator.Id;
    public const string PowerShell7 = PowerShell7Orchestrator.Id;
}

/// <summary>
/// Registro lazy dos provedores. A fábrica de cada provedor só roda na primeira resolução, e o resultado fica
/// em cache. Assim um provedor ausente ou que não inicializa não atrasa a CLI.
/// </summary>
public sealed class ProviderRegistry
{
    private readonly Lock _gate = new();
    private readonly SortedDictionary<string, Lazy<IPackageProvider>> _providers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Registra uma fábrica. Retorna <c>false</c> se o identificador já existir.</summary>
    public bool Register(string providerId, Func<IPackageProvider> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentNullException.ThrowIfNull(factory);

        lock (_gate)
        {
            if (_providers.ContainsKey(providerId))
                return false;

            _providers[providerId] = new Lazy<IPackageProvider>(factory, LazyThreadSafetyMode.ExecutionAndPublication);
            return true;
        }
    }

    /// <summary>Identificadores registrados, em ordem alfabética (ordem estável para resultados).</summary>
    public IReadOnlyList<string> ProviderIds
    {
        get
        {
            lock (_gate)
            {
                return _providers.Keys.ToList();
            }
        }
    }

    /// <summary>Cria (na primeira vez) e devolve o provedor. Falhas viram <see cref="OperationErrorCode.ProviderUnavailable"/>.</summary>
    public OperationResult<IPackageProvider> Resolve(string providerId)
    {
        if (string.IsNullOrWhiteSpace(providerId))
            return OperationResults.Fail<IPackageProvider>(OperationErrorCode.InvalidArgument, "Identificador de provedor vazio.");

        Lazy<IPackageProvider>? lazy;
        lock (_gate)
        {
            _providers.TryGetValue(providerId, out lazy);
        }

        if (lazy is null)
            return OperationResults.Fail<IPackageProvider>(OperationErrorCode.ProviderUnavailable, $"Provedor '{providerId}' não registrado.");

        try
        {
            return OperationResults.Ok(lazy.Value);
        }
        catch (Exception ex)
        {
            return OperationResults.Fail<IPackageProvider>(OperationErrorCode.ProviderUnavailable, $"Falha ao criar '{providerId}': {ex.Message}");
        }
    }
}
