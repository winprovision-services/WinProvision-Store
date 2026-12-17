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

    /// <summary>MSI <c>ERROR_UNKNOWN_PRODUCT</c>.</summary>
    public const int MsiUnknownProductExitCode = 1605;

    /// <summary>MSI <c>ERROR_PRODUCT_UNINSTALLED</c>.</summary>
    public const int MsiProductUninstalledExitCode = 1614;

    private const string Stage = "chocolatey.installer";

    private readonly ChocolateyClient _client;
    private readonly IElevationService _elevation;

    /// <param name="client">Shared Chocolatey transport.</param>
    /// <param name="elevation">Shared elevation service (Core), which decides how <c>choco</c> is launched.</param>
    public ChocolateyInstaller(ChocolateyClient client, IElevationService elevation)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _elevation = elevation ?? throw new ArgumentNullException(nameof(elevation));
    }

    public const string IgnoreChecksumsArgument = "--ignore-checksums";

    public Task<OperationResult> InstallAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteAsync(ChocolateyInstallAction.Install, request.Identity, request.Scope, request.Version,
            request.CustomArguments, request.Force, progress, cancellationToken, request.Silent, OptionArguments(request));
    }

    public Task<OperationResult> UpgradeAsync(
        InstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteAsync(ChocolateyInstallAction.Upgrade, request.Identity, request.Scope, request.Version,
            request.CustomArguments, request.Force, progress, cancellationToken, request.Silent, OptionArguments(request));
    }

    public Task<OperationResult> UninstallAsync(
        UninstallRequest request,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ExecuteAsync(ChocolateyInstallAction.Uninstall, request.Identity, request.Scope, null,
            null, force: false, progress, cancellationToken, request.Silent, request.ExtraArguments);
    }

    /// <summary>
    /// Builds the <c>choco</c> argument list for one action. Pure: every flag combination is testable without a process.
    /// Always non-interactive (<c>-y</c>) and without progress bars, so the output stays line-streamable.
    /// </summary>
    public static IReadOnlyList<string> BuildArguments(
        ChocolateyInstallAction action,
        PackageIdentity identity,
        string? version = null,
        string? customArguments = null,
        bool force = false,
        bool silent = true)
    {
        ArgumentNullException.ThrowIfNull(identity);

        var arguments = new List<string> { VerbOf(action), identity.PackageId.Trim() };

        if (action is not ChocolateyInstallAction.Uninstall)
        {
            if (!string.IsNullOrWhiteSpace(version))
                arguments.AddRange(["--version", version.Trim()]);
            if (!string.IsNullOrWhiteSpace(customArguments))
            {
                // "--ignore-checksums" é opção do próprio choco; o restante segue para o pacote.
                var custom = customArguments.Trim();
                if (custom.Contains(IgnoreChecksumsArgument, StringComparison.OrdinalIgnoreCase))
                {
                    arguments.Add(IgnoreChecksumsArgument);
                    custom = custom.Replace(IgnoreChecksumsArgument, "", StringComparison.OrdinalIgnoreCase).Trim();
                }

                if (custom.Length > 0)
                    arguments.AddRange(["--params", custom]);
            }
            if (force)
                arguments.Add("--force");
        }

        if (!silent)
            arguments.Add("--notsilent");
        arguments.AddRange(["-y", "--no-progress"]);
        return arguments;
    }

    /// <summary>Flags das opções de instalação além das de <see cref="BuildArguments"/>. Pure.</summary>
    public static IReadOnlyList<string> OptionArguments(InstallRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        List<string> arguments = [];
        if (request.SkipHashCheck && request.CustomArguments?.Contains(IgnoreChecksumsArgument, StringComparison.OrdinalIgnoreCase) != true)
            arguments.Add(IgnoreChecksumsArgument);
        if (request.Architecture is "x86")
            arguments.Add("--forcex86");
        if (request.PreRelease)
            arguments.Add("--prerelease");
        arguments.AddRange(request.ExtraArguments);
        return arguments;
    }

    /// <summary>Translates a Chocolatey exit code into an operation outcome. Pure and total.</summary>
    public static OperationResult MapOutcome(ChocolateyInstallAction action, int exitCode, string packageId)
    {
        if (exitCode == 0)
            return OperationResult.Ok($"{VerbPastOf(action)}: {packageId}.");

        if (exitCode is RebootRequiredExitCode or RebootInitiatedExitCode)
            return OperationResult.RebootRequired($"{VerbPastOf(action)}: {packageId}. Reinicialização necessária.");

        // Como no UniGetUI: 1605 (produto não instalado) e 1614 (produto já desinstalado) do MSI significam que não há mais o que remover.
        if (action is ChocolateyInstallAction.Uninstall && exitCode is MsiUnknownProductExitCode or MsiProductUninstalledExitCode)
            return OperationResult.Ok($"{VerbPastOf(action)}: {packageId} (já não estava instalado).");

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
        bool force,
        IProgress<OperationProgress>? progress,
        CancellationToken cancellationToken,
        bool silent,
        IReadOnlyList<string> extraArguments)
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

        IReadOnlyList<string> arguments = [.. BuildArguments(action, identity, version, customArguments, force, silent), .. extraArguments];
        var prepared = await _elevation.PrepareAsync(choco, arguments, cancellationToken).ConfigureAwait(false);
        if (prepared.Value is null)
            return prepared.ErrorCode == OperationErrorCode.ElevationRequired
                ? OperationResult.ElevationRequired(prepared.Message ?? "Elevação exigida.")
                : OperationResult.Fail(prepared.ErrorCode, prepared.Message ?? "Falha ao preparar a elevação.");

        var (fileName, launchArguments) = (prepared.Value.FileName, prepared.Value.Arguments);

        progress?.Report(new OperationProgress(Stage, Message: $"{VerbPresentOf(action)} {identity.PackageId}..."));

        void Forward(string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
                progress?.Report(new OperationProgress(Stage, Message: line));
        }

        var run = await _client.RunProcessAsync(fileName, launchArguments, Forward, null, ChocolateyClient.InstallTimeout, cancellationToken).ConfigureAwait(false);
        if (run.Value is null)
            return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao executar o Chocolatey.", run.NativeExitCode);

        return MapOutcome(action, run.Value.ExitCode, identity.PackageId);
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
