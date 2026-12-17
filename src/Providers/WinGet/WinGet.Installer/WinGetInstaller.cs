using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Elevation;
using WinProvision.Core.WindowsApi;
using WinProvision.Providers.WinGet.Interop;

namespace WinProvision.Providers.WinGet.Installer;

/// <summary>Mutating WinGet action executed by <see cref="WinGetInstaller"/>.</summary>
public enum WinGetInstallAction
{
    Install = 0,
    Upgrade = 1,
    Uninstall = 2,
    Repair = 3
}

/// <summary>
/// WinGet installer specialist: runs install, upgrade, uninstall and repair through the shared Interop transport.
/// It receives the executable to use (winget.exe or pinget.exe) from its orchestrator and knows nothing about
/// routing, bootstrap or other specialists. Serialises MSI access through <see cref="WindowsInstallerLock"/> when
/// Windows Installer reports that it is busy.
/// </summary>
public sealed class WinGetInstaller
{
    /// <summary>Win32 <c>ERROR_INSTALL_ALREADY_RUNNING</c>: another MSI transaction holds <c>Global\_MSIExecute</c>.</summary>
    public const int InstallerBusyWin32 = 1618;

    /// <summary>Win32 <c>ERROR_SUCCESS_REBOOT_REQUIRED</c>.</summary>
    public const int RebootRequiredWin32 = 3010;

    /// <summary>Win32 <c>ERROR_SUCCESS_REBOOT_INITIATED</c>.</summary>
    public const int RebootInitiatedWin32 = 1641;

    public const int DefaultLockRetries = 1;

    public const string IgnoreHashArgument = "--ignore-security-hash";

    private const string Stage = "winget.installer";

    private readonly WinGetClient _client;
    private readonly Func<CancellationToken, Task> _waitForInstaller;
    private readonly int _lockRetries;
    private readonly IElevationService? _elevation;

    /// <param name="client">Shared WinGet transport.</param>
    /// <param name="waitForInstaller">Back-off used before retrying a busy installer; defaults to <see cref="WindowsInstallerLock"/>.</param>
    /// <param name="lockRetries">How many times a busy installer (1618) is retried after waiting.</param>
    public WinGetInstaller(
        WinGetClient client,
        Func<CancellationToken, Task>? waitForInstaller = null,
        int lockRetries = DefaultLockRetries,
        IElevationService? elevation = null)
    {
        _elevation = elevation;
        ArgumentOutOfRangeException.ThrowIfNegative(lockRetries);
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _waitForInstaller = waitForInstaller ?? (ct => WindowsInstallerLock.WaitBeforeRetryAsync(ct));
        _lockRetries = lockRetries;
    }

    public Task<OperationResult> InstallAsync(
        InstallRequest request,
        string executable,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteAsync(WinGetInstallAction.Install, executable, request.Identity, request.Scope,
            request.Silent, request.Version, request.CustomArguments, request.Force, progress, cancellationToken,
            request.RunElevated, extraArguments: OptionArguments(request));
    }

    public Task<OperationResult> UpgradeAsync(
        InstallRequest request,
        string executable,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteAsync(WinGetInstallAction.Upgrade, executable, request.Identity, request.Scope,
            request.Silent, request.Version, request.CustomArguments, request.Force, progress, cancellationToken,
            request.RunElevated, extraArguments: request.Options?.UninstallPreviousVersions == true
                ? [.. OptionArguments(request), "--uninstall-previous"]
                : OptionArguments(request));
    }

    public Task<OperationResult> UninstallAsync(
        UninstallRequest request,
        string executable,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteAsync(WinGetInstallAction.Uninstall, executable, request.Identity, request.Scope,
            request.Silent, null, null, force: false, progress, cancellationToken,
            request.RunElevated, request.RemoveData, request.ExtraArguments);
    }

