using System.Diagnostics;
using WinProvision.Contracts.Download;
using WinProvision.Contracts.Notifications;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Scheduling;
using WinProvision.Contracts.Settings;
using WinProvision.Contracts.Updates;

namespace WinProvision.Platform.AutoUpdate;

/// <summary>
/// Gate de segurança: só permite trocar o binário com o sistema <see cref="UpdateActivityState.Idle"/>. Consultado
/// antes do download e de novo antes de agendar a troca, pois o estado pode mudar durante o download.
/// </summary>
public sealed class IdleSelfUpdateGate(IUpdateActivityProbe probe)
{
    public OperationResult Evaluate() => probe.Query() switch
    {
        UpdateActivityState.Idle => OperationResult.Ok(),
        UpdateActivityState.InstallerBusy => OperationResult.Fail(OperationErrorCode.InstallerLocked,
            "o instalador do Windows está em uso; a atualização do WinProvision foi adiada."),
        UpdateActivityState.OtherWinProvisionRunning => OperationResult.Fail(OperationErrorCode.Unknown,
            "outra instância do WinProvision está em execução; a atualização foi adiada."),
        _ => OperationResult.Fail(OperationErrorCode.Unknown,
            "não foi possível confirmar que o sistema está ocioso; a atualização foi adiada."),
    };
}

/// <summary>
/// Agenda a troca do executável fora do processo atual. O processo atual não pode sobrescrever o próprio binário no
/// Windows, então um <c>cmd.exe</c> oculto espera alguns segundos e move o arquivo já validado sobre o alvo.
/// </summary>
public interface ISelfUpdateSwapper
{
    OperationResult ScheduleReplace(string stagedPath, string targetPath);
}

/// <summary>Implementação com <c>cmd.exe /d /s /c</c>, sem janela e sem aguardar o término.</summary>
public sealed class CmdSelfUpdateSwapper : ISelfUpdateSwapper
{
    /// <summary>Pausa, em segundos, para o processo atual encerrar antes da troca.</summary>
    public const int DelaySeconds = 3;

    public OperationResult ScheduleReplace(string stagedPath, string targetPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);

        // Aspas e '%' quebrariam a linha de comando do cmd; caminhos do WinProvision não contêm esses caracteres.
        if (stagedPath.Contains('"') || targetPath.Contains('"') || stagedPath.Contains('%') || targetPath.Contains('%'))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "caminho com caractere não suportado para a troca do executável.");

        var command = $"ping -n {DelaySeconds + 1} 127.0.0.1 >nul & move /y \"{stagedPath}\" \"{targetPath}\"";
        var startInfo = new ProcessStartInfo("cmd.exe")
        {
            Arguments = $"/d /s /c \"{command}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
                return OperationResult.Fail(OperationErrorCode.ProcessLaunchFailed, "não foi possível iniciar o cmd.exe para a troca.");

            return OperationResult.Ok("troca do executável agendada.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return OperationResult.Fail(OperationErrorCode.ProcessLaunchFailed, $"falha ao agendar a troca: {ex.Message}");
        }
    }
}

