using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;

namespace WinProvision.Core.Elevation;

/// <summary>
/// Elevation through the WinProvision Elevator stored in <c>Tools/gsudo</c>, verified by SHA-256 before every use.
/// Only composes the modules of this folder: environment, policy, command line and consent cache.
/// </summary>
public sealed class WinProvisionElevationService : IElevationService
{
    private readonly IExecutionEnvironment _environment;
    private readonly IToolLocator _tools;
    private readonly Func<bool> _isInteractive;
    private readonly IElevationPolicyProvider _policy;
    private readonly IElevationCache _cache;

    /// <param name="environment">Source of the current privilege level.</param>
    /// <param name="tools">Verified tool resolver (<c>Tools/</c>).</param>
    /// <param name="isInteractive">Whether a user can answer a UAC prompt.</param>
    /// <param name="policy">User rules (prohibition and consent cache).</param>
    /// <param name="cache">Consent cache of the elevator.</param>
    public WinProvisionElevationService(
        IExecutionEnvironment environment,
        IToolLocator tools,
        Func<bool> isInteractive,
        IElevationPolicyProvider policy,
        IElevationCache cache)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _isInteractive = isInteractive ?? throw new ArgumentNullException(nameof(isInteractive));
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
    }

    public async Task<OperationResult<ElevatedCommand>> PrepareAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        if (_environment.GetCurrent().Privilege != PrivilegeLevel.StandardUser)
            return OperationResults.Ok(new ElevatedCommand(fileName, arguments));

        var policy = await _policy.GetAsync(cancellationToken).ConfigureAwait(false);
        if (policy.Prohibited)
            return Refuse("A elevação está proibida em Configurações > Direitos de administrador.");

        if (!_isInteractive())
            return Refuse("Privilégios de administrador exigidos; execute em sessão interativa ou como SYSTEM.");

        var elevator = await _tools.ResolveAsync(ElevatorCommandLine.ToolName, cancellationToken).ConfigureAwait(false);
        if (elevator.Value is null)
            return Refuse($"Elevação indisponível: o WinProvision Elevator (gsudo) não está verificado em Tools/ ({elevator.Message}).");

        var cached = await _cache.EnsureAsync(elevator.Value.ExecutablePath, policy.CacheMode, cancellationToken)
            .ConfigureAwait(false);
        if (!cached.IsSuccess)
            return Refuse(cached.Message ?? "Permissão de administrador não concedida.");

        return OperationResults.Ok(new ElevatedCommand(
            elevator.Value.ExecutablePath, ElevatorCommandLine.Wrap(fileName, arguments)));
    }

    private static OperationResult<ElevatedCommand> Refuse(string message) =>
        OperationResults.Fail<ElevatedCommand>(OperationErrorCode.ElevationRequired, message);
}