    public Task<OperationResult> RepairAsync(
        PackageIdentity identity,
        string executable,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(WinGetInstallAction.Repair, executable, identity, PackageScope.Default,
            silent: true, version: null, customArguments: null, force: false, progress, cancellationToken);

    /// <summary>Baixa o instalador para <paramref name="directory"/> ("winget download"), sem instalar.</summary>
    public async Task<OperationResult> DownloadAsync(
        PackageIdentity identity,
        string directory,
        string executable,
        IProgress<OperationProgress>? progress = null,
        bool skipHashCheck = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (string.IsNullOrWhiteSpace(directory) || string.IsNullOrWhiteSpace(executable))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "Informe a pasta de destino e o executável do WinGet.");
        if (Validate(identity, null, null) is { } invalid)
            return invalid;

        List<string> arguments = ["download", "--id", identity.PackageId.Trim(), "--exact", "--download-directory", directory.Trim()];
        if (!string.IsNullOrWhiteSpace(identity.Source))
            arguments.AddRange(["--source", identity.Source.Trim()]);
        arguments.AddRange(["--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity"]);

        if (skipHashCheck)
            arguments.Add(IgnoreHashArgument);

        var meter = new DownloadMeter(TimeProvider.System);
        void Forward(string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
                progress?.Report(meter.Read(line.Trim()));
        }

        var run = await _client.RunProcessAsync(executable, arguments, Forward, WinGetClient.InstallTimeout, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao executar o WinGet.", run.NativeExitCode);

        return run.Value.ExitCode == 0
            ? OperationResult.Ok($"Instalador salvo em {directory}.")
            : OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit,
                $"'winget download' terminou com código {run.Value.ExitCode}.", run.Value.ExitCode);
    }

    /// <summary>
    /// Builds the WinGet argument list for one action. Pure: no I/O, so every flag combination is testable.
    /// </summary>
    public static IReadOnlyList<string> BuildArguments(
        WinGetInstallAction action,
        PackageIdentity identity,
        PackageScope scope = PackageScope.Default,
        bool silent = true,
        string? version = null,
        string? customArguments = null,
        bool force = false)
    {
        ArgumentNullException.ThrowIfNull(identity);

        var arguments = new List<string> { VerbOf(action), "--id", identity.PackageId.Trim(), "--exact" };

        if (!string.IsNullOrWhiteSpace(identity.Source))
            arguments.AddRange(["--source", identity.Source.Trim()]);

        if (action is WinGetInstallAction.Repair)
        {
            arguments.Add("--disable-interactivity");
            return arguments;
        }

        if (action is WinGetInstallAction.Install or WinGetInstallAction.Upgrade && !string.IsNullOrWhiteSpace(version))
            arguments.AddRange(["--version", version.Trim()]);

        switch (scope)
        {
            case PackageScope.User:
                arguments.AddRange(["--scope", "user"]);
                break;
            case PackageScope.Machine:
                arguments.AddRange(["--scope", "machine"]);
                break;
        }

        arguments.Add(silent ? "--silent" : "--interactive");

        if (action is WinGetInstallAction.Uninstall)
            arguments.Add("--accept-source-agreements");

        if (action is WinGetInstallAction.Install or WinGetInstallAction.Upgrade)
        {
            arguments.AddRange(["--accept-package-agreements", "--accept-source-agreements"]);
            if (force)
                arguments.Add("--force"); // Overrides WinGet's non-security checks (for example an already-running installer check).
            if (!string.IsNullOrWhiteSpace(customArguments))
            {
                // "Ignorar verificação de hash" é opção do próprio WinGet; o restante segue para o instalador.
                var custom = customArguments.Trim();
                if (custom.Contains(IgnoreHashArgument, StringComparison.OrdinalIgnoreCase))
                {
                    arguments.Add(IgnoreHashArgument);
                    custom = custom.Replace(IgnoreHashArgument, "", StringComparison.OrdinalIgnoreCase).Trim();
                }

                if (custom.Length > 0)
                    arguments.AddRange(["--custom", custom]);
            }
        }

        arguments.Add("--disable-interactivity");
        return arguments;
    }

