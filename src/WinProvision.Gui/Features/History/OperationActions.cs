// Porte adaptado de UniGetUI.Avalonia.Infrastructure.OperationHistoryActionService — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-38).
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.History;

public enum RetryMode
{
    Retry,
    AsAdministrator,
    Interactive,
    SkipHashCheck,
    CloseLockingProcesses,
}

/// <summary>Refaz, tenta de novo ou reverte uma operação pelo orquestrador.</summary>
public sealed class OperationActions(MultiProviderOrchestrator orchestrator)
{
    public bool CanReRun(OperationHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Action is "install" or "upgrade" or "uninstall"
            && orchestrator.Registry.ProviderIds.Contains(entry.ProviderId, StringComparer.OrdinalIgnoreCase);
    }

    public bool CanRevert(OperationHistoryEntry entry) =>
        CanReRun(entry)
        && entry.Status is OperationStatus.Success or OperationStatus.NeedsReboot or OperationStatus.PartialSuccess
        // Desfazer uma atualização exige saber a versão anterior.
        && (entry.Action != "upgrade" || entry.VersionBefore.Length > 0);

    /// <summary>Repete uma operação terminada, com o ajuste pedido (modos de repetição do UniGetUI).</summary>
    public Task RetryAsync(OperationRun run, RetryMode mode)
    {
        ArgumentNullException.ThrowIfNull(run);
        var description = run.Description with
        {
            CloseFirst = mode == RetryMode.CloseLockingProcesses ? run.LockingProcesses : null,
        };
        if (run.DownloadDirectory is { } directory)
        {
            return orchestrator.DownloadInstallerAsync(run.Identity, directory, description: description,
                skipHashCheck: mode == RetryMode.SkipHashCheck);
        }

        var interactive = mode == RetryMode.Interactive;
        var elevated = mode == RetryMode.AsAdministrator;

        if (run.Uninstall is { } uninstall)
        {
            return orchestrator.UninstallAsync(uninstall with
            {
                Silent = !interactive && uninstall.Silent,
                RunElevated = elevated || uninstall.RunElevated,
            }, description: description);
        }

        var install = run.Install! with
        {
            Silent = !interactive && run.Install!.Silent,
            RunElevated = elevated || run.Install!.RunElevated,
            SkipHashCheck = mode == RetryMode.SkipHashCheck || run.Install!.SkipHashCheck,
        };
        return run.Action == "upgrade"
            ? orchestrator.UpgradeAsync(install, description: description)
            : orchestrator.InstallAsync(install, description: description);
    }

    public Task ReRunAsync(OperationHistoryEntry entry, bool interactive = false)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var silent = !interactive && entry.Silent;
        var description = Describe(entry, entry.VersionBefore, entry.VersionAfter);
        if (entry.Action == "uninstall")
            return orchestrator.UninstallAsync(new UninstallRequest(Identity(entry), entry.Scope, silent), description: description);

        var request = new InstallRequest(
            Identity(entry), entry.RequestedVersion, entry.Scope, silent, entry.CustomArguments, entry.Force);
        return entry.Action == "upgrade"
            ? orchestrator.UpgradeAsync(request, description: description)
            : orchestrator.InstallAsync(request, description: description);
    }

    /// <summary>
    /// Inverso da operação: desinstala o que foi instalado, reinstala o que foi removido e, numa atualização,
    /// remove a versão nova e instala a anterior.
    /// </summary>
    public async Task RevertAsync(OperationHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!CanRevert(entry))
            return;

        if (entry.Action is "install" or "upgrade")
        {
            var removed = await orchestrator.UninstallAsync(
                new UninstallRequest(Identity(entry), entry.Scope),
                description: Describe(entry, entry.VersionAfter, ""));
            if (entry.Action == "install" || !removed.IsSuccess)
                return;
        }

        await orchestrator.InstallAsync(
            new InstallRequest(Identity(entry), NullIfEmpty(entry.VersionBefore), entry.Scope),
            description: Describe(entry, "", entry.VersionBefore));
    }

    private static PackageIdentity Identity(OperationHistoryEntry entry) =>
        new(entry.ProviderId, entry.PackageId, entry.Source);

    private static OperationDescription Describe(OperationHistoryEntry entry, string before, string after) =>
        new(entry.Name.Length > 0 ? entry.Name : entry.PackageId, NullIfEmpty(before), NullIfEmpty(after));

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
}
