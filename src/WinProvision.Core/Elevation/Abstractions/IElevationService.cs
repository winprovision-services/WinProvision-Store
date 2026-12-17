using WinProvision.Contracts.Operations;

namespace WinProvision.Core.Elevation;

/// <summary>
/// A command line ready to be started, already wrapped by the elevator when one is needed.
/// </summary>
/// <param name="FileName">Executable to start (the program itself, or the verified elevator).</param>
/// <param name="Arguments">Arguments passed as separate argv entries; never concatenated into a shell string.</param>
public sealed record ElevatedCommand(string FileName, IReadOnlyList<string> Arguments);

/// <summary>
/// The only way to request administrator rights in WinProvision: every elevated process is launched through the
/// WinProvision Elevator returned by this service.
/// </summary>
public interface IElevationService
{
    /// <summary>
    /// Returns the launch plan for <paramref name="fileName"/>. Administrator and SYSTEM run it directly.
    /// A standard user in an interactive session runs it through the verified WinProvision Elevator.
    /// Any other case returns <see cref="OperationErrorCode.ElevationRequired"/> with the reason.
    /// </summary>
    Task<OperationResult<ElevatedCommand>> PrepareAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default);
}