    /// <summary>Flags das opções de instalação além das de <see cref="BuildArguments"/>. Pure.</summary>
    public static IReadOnlyList<string> OptionArguments(InstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<string> arguments = [];
        if (request.SkipHashCheck && request.CustomArguments?.Contains(IgnoreHashArgument, StringComparison.OrdinalIgnoreCase) != true)
            arguments.Add(IgnoreHashArgument);
        if (request.Architecture is "x86" or "x64" or "arm64")
            arguments.AddRange(["--architecture", request.Architecture]);
        if (!string.IsNullOrWhiteSpace(request.InstallLocation))
            arguments.AddRange(["--location", request.InstallLocation]);
        arguments.AddRange(request.ExtraArguments);
        return arguments;
    }

    /// <summary>
    /// Translates a WinGet/Win32 exit code into an operation outcome. Pure and total: every code maps to exactly one result.
    /// </summary>
    public static OperationResult MapOutcome(WinGetInstallAction action, int exitCode, string packageId)
    {
        if (exitCode == 0)
            return OperationResult.Ok($"{VerbPastOf(action)}: {packageId}.");

        if (exitCode is RebootRequiredWin32 or RebootInitiatedWin32)
            return OperationResult.RebootRequired($"{VerbPastOf(action)}: {packageId}. Reinicialização necessária.");

        if (exitCode == InstallerBusyWin32)
            return OperationResult.Fail(OperationErrorCode.InstallerLocked, $"O Windows Installer está ocupado (1618) ao processar '{packageId}'.", exitCode);

        var known = WinGetReturnCodes.Describe(exitCode);
        switch (known)
        {
            case null:
                break;
            case "APPINSTALLER_CLI_ERROR_INSTALL_REBOOT_REQUIRED_TO_FINISH":
            case "APPINSTALLER_CLI_ERROR_INSTALL_REBOOT_INITIATED":
                return OperationResult.RebootRequired($"{VerbPastOf(action)}: {packageId}. Reinicialização necessária.");
            case "APPINSTALLER_CLI_ERROR_INSTALL_ALREADY_INSTALLED" when action is WinGetInstallAction.Install:
                return OperationResult.Ok($"'{packageId}' já está instalado.");
            case "APPINSTALLER_CLI_ERROR_UPDATE_NOT_APPLICABLE" when action is WinGetInstallAction.Upgrade:
                return OperationResult.Ok($"'{packageId}' já está na versão mais recente.");
            case "APPINSTALLER_CLI_ERROR_INSTALL_CANCELLED_BY_USER":
                return OperationResult.CancelledResult($"Operação cancelada para '{packageId}'.");
            case "APPINSTALLER_CLI_ERROR_INSTALL_PACKAGE_IN_USE":
            case "APPINSTALLER_CLI_ERROR_INSTALL_INSTALL_IN_PROGRESS":
            case "APPINSTALLER_CLI_ERROR_INSTALL_FILE_IN_USE":
            case "APPINSTALLER_CLI_ERROR_INSTALL_PACKAGE_IN_USE_BY_APPLICATION":
                return OperationResult.Fail(OperationErrorCode.InstallerLocked, $"'{packageId}' está em uso ({known}).", exitCode);
            case "APPINSTALLER_CLI_ERROR_NO_MANIFEST_FOUND":
            case "APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND":
            case "APPINSTALLER_CLI_ERROR_MISSING_PACKAGE":
                return OperationResult.Fail(OperationErrorCode.PackageNotFound, $"Pacote '{packageId}' não encontrado no WinGet ({known}).", exitCode);
            case "APPINSTALLER_CLI_ERROR_COMMAND_REQUIRES_ADMIN":
            case "APPINSTALLER_CLI_ERROR_INSTALL_INSTALL_LOCATION_REQUIRED":
                return OperationResult.ElevationRequired($"'{packageId}' exige privilégios de administrador ({known}).");
            case "APPINSTALLER_CLI_ERROR_BLOCKED_BY_POLICY":
            case "APPINSTALLER_CLI_ERROR_INSTALL_BLOCKED_BY_POLICY":
                return OperationResult.Fail(OperationErrorCode.ProviderUnavailable, $"Bloqueado por política para '{packageId}' ({known}).", exitCode);
        }

        var name = known is null ? string.Empty : $" ({known})";
        return OperationResult.Fail(
            OperationErrorCode.ProcessNonZeroExit,
            $"'winget {VerbOf(action)}' terminou com código {exitCode}{name}.",
            exitCode);
    }

