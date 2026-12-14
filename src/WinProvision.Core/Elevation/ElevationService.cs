using WinProvision.Contracts.Execution;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Tools;

namespace WinProvision.Core.Elevation;

/// <summary>
/// A command line ready to be started, already wrapped by the elevator when one is needed.
/// </summary>
/// <param name="FileName">Executable to start (the program itself, or the verified elevator).</param>
/// <param name="Arguments">Arguments passed as separate argv entries; never concatenated into a shell string.</param>
public sealed record ElevatedCommand(string FileName, IReadOnlyList<string> Arguments);

/// <summary>
/// Decides how a command must be launched so that it runs with the privileges it needs.
/// Shared by every provider specialist: none of them reimplements UAC handling.
/// </summary>
public interface IElevationService
{
    /// <summary>
    /// Returns the launch plan for <paramref name="fileName"/>. Administrator and SYSTEM run it directly.
    /// A standard user in an interactive session runs it through the verified gsudo elevator.
    /// Any other case returns <see cref="OperationErrorCode.ElevationRequired"/> with the reason.
    /// </summary>
    Task<OperationResult<ElevatedCommand>> PrepareAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Elevation through the gsudo elevator stored in <c>Tools/gsudo</c>, verified by SHA-256 before every use.
/// </summary>
public sealed class GsudoElevationService : IElevationService
{
    /// <summary>Tool name in <c>Tools/</c> used for elevation.</summary>
    public const string GsudoToolName = "gsudo";

    private readonly IExecutionEnvironment _environment;
    private readonly IToolLocator _tools;
    private readonly Func<bool> _isInteractive;

    /// <param name="environment">Source of the current privilege level.</param>
    /// <param name="tools">Verified tool resolver (<c>Tools/</c>).</param>
    /// <param name="isInteractive">Whether a user can answer a UAC prompt.</param>
    public GsudoElevationService(IExecutionEnvironment environment, IToolLocator tools, Func<bool> isInteractive)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _isInteractive = isInteractive ?? throw new ArgumentNullException(nameof(isInteractive));
    }

    public async Task<OperationResult<ElevatedCommand>> PrepareAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);

        var privilege = _environment.GetCurrent().Privilege;
        if (privilege != PrivilegeLevel.StandardUser)
            return OperationResults.Ok(new ElevatedCommand(fileName, arguments));

        if (!_isInteractive())
            return OperationResults.Fail<ElevatedCommand>(
                OperationErrorCode.ElevationRequired,
                "Privilégios de administrador exigidos; execute em sessão interativa ou como SYSTEM.");

        var gsudo = await _tools.ResolveAsync(GsudoToolName, cancellationToken).ConfigureAwait(false);
        if (gsudo.Value is null)
            return OperationResults.Fail<ElevatedCommand>(
                OperationErrorCode.ElevationRequired,
                $"Elevação indisponível: gsudo não está verificado em Tools/ ({gsudo.Message}).");

        var wrapped = new List<string>(arguments.Count + 1) { fileName };
        wrapped.AddRange(arguments);
        return OperationResults.Ok(new ElevatedCommand(gsudo.Value.ExecutablePath, wrapped));
    }
}
