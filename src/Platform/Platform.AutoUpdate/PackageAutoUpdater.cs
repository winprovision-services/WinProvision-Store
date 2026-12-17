using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Contracts.Updates;
using WinProvision.Orchestration;

namespace WinProvision.Platform.AutoUpdate;

/// <summary>
/// Atualiza pacotes instalados em todos os provedores (tarefa <c>AutoUpdatePackages</c>). Pacotes em
/// <c>Packages.IgnoredPackages</c> são pulados. Cada atualização espera o instalador do Windows ficar livre
/// (<c>waitForInstaller</c>). Uma falha não interrompe as demais. Grava histórico e notifica o resumo.
/// Aceita a identificação <c>"id"</c> ou <c>"provedor:id"</c> na lista de ignorados.
/// </summary>
public sealed class PackageAutoUpdater(
    MultiProviderOrchestrator packages,
    ISettingsStore settings,
    AutoUpdateHistoryStore history,
    INotificationService? notifications = null,
    Func<CancellationToken, Task>? waitForInstaller = null,
    TimeProvider? clock = null,
    Func<InstalledPackage, bool>? isIgnoredByUser = null,
    Func<InstalledPackage, InstallOptions>? installOptions = null,
    Func<AutoUpdateSettings, bool>? isBlocked = null) : IPackageAutoUpdater, IMaintenanceTaskRunner
{
    public const string NotificationTag = "autoupdate.packages";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public MaintenanceTaskKind Kind => MaintenanceTaskKind.AutoUpdatePackages;

    /// <remarks>Só em segundo plano as restrições (bateria, economia, conexão limitada) adiam; um pedido direto instala.</remarks>
    public async Task<OperationResult> RunAsync(bool background, CancellationToken cancellationToken = default)
    {
        if (background && isBlocked is not null
            && (await settings.LoadAsync(cancellationToken).ConfigureAwait(false)).Value is { } config
            && isBlocked(config.AutoUpdate))
        {
            return OperationResult.Ok("instalação adiada pelas restrições de energia ou de conexão.");
        }

        return await RunAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<IReadOnlyList<PackageUpdateOutcome>>> RunAsync(CancellationToken cancellationToken = default)
    {
        var loaded = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResults.Fail<IReadOnlyList<PackageUpdateOutcome>>(loaded.ErrorCode, loaded.Message ?? "configurações indisponíveis.");

        var config = loaded.Value;
        if (!config.AutoUpdate.Enabled)
            return OperationResults.Ok<IReadOnlyList<PackageUpdateOutcome>>(
                [], "atualizações automáticas desativadas (autoUpdate.enabled = false).");

        var upgrades = await packages.GetUpgradesAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var ignored = new HashSet<string>(config.Packages.IgnoredPackages, StringComparer.OrdinalIgnoreCase);
        var warnHostChange = !config.Packages.DisableInstallerHostChangeWarning;

        var outcomes = new List<PackageUpdateOutcome>(upgrades.Items.Count);
        foreach (var item in upgrades.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = item.Identity;

            if (isIgnoredByUser?.Invoke(item) == true)
            {
                outcomes.Add(new PackageUpdateOutcome(identity, item.Name, item.InstalledVersion, PackageUpdateStatus.Skipped, "ignorado na tela de Atualizações"));
                continue;
            }

            if (IsIgnored(ignored, identity))
            {
                outcomes.Add(new PackageUpdateOutcome(identity, item.Name, item.InstalledVersion, PackageUpdateStatus.Skipped, "ignorado nas configurações"));
                continue;
            }

            var saved = installOptions?.Invoke(item);
            if (saved?.SkipsUpdate(item.InstalledVersion, item.AvailableVersion) == true)
            {
                outcomes.Add(new PackageUpdateOutcome(identity, item.Name, item.InstalledVersion, PackageUpdateStatus.Skipped, "versão ignorada pelas opções do pacote"));
                continue;
            }

            if (config.AutoUpdate.OnlyMarked && saved?.AutoUpdate != true)
            {
                outcomes.Add(new PackageUpdateOutcome(identity, item.Name, item.InstalledVersion, PackageUpdateStatus.Skipped, "não marcado para atualização automática"));
                continue;
            }

            var minimumDays = config.Packages.ResolveMinimumUpdateAgeDays(identity.ProviderId);
            if (minimumDays > 0 && await IsTooRecentAsync(identity, minimumDays, cancellationToken).ConfigureAwait(false))
            {
                outcomes.Add(new PackageUpdateOutcome(identity, item.Name, item.InstalledVersion, PackageUpdateStatus.Skipped,
                    $"lançada há menos de {minimumDays} dia(s) (idade mínima das atualizações)"));
                continue;
            }

            if (warnHostChange
                && await packages.CheckInstallerHostChangeAsync(identity, item.InstalledVersion, item.AvailableVersion ?? "", cancellationToken).ConfigureAwait(false) is { } hostChange)
            {
                outcomes.Add(new PackageUpdateOutcome(identity, item.Name, item.InstalledVersion, PackageUpdateStatus.Skipped,
                    $"o endereço do instalador mudou ({string.Join(", ", hostChange.OldHosts)} → {string.Join(", ", hostChange.NewHosts)}); atualize manualmente depois de conferir"));
                continue;
            }

            if (waitForInstaller is not null)
                await waitForInstaller(cancellationToken).ConfigureAwait(false);

            var result = await packages.UpgradeAsync(new InstallRequest(identity), null, cancellationToken).ConfigureAwait(false);
            outcomes.Add(result.IsSuccess
                ? new PackageUpdateOutcome(identity, item.Name, item.InstalledVersion, PackageUpdateStatus.Applied, result.Message)
                : new PackageUpdateOutcome(identity, item.Name, item.InstalledVersion, PackageUpdateStatus.Failed, result.Message ?? result.ErrorCode.ToString()));
        }

        var now = _clock.GetUtcNow();
        await history.AppendAsync(
            outcomes.Select(o => new AutoUpdateHistoryEntry(
                now, o.Identity.ProviderId, o.Identity.PackageId, o.Name, o.InstalledVersion, o.Status.ToString(), o.Message)),
            cancellationToken).ConfigureAwait(false);

        var applied = outcomes.Count(o => o.Status == PackageUpdateStatus.Applied);
        var failed = outcomes.Count(o => o.Status == PackageUpdateStatus.Failed);
        await NotifySummaryAsync(applied, failed, cancellationToken).ConfigureAwait(false);

        var status = failed == 0
            ? OperationStatus.Success
            : applied == 0 ? OperationStatus.Failed : OperationStatus.PartialSuccess;
        var code = status == OperationStatus.Failed ? OperationErrorCode.Unknown : OperationErrorCode.None;
        var message = $"{applied} atualizado(s), {failed} com falha, {upgrades.Failures.Count} provedor(es) indisponível(is) na consulta.";

        return new OperationResult<IReadOnlyList<PackageUpdateOutcome>>(status, outcomes, code, message);
    }

    /// <summary>Consulta a data de lançamento; sem detalhes ou sem data, a atualização segue (não é considerada recente).</summary>
    private async Task<bool> IsTooRecentAsync(PackageIdentity identity, int minimumDays, CancellationToken cancellationToken)
    {
        var details = await packages.GetDetailsAsync(identity, cancellationToken).ConfigureAwait(false);
        var released = details.IsSuccess ? ReleaseDates.Parse(details.Value?.ReleaseDate) : null;
        return !ReleaseDates.IsOldEnough(released, minimumDays, _clock.GetUtcNow());
    }

    private async Task NotifySummaryAsync(int applied, int failed, CancellationToken cancellationToken)
    {
        if (notifications is null || applied + failed == 0)
            return;

        var severity = failed == 0 ? NotificationSeverity.Success : NotificationSeverity.Warning;
        var notification = new AppNotification(
            "Atualizações de pacotes",
            $"{applied} atualizado(s), {failed} com falha.",
            severity,
            NotificationTag,
            Category: failed == 0 ? NotificationCategory.Updates : NotificationCategory.OperationError);

        await notifications.NotifyAsync(notification, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Compara com <c>id</c> ou <c>provedor:id</c>, sem diferenciar maiúsculas.</summary>
    internal static bool IsIgnored(ISet<string> ignored, PackageIdentity identity) =>
        ignored.Contains(identity.PackageId) || ignored.Contains($"{identity.ProviderId}:{identity.PackageId}");
}