    private async Task<OperationResult> ExecuteAsync(
        WinGetInstallAction action,
        string executable,
        PackageIdentity identity,
        PackageScope scope,
        bool silent,
        string? version,
        string? customArguments,
        bool force,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken,
        bool elevated = false,
        bool removeData = false,
        IReadOnlyList<string>? extraArguments = null)
    {
        ArgumentNullException.ThrowIfNull(identity);

        if (string.IsNullOrWhiteSpace(executable))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O executável do WinGet não foi informado.");

        var invalid = Validate(identity, version, customArguments);
        if (invalid is not null)
            return invalid;

        var arguments = BuildArguments(action, identity, scope, silent, version, customArguments, force);
        if (removeData && action is WinGetInstallAction.Uninstall)
            arguments = [.. arguments, "--purge"];
        if (extraArguments is { Count: > 0 })
            arguments = [.. arguments, .. extraArguments];

        // Machine-scope packages need admin rights: ask through the WinProvision Elevator up front, so the installer
        // never raises its own UAC prompt.
        var wrapped = false;
        if (elevated || (scope == PackageScope.Machine && _elevation is not null))
        {
            if (_elevation is null)
                return OperationResult.ElevationRequired("A elevação não está disponível nesta execução.");

            var prepared = await _elevation.PrepareAsync(executable, arguments, cancellationToken).ConfigureAwait(false);
            if (prepared.Value is null)
                return OperationResult.Fail(prepared.ErrorCode, prepared.Message ?? "Falha ao elevar.");

            executable = prepared.Value.FileName;
            arguments = prepared.Value.Arguments;
            wrapped = true;
        }

        progress?.Report(new OperationProgress(Stage, Message: $"{VerbPresentOf(action)} {identity.PackageId}..."));

        void Forward(string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
                progress?.Report(new OperationProgress(Stage, Message: line));
        }

        var filtersDropped = false;
        for (var attempt = 0; ; attempt++)
        {
            var run = await _client.RunProcessAsync(executable, arguments, Forward, WinGetClient.InstallTimeout, cancellationToken).ConfigureAwait(false);
            if (run.Value is null)
                return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao executar o WinGet.", run.NativeExitCode);

            var exitCode = run.Value.ExitCode;
            if (exitCode is InstallerBusyWin32 && attempt < _lockRetries)
            {
                progress?.Report(new OperationProgress(Stage, Message: "Windows Installer ocupado; aguardando para tentar novamente..."));
                await _waitForInstaller(cancellationToken).ConfigureAwait(false);
                continue;
            }

            // Mesma escada do UniGetUI na desinstalação: erros de permissão repetem elevado e "nenhum pacote
            // instalado" repete sem o filtro de fonte/escopo (o item pode vir do registro, com outra fonte).
            if (action is WinGetInstallAction.Uninstall)
            {
                if (IsPermissionFailure(exitCode) && !wrapped && _elevation is not null)
                {
                    var elevatedRetry = await _elevation.PrepareAsync(executable, arguments, cancellationToken).ConfigureAwait(false);
                    if (elevatedRetry.Value is not null && elevatedRetry.Value.FileName != executable)
                    {
                        progress?.Report(new OperationProgress(Stage, Message: "Permissão insuficiente; repetindo como administrador..."));
                        (executable, arguments, wrapped) = (elevatedRetry.Value.FileName, elevatedRetry.Value.Arguments, true);
                        continue;
                    }
                }

                if (exitCode == NoApplicationsFoundCode && !filtersDropped)
                {
                    var relaxed = DropSourceAndScope(arguments);
                    if (relaxed.Count != arguments.Count)
                    {
                        filtersDropped = true;
                        progress?.Report(new OperationProgress(Stage, Message: "Pacote não encontrado com fonte/escopo; repetindo sem esses filtros..."));
                        arguments = relaxed;
                        continue;
                    }
                }
            }

            var outcome = MapOutcome(action, exitCode, identity.PackageId);
            if (outcome.Status != OperationStatus.RequiresElevation || wrapped || _elevation is null)
                return outcome;

            // WinGet asked for administrator rights: repeat once through the elevator.
            var retry = await _elevation.PrepareAsync(executable, arguments, cancellationToken).ConfigureAwait(false);
            if (retry.Value is null)
                return OperationResult.Fail(retry.ErrorCode, retry.Message ?? "Falha ao elevar.");
            if (retry.Value.FileName == executable)
                return outcome;

            (executable, arguments, wrapped) = (retry.Value.FileName, retry.Value.Arguments, true);
        }
    }