/// <summary>
/// Verifica e aplica novas versões do WinProvision (tarefa <c>SelfUpdate</c> e <c>self-update</c>). Nunca instala sem
/// SHA-256 publicado, nunca troca o binário com outra operação em curso e nunca troca in-process.
/// </summary>
public sealed class AppSelfUpdater(
    IReleaseFeed feed,
    ReleaseCacheStore cache,
    IDownloadService downloads,
    IdleSelfUpdateGate gate,
    ISelfUpdateSwapper swapper,
    ISettingsStore settings,
    Version currentVersion,
    string currentExecutablePath,
    string stagingDirectory,
    INotificationService? notifications = null) : IAppSelfUpdater, IMaintenanceTaskRunner
{
    public const string NotificationTag = "autoupdate.self";

    public MaintenanceTaskKind Kind => MaintenanceTaskKind.SelfUpdate;

    /// <summary>Execução agendada: respeita <c>update.selfEnabled</c>; o comando manual <c>self-update</c> não.</summary>
    public async Task<OperationResult> RunAsync(bool background, CancellationToken cancellationToken = default)
    {
        var loaded = await settings.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (!loaded.IsSuccess || loaded.Value is null)
            return OperationResult.Fail(loaded.ErrorCode, loaded.Message ?? "configurações indisponíveis.");

        if (!loaded.Value.AutoUpdate.SelfUpdateEnabled)
            return OperationResult.Ok("autoatualização do WinProvision desativada (update.selfEnabled = false).");

        return await ApplyAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<OperationResult<AppUpdateCheck>> CheckAsync(CancellationToken cancellationToken = default)
    {
        var cached = await cache.LoadAsync(cancellationToken).ConfigureAwait(false);
        var fetched = await feed.FetchLatestAsync(cached?.ETag, cancellationToken).ConfigureAwait(false);
        if (!fetched.IsSuccess || fetched.Value is null)
            return OperationResults.Fail<AppUpdateCheck>(fetched.ErrorCode, fetched.Message ?? "consulta de release indisponível.");

        AppRelease? release;
        if (fetched.Value.NotModified)
        {
            if (cached is null)
                return OperationResults.Fail<AppUpdateCheck>(OperationErrorCode.CatalogError, "release não modificado sem cache local.");

            release = cached.ToRelease();
        }
        else
        {
            release = fetched.Value.Release;
            if (release is not null)
            {
                await cache.SaveAsync(new ReleaseCacheDocument(
                    ReleaseCacheStore.CurrentSchemaVersion,
                    fetched.Value.ETag,
                    release.Version,
                    release.DownloadUrl.AbsoluteUri,
                    release.Sha256,
                    release.SizeBytes), cancellationToken).ConfigureAwait(false);
            }
        }

        if (release is null)
            return OperationResults.Fail<AppUpdateCheck>(OperationErrorCode.CatalogError, "release sem dados.");

        if (!TryParseVersion(release.Version, out var latest))
            return OperationResults.Fail<AppUpdateCheck>(OperationErrorCode.CatalogError,
                $"versão do release não reconhecida: '{release.Version}'.");

        var current = Normalize(currentVersion);
        var available = latest > current;
        return OperationResults.Ok(new AppUpdateCheck(current.ToString(), latest.ToString(), available, release));
    }

    public async Task<OperationResult> ApplyAsync(CancellationToken cancellationToken = default)
    {
        var check = await CheckAsync(cancellationToken).ConfigureAwait(false);
        if (!check.IsSuccess || check.Value is null)
            return OperationResult.Fail(check.ErrorCode, check.Message ?? "consulta de release indisponível.");

        if (!check.Value.UpdateAvailable || check.Value.Release is null)
            return OperationResult.Ok($"já está na versão mais recente ({check.Value.CurrentVersion}).");

        var release = check.Value.Release;
        if (release.Sha256 is null)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument,
                "o release não publica SHA-256 (winprovision.exe.sha256); a atualização foi recusada.");

        var before = gate.Evaluate();
        if (!before.IsSuccess)
            return before;

        Directory.CreateDirectory(stagingDirectory);
        var staged = Path.Combine(stagingDirectory, $"winprovision-{release.Version}.exe.new");
        var downloaded = await downloads.DownloadAsync(
            new DownloadRequest(release.DownloadUrl, staged, release.Sha256, release.SizeBytes),
            progress: null,
            cancellationToken).ConfigureAwait(false);
        if (!downloaded.IsSuccess)
            return downloaded;

        var after = gate.Evaluate();
        if (!after.IsSuccess)
        {
            TryDelete(staged);
            return after;
        }

        var scheduled = swapper.ScheduleReplace(staged, currentExecutablePath);
        if (scheduled.IsSuccess && notifications is not null)
        {
            await notifications.NotifyAsync(new AppNotification(
                "WinProvision atualizado",
                $"A versão {release.Version} será aplicada ao encerrar o processo atual.",
                NotificationSeverity.Success,
                NotificationTag,
                Category: NotificationCategory.Updates), cancellationToken).ConfigureAwait(false);
        }

        return scheduled;
    }

    /// <summary>Compara só MAJOR.MINOR.BUILD: <c>1.0.0.0</c> e <c>1.0.0</c> são a mesma versão.</summary>
    private static Version Normalize(Version version) =>
        new(version.Major, version.Minor, Math.Max(version.Build, 0));

    private static bool TryParseVersion(string raw, out Version version)
    {
        var trimmed = raw.Trim().TrimStart('v', 'V');
        if (Version.TryParse(trimmed, out var parsed))
        {
            version = Normalize(parsed);
            return true;
        }

        version = new Version(0, 0, 0);
        return false;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Limpeza best-effort: o arquivo em staging não é executado.
        }
    }
}
