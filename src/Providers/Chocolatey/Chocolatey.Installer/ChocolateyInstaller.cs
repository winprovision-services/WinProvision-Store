using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Elevation;
using WinProvision.Providers.Chocolatey.Interop;

namespace WinProvision.Providers.Chocolatey.Installer;

/// <summary>Mutating Chocolatey action executed by <see cref="ChocolateyInstaller"/>.</summary>
public enum ChocolateyInstallAction
{
    Install = 0,
    Upgrade = 1,
    Uninstall = 2
}

/// <summary>
/// Chocolatey installer specialist: runs <c>choco install/upgrade/uninstall</c> non-interactively. Chocolatey writes to
/// machine-wide locations, so a standard user needs elevation: in an interactive session it is elevated through the
/// verified <c>gsudo</c> tool; otherwise the call fails with <see cref="OperationErrorCode.ElevationRequired"/>.
/// It knows nothing about routing, bootstrap or other specialists.
/// </summary>
public sealed class ChocolateyInstaller
{
    /// <summary>Win32 <c>ERROR_SUCCESS_REBOOT_REQUIRED</c>, which Chocolatey returns when a reboot is needed.</summary>
    public const int RebootRequiredExitCode = 3010;

    /// <summary>Win32 <c>ERROR_SUCCESS_REBOOT_INITIATED</c>.</summary>
    public const int RebootInitiatedExitCode = 1641;

    private const string Stage = "chocolatey.installer";

    private readonly ChocolateyClient _client;
    private readonly IExecutionEnvironment _environment;
    private readonly Func<bool> _isInteractive;

    /// <param name="client">Shared Chocolatey transport.</param>
    /// <param name="environment">Source of the current privilege level.</param>
    /// <param name="isInteractive">Whether a user can answer a UAC prompt; defaults to <see cref="Environment.UserInteractive"/>.</param>
    public ChocolateyInstaller(
        ChocolateyClient client,
        IExecutionEnvironment environment,
        Func<bool>? isInteractive = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _isInteractive = isInteractive ?? (() => Environment.UserInteractive);
    }