    private static readonly int NoApplicationsFoundCode = unchecked((int)0x8A150014);

    /// <summary>0x8A150030 (acesso negado), 0x8A150019 e 0x80073D28: o desinstalador precisa de administrador.</summary>
    public static bool IsPermissionFailure(int exitCode) =>
        unchecked((uint)exitCode) is 0x8A150030 or 0x8A150019 or 0x80073D28;

    /// <summary>Remove "--source X" e "--scope X" da lista de argumentos. Pure.</summary>
    public static List<string> DropSourceAndScope(IReadOnlyList<string> arguments)
    {
        var result = new List<string>(arguments.Count);
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] is "--source" or "--scope" && i + 1 < arguments.Count)
            {
                i++;
                continue;
            }

            result.Add(arguments[i]);
        }

        return result;
    }

    private static OperationResult? Validate(PackageIdentity identity, string? version, string? customArguments)
    {
        if (string.IsNullOrWhiteSpace(identity.PackageId) || identity.PackageId.Trim().StartsWith('-'))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O identificador do pacote é obrigatório e não pode começar com '-'.");

        if (identity.Source is { } source && source.Trim().StartsWith('-'))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "A fonte não pode começar com '-'.");

        if (version is { } v && v.Trim().StartsWith('-'))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "A versão não pode começar com '-'.");

        if (customArguments is { } custom && custom.Length > 0 && string.IsNullOrWhiteSpace(custom))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "Argumentos customizados não podem conter apenas espaços.");

        return null;
    }

    private static string VerbOf(WinGetInstallAction action) => action switch
    {
        WinGetInstallAction.Install => "install",
        WinGetInstallAction.Upgrade => "upgrade",
        WinGetInstallAction.Uninstall => "uninstall",
        _ => "repair"
    };

    private static string VerbPresentOf(WinGetInstallAction action) => action switch
    {
        WinGetInstallAction.Install => "Instalando",
        WinGetInstallAction.Upgrade => "Atualizando",
        WinGetInstallAction.Uninstall => "Desinstalando",
        _ => "Reparando"
    };

    private static string VerbPastOf(WinGetInstallAction action) => action switch
    {
        WinGetInstallAction.Install => "Instalação concluída",
        WinGetInstallAction.Upgrade => "Atualização concluída",
        WinGetInstallAction.Uninstall => "Desinstalação concluída",
        _ => "Reparo concluído"
    };
}
