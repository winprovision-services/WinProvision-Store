using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Core.Elevation;

namespace WinProvision.Engine.Base.PowerShell;

public enum PowerShellModuleAction
{
    Install = 0,
    Upgrade = 1,
    Uninstall = 2
}

/// <summary>
/// Installer specialist shared by both editions. Current-user scope runs as the current user; only machine scope goes
/// through the WinProvision Elevator.
/// </summary>
public abstract class PowerShellModuleInstaller
{
    private readonly PowerShellHost _host;
    private readonly IElevationService _elevation;

    protected PowerShellModuleInstaller(PowerShellHost host, IElevationService elevation)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _elevation = elevation ?? throw new ArgumentNullException(nameof(elevation));
    }

    private static readonly string[] AdminRequiredMarkers = ["AdminPrivilegesAreRequired", "AdminPrivilegeRequired"];

    /// <summary>Cmdlet name and its arguments, unquoted. Pure.</summary>
    public abstract (string Cmdlet, IReadOnlyList<string> Arguments) BuildCommand(
        PowerShellModuleAction action, string packageId, PackageScope scope, string repository, string? version, bool force);

    /// <summary>Validates every value of the request before it can reach a command line.</summary>
    public OperationResult<(string Cmdlet, IReadOnlyList<string> Arguments)> Plan(
        PowerShellModuleAction action, PackageIdentity identity, PackageScope scope,
        string? version = null, string? customArguments = null, bool force = false, IReadOnlyList<string>? extraArguments = null)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var id = identity.PackageId.Trim();
        var pinned = string.IsNullOrWhiteSpace(version) ? null : version.Trim();
        var custom = PowerShellSyntax.ParseCustomArguments(customArguments);

        if (!PowerShellSyntax.IsValidPackageId(id))
            return Invalid("O identificador do módulo é inválido.");
        if (pinned is not null && !PowerShellSyntax.IsValidVersion(pinned))
            return Invalid("A versão informada é inválida.");
        if (custom is null)
            return Invalid("Os argumentos personalizados só aceitam parâmetros e valores simples do PowerShell.");

        // Always name the repository: without it the cmdlets also query every other registered one (PowerShell 7.4+
        // registers MicrosoftArtifactRegistry, which answers "Not Found" for gallery modules).
        var repository = string.IsNullOrWhiteSpace(identity.Source) ? "PSGallery" : identity.Source.Trim();
        if (!PowerShellSyntax.IsValidSourceName(repository))
            return Invalid("O nome do repositório é inválido.");

        var (cmdlet, arguments) = BuildCommand(action, id, scope, repository, pinned, force);
        // Parâmetros das opções passam pela mesma validação dos personalizados: nada vira script.
        var extra = PowerShellSyntax.ParseCustomArguments(string.Join(' ', extraArguments ?? []));
        if (extra is null)
            return Invalid("Os argumentos personalizados só aceitam parâmetros e valores simples do PowerShell.");
        return OperationResults.Ok<(string, IReadOnlyList<string>)>((cmdlet, [.. arguments, .. custom, .. extra]));

        static OperationResult<(string, IReadOnlyList<string>)> Invalid(string message) =>
            OperationResults.Fail<(string, IReadOnlyList<string>)>(OperationErrorCode.InvalidArgument, message);
    }

    /// <summary>Parameter names stay bare so PowerShell binds them; every value is a quoted literal.</summary>
    public static string BuildScript(string cmdlet, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return cmdlet + string.Concat(arguments.Select(argument =>
            argument.StartsWith('-') ? " " + argument : " " + PowerShellSyntax.Literal(argument)));
    }

    public async Task<OperationResult> ExecuteAsync(
        PowerShellModuleAction action,
        PackageIdentity identity,
        PackageScope scope,
        string? version = null,
        string? customArguments = null,
        bool force = false,
        IReadOnlyList<string>? extraArguments = null,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var plan = Plan(action, identity, scope, version, customArguments, force, extraArguments);
        if (!plan.IsSuccess)
            return OperationResult.Fail(plan.ErrorCode, plan.Message ?? "Pedido inválido.");

        if (_host.ResolveExecutable() is not { } executable)
            return OperationResult.Fail(OperationErrorCode.ProviderUnavailable, "O PowerShell não está instalado; execute o bootstrap primeiro.");

        var (cmdlet, arguments) = plan.Value;
        var launch = _host.BuildArguments(BuildScript(cmdlet, arguments));

        if (scope == PackageScope.Machine)
        {
            var prepared = await _elevation.PrepareAsync(executable, launch, cancellationToken).ConfigureAwait(false);
            if (prepared.Value is null)
                return prepared.ErrorCode == OperationErrorCode.ElevationRequired
                    ? OperationResult.ElevationRequired(prepared.Message ?? "Elevação exigida.")
                    : OperationResult.Fail(prepared.ErrorCode, prepared.Message ?? "Falha ao preparar a elevação.");
            (executable, launch) = (prepared.Value.FileName, prepared.Value.Arguments);
        }

        const string stage = "powershell.installer";
        progress?.Report(new OperationProgress(stage, Message: $"{cmdlet} {identity.PackageId}..."));

        var elevated = scope == PackageScope.Machine;
        while (true)
        {
            var sawAdminRequired = false;
            var run = await _host.RunProcessAsync(executable, launch, line =>
            {
                if (string.IsNullOrWhiteSpace(line))
                    return;
                if (AdminRequiredMarkers.Any(marker => line.Contains(marker, StringComparison.OrdinalIgnoreCase)))
                    sawAdminRequired = true;
                progress?.Report(new OperationProgress(stage, Message: line));
            }, PowerShellHost.InstallTimeout, cancellationToken).ConfigureAwait(false);

            if (run.Value is null)
                return OperationResult.Fail(run.ErrorCode, run.Message ?? "Falha ao executar o PowerShell.");

            if (run.Value.Succeeded)
                return OperationResult.Ok($"{cmdlet}: {identity.PackageId} concluído.");

            // Como no UniGetUI: módulo instalado para todos os usuários pede administrador; repete uma vez elevado.
            if (sawAdminRequired && !elevated)
            {
                var retry = await _elevation.PrepareAsync(executable, launch, cancellationToken).ConfigureAwait(false);
                if (retry.Value is not null && retry.Value.FileName != executable)
                {
                    progress?.Report(new OperationProgress(stage, Message: "Permissão insuficiente; repetindo como administrador..."));
                    (executable, launch) = (retry.Value.FileName, retry.Value.Arguments);
                    elevated = true;
                    continue;
                }
            }

            return OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, run.Value.FailureMessage(cmdlet), run.Value.ExitCode);
        }
    }
}
