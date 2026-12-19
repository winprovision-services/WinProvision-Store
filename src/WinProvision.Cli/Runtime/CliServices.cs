using WinProvision.Contracts.Auth;
using WinProvision.Contracts.Gist;
using WinProvision.Contracts.Diagnostics;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Contracts.Updates;
using WinProvision.Core.Elevation;
using WinProvision.Core.Tools;
using WinProvision.Orchestration;
using WinProvision.Platform.CloudBackup;
using WinProvision.Platform.LanDistribution;
using WinProvision.Providers.Provisioning.Orchestrator;

namespace WinProvision.Cli.Runtime;

/// <summary>Bootstrap e saúde dos motores, por identificador canônico de provedor.</summary>
public interface ICliEngines
{
    Task<OperationResult<bool>> CheckHealthAsync(string providerId, CancellationToken cancellationToken);

    Task<OperationResult> ProvisionAsync(string providerId, IProgress<OperationProgress>? progress, CancellationToken cancellationToken);
}

/// <summary>Dependências que o runner usa. Montado por <see cref="CliComposition"/> ou por testes.</summary>
/// <param name="Provisioning">Motor <c>SetupComplete</c>/<c>FirstLogon</c>. Nulo quando indisponível (testes).</param>
/// <param name="LogDirectory">Pasta dos logs de <c>apply</c>. Nula desativa o log em arquivo.</param>
/// <param name="Settings">Preferências gerais de <c>config</c>. Nulo quando indisponível.</param>
/// <param name="Logs">Leitura e limpeza de <c>logs</c>. Nulo quando indisponível.</param>
/// <param name="Diagnostics">Gerador do pacote <c>logs export</c>. Nulo quando indisponível.</param>
/// <param name="Scheduler">Agendamento de tarefas de manutenção de <c>schedule</c>. Nulo quando indisponível.</param>
/// <param name="SelfUpdate">Verificação e aplicação de <c>self-update</c>. Nulo quando indisponível.</param>
/// <param name="Backup">Backup local e em Gist de <c>backup</c> (BLOCO-25). Nulo quando indisponível.</param>
/// <param name="Lan">Distribuição LAN de <c>lan</c> (BLOCO-27). Nulo quando indisponível.</param>
public sealed record CliServices(
    ProviderRegistry Registry,
    MultiProviderOrchestrator Packages,
    ICliEngines Engines,
    ProvisioningOrchestrator? Provisioning,
    IExecutionEnvironment Environment,
    string ToolsRoot,
    IToolLocator Tools,
    string? LogDirectory,
    string ExecutablePath,
    ISettingsStore? Settings = null,
    ILogReader? Logs = null,
    IDiagnosticsExporter? Diagnostics = null,
    ISchedulerService? Scheduler = null,
    IAppSelfUpdater? SelfUpdate = null,
    IBackupService? Backup = null,
    ILanDistributionService? Lan = null,
    IGitHubAuthService? GitHubAuth = null,
    IGistBackupService? Gists = null);