    public Task<OperationResult> InstallAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteAsync(ChocolateyInstallAction.Install, request.Identity, request.Scope, request.Version,
            request.CustomArguments, progress, cancellationToken);
    }

    public Task<OperationResult> UpgradeAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteAsync(ChocolateyInstallAction.Upgrade, request.Identity, request.Scope, request.Version,
            request.CustomArguments, progress, cancellationToken);
    }

    public Task<OperationResult> UninstallAsync(
        UninstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteAsync(ChocolateyInstallAction.Uninstall, request.Identity, request.Scope, null,
            null, progress, cancellationToken);
    }

    /// <summary>
    /// Builds the <c>choco</c> argument list for one action. Pure: every flag combination is testable without a process.
    /// Always non-interactive (<c>-y</c>) and without progress bars, so the output stays line-streamable.
    /// </summary>
    public static IReadOnlyList<string> BuildArguments(
        ChocolateyInstallAction action,
        PackageIdentity identity,
        string? version = null,
        string? customArguments = null)
    {
        ArgumentNullException.ThrowIfNull(identity);

        var arguments = new List<string> { VerbOf(action), identity.PackageId.Trim() };

        if (action is not ChocolateyInstallAction.Uninstall)
        {
            if (!string.IsNullOrWhiteSpace(version))
                arguments.AddRange(["--version", version.Trim()]);
            if (!string.IsNullOrWhiteSpace(customArguments))
                arguments.AddRange(["--params", customArguments.Trim()]);
        }

        arguments.AddRange(["-y", "--no-progress"]);
        return arguments;
    }

    /// <summary>Translates a Chocolatey exit code into an operation outcome. Pure and total.</summary>
    public static OperationResult MapOutcome(ChocolateyInstallAction action, int exitCode, string packageId)
    {
        if (exitCode == 0)
            return OperationResult.Ok($"{VerbPastOf(action)}: {packageId}.");

        if (exitCode is RebootRequiredExitCode or RebootInitiatedExitCode)
            return OperationResult.RebootRequired($"{VerbPastOf(action)}: {packageId}. Reinicialização necessária.");

        return OperationResult.Fail(
            OperationErrorCode.ProcessNonZeroExit,
            $"'choco {VerbOf(action)}' terminou com código {exitCode}.",
            exitCode);
    }

    private async Task<OperationResult> ExecuteAsync(
        ChocolateyInstallAction action,
        PackageIdentity identity,
        PackageScope scope,
        string? version,
        string? customArguments,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identity);

        if (!ChocolateyIdentity.IsValidArgument(identity.PackageId))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O identificador do pacote é obrigatório e não pode começar com '-'.");
        if (version is { } v && !ChocolateyIdentity.IsValidArgument(v))
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "A versão não pode começar com '-'.");
        if (scope == PackageScope.User)
            return OperationResult.Fail(OperationErrorCode.InvalidArgument, "O Chocolatey instala apenas no escopo da máquina.");

        var choco = _client.ResolveChocoExecutable();
        if (choco is null)
            return OperationResult.Fail(OperationErrorCode.ProviderUnavailable, "choco.exe não está instalado; execute ProvisionAsync primeiro.");

        var arguments = BuildArguments(action, identity, version, customArguments);
        var launch = await ResolveLaunchAsync(choco, arguments, cancellationToken).ConfigureAwait(false);
        if (launch.Blocker is { } blocker)
            return OperationResult.ElevationRequired(blocker);

        var (fileName, launchArguments) = (launch.FileName!, launch.Arguments);

        progress?.Report(new OperationProgress(Stage, Message: $"{VerbPresentOf(action)} {identity.PackageId}..."));

        void Forward(string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
                progress?.Report(new OperationProgress(Stage, Message: line));
        }

        var run = await _client.RunProcessAsync(fileName, launchArguments, Forward, null, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao executar o Chocolatey.", run.NativeExitCode);

        return MapOutcome(action, run.Value.ExitCode, identity.PackageId);
    }

    /// <summary>
    /// Chooses how to launch <c>choco</c>. Administrator/SYSTEM run it directly. A standard user in an interactive session
    /// runs it through gsudo. Anything else returns a null file name, meaning elevation is not possible.
    /// </summary>
    private async Task<LaunchPlan> ResolveLaunchAsync(
        string choco,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        if (_environment.GetCurrent().Privilege != PrivilegeLevel.StandardUser)
            return LaunchPlan.Direct(choco, arguments);

        if (!_isInteractive())
            return LaunchPlan.Blocked("Chocolatey exige privilégios de administrador; execute em sessão interativa ou como SYSTEM.");

        var gsudo = await _client.ResolveGsudoAsync(cancellationToken).ConfigureAwait(false);
        if (gsudo.Value is null)
            return LaunchPlan.Blocked("Elevação indisponível: gsudo não está verificado em Tools/.");

        return LaunchPlan.Direct(gsudo.Value.ExecutablePath, [choco, .. arguments]);
    }

    /// <summary>How to start <c>choco</c>: a direct launch, or a blocker explaining why elevation is impossible.</summary>
    private sealed record LaunchPlan(string? FileName, IReadOnlyList<string> Arguments, string? Blocker)
    {
        public static LaunchPlan Direct(string fileName, IReadOnlyList<string> arguments) => new(fileName, arguments, null);

        public static LaunchPlan Blocked(string reason) => new(null, [], reason);
    }

    private static string VerbOf(ChocolateyInstallAction action) => action switch
    {
        ChocolateyInstallAction.Install => "install",
        ChocolateyInstallAction.Upgrade => "upgrade",
        _ => "uninstall"
    };

    private static string VerbPresentOf(ChocolateyInstallAction action) => action switch
    {
        ChocolateyInstallAction.Install => "Instalando",
        ChocolateyInstallAction.Upgrade => "Atualizando",
        _ => "Desinstalando"
    };

    private static string VerbPastOf(ChocolateyInstallAction action) => action switch
    {
        ChocolateyInstallAction.Install => "Instalação concluída",
        ChocolateyInstallAction.Upgrade => "Atualização concluída",
        _ => "Desinstalação concluída"
    };
}
